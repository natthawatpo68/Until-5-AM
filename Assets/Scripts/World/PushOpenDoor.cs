using System.Collections;
using UnityEngine;

namespace Until5AM.World
{
    /// <summary>
    /// Interactive hinged wooden door controller for DoorLeaf_L &amp; DoorLeaf_R.
    /// Supports both pressing [E] to open/close and walking into the closed door to push it open,
    /// with paired double-door synchronization and optional auto-close.
    /// </summary>
    public class PushOpenDoor : MonoBehaviour
    {
        public enum DoorSide
        {
            LeftLeaf = 0,
            RightLeaf = 1
        }

        [Header("Door Setup")]
        [SerializeField] private DoorSide doorSide = DoorSide.LeftLeaf;
        [SerializeField] private Transform hingeTransform;
        [SerializeField] private PushOpenDoor pairedDoor;
        [SerializeField] private bool openPairedDoorTogether = true;
        [SerializeField] private string doorDisplayName = "Door";

        [Header("Swing Settings")]
        [SerializeField] private float openAngle = 105f;
        [SerializeField] private float openSpeed = 6.5f;
        [SerializeField] private bool allowBothDirections = true;

        [Header("Interaction")]
        [SerializeField] private bool allowInteractToggle = true;
        [SerializeField] private bool allowPushToOpen = true;
        [SerializeField] private float pushCooldownAfterClose = 0.75f;

        [Header("Auto Close")]
        [SerializeField] private bool autoClose = false;
        [SerializeField] private float autoCloseDelay = 5f;
        [SerializeField] private float closeSpeed = 3.2f;

        [Header("Audio")]
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;
        [SerializeField, Range(0f, 1f)] private float audioVolume = 0.7f;

        private Quaternion _closedLocalRotation;
        private float _currentAngle;
        private float _targetAngle;
        private bool _isOpen;
        private float _autoCloseTimer;
        private float _ignorePushUntilTime;

        private AudioSource _audioSource;
        private Collider[] _solidColliders;
        private Coroutine _ignoreCollisionRoutine;

        public DoorSide Side => doorSide;
        public bool IsOpen => _isOpen;
        public bool AllowInteractToggle => allowInteractToggle;
        public string DoorDisplayName => string.IsNullOrWhiteSpace(doorDisplayName) ? "Door" : doorDisplayName;
        public PushOpenDoor PairedDoor => pairedDoor;

        private void Awake()
        {
            if (hingeTransform == null)
            {
                hingeTransform = transform;
            }

            _closedLocalRotation = hingeTransform.localRotation;
            _currentAngle = 0f;
            _targetAngle = 0f;
            _isOpen = false;

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
            }
            _audioSource.enabled = true;
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0.85f;
            _audioSource.minDistance = 1.2f;
            _audioSource.maxDistance = 16f;

            // Cache non-trigger colliders on child door leaves for smooth push pass-through
            Collider[] allCols = GetComponentsInChildren<Collider>(true);
            int solidCount = 0;
            for (int i = 0; i < allCols.Length; i++)
            {
                if (allCols[i] != null && !allCols[i].isTrigger) solidCount++;
            }
            _solidColliders = new Collider[solidCount];
            int idx = 0;
            for (int i = 0; i < allCols.Length; i++)
            {
                if (allCols[i] != null && !allCols[i].isTrigger)
                {
                    _solidColliders[idx++] = allCols[i];
                }
            }
        }

        private void Update()
        {
            if (hingeTransform == null) return;

            if (_isOpen && autoClose)
            {
                _autoCloseTimer -= Time.deltaTime;
                if (_autoCloseTimer <= 0f)
                {
                    CloseDoor(propagateToPair: openPairedDoorTogether);
                }
            }

            if (Mathf.Abs(_currentAngle - _targetAngle) > 0.02f)
            {
                float speed = _isOpen ? openSpeed : closeSpeed;
                _currentAngle = Mathf.Lerp(_currentAngle, _targetAngle, 1f - Mathf.Exp(-speed * Time.deltaTime));
                if (Mathf.Abs(_currentAngle - _targetAngle) <= 0.05f)
                {
                    _currentAngle = _targetAngle;
                }

                hingeTransform.localRotation = _closedLocalRotation * Quaternion.Euler(0f, _currentAngle, 0f);
            }
        }

        /// <summary>
        /// Toggles the door between open and closed (typically called when the player presses [E]).
        /// </summary>
        public void ToggleDoor(Vector3 actorWorldPos)
        {
            if (!allowInteractToggle) return;

            if (_isOpen)
            {
                CloseDoor(propagateToPair: openPairedDoorTogether);
            }
            else
            {
                OpenDoor(actorWorldPos, propagateToPair: openPairedDoorTogether);
            }
        }

        /// <summary>
        /// Swings the door open away from actorWorldPos (or inward if allowBothDirections is false).
        /// </summary>
        public void OpenDoor(Vector3 actorWorldPos, bool propagateToPair = true)
        {
            float swingSign = ComputeSwingSign(actorWorldPos);
            ApplyOpen(swingSign, playSound: true);

            if (propagateToPair && openPairedDoorTogether && pairedDoor != null && pairedDoor != this)
            {
                pairedDoor.ApplyOpen(swingSign, playSound: false);
            }
        }

        /// <summary>
        /// Smoothly closes the door back to its initial closed angle.
        /// </summary>
        public void CloseDoor(bool propagateToPair = true)
        {
            ApplyClose(playSound: true);

            if (propagateToPair && openPairedDoorTogether && pairedDoor != null && pairedDoor != this)
            {
                pairedDoor.ApplyClose(playSound: false);
            }
        }

        /// <summary>
        /// Called when a CharacterController bumps into the door leaf while moving.
        /// Swings the closed door open in the push direction and briefly prevents snagging.
        /// </summary>
        public void PushOpenFrom(Vector3 pusherWorldPos, Vector3 pushDirection, CharacterController pusherController = null)
        {
            if (!allowPushToOpen) return;
            if (Time.time < _ignorePushUntilTime) return;
            if (_isOpen) return;

            Vector3 closedForward = GetClosedWorldForward();
            float swingSign = 1f;

            if (allowBothDirections)
            {
                Vector3 flatPush = new Vector3(pushDirection.x, 0f, pushDirection.z);
                if (flatPush.sqrMagnitude > 0.01f)
                {
                    swingSign = Vector3.Dot(flatPush.normalized, closedForward) >= 0f ? 1f : -1f;
                }
                else
                {
                    swingSign = ComputeSwingSign(pusherWorldPos);
                }
            }

            ApplyOpen(swingSign, playSound: true);
            TemporarilyIgnoreController(pusherController, 0.4f);

            if (openPairedDoorTogether && pairedDoor != null && pairedDoor != this)
            {
                pairedDoor.ApplyOpen(swingSign, playSound: false);
                pairedDoor.TemporarilyIgnoreController(pusherController, 0.4f);
            }
        }

        private void ApplyOpen(float swingSign, bool playSound)
        {
            // LeftLeaf extends along +X from DoorHinge_L -> negative Y rotation swings into +Z (inward).
            // RightLeaf extends along -X from DoorHinge_R -> positive Y rotation swings into +Z (inward).
            float leafDir = doorSide == DoorSide.LeftLeaf ? -1f : 1f;
            _targetAngle = leafDir * swingSign * Mathf.Abs(openAngle);
            _isOpen = true;
            _autoCloseTimer = autoCloseDelay;

            if (playSound)
            {
                PlayDoorSound(isOpening: true);
            }
        }

        private void ApplyClose(bool playSound)
        {
            _targetAngle = 0f;
            _isOpen = false;
            _autoCloseTimer = 0f;
            _ignorePushUntilTime = Time.time + pushCooldownAfterClose;

            if (playSound)
            {
                PlayDoorSound(isOpening: false);
            }
        }

        private float ComputeSwingSign(Vector3 actorWorldPos)
        {
            if (!allowBothDirections) return 1f;

            Vector3 closedForward = GetClosedWorldForward();
            Vector3 referenceCenter = GetDoorWorldCenter();
            Vector3 toDoor = referenceCenter - actorWorldPos;
            toDoor.y = 0f;

            if (toDoor.sqrMagnitude < 0.0001f) return 1f;
            return Vector3.Dot(toDoor, closedForward) >= 0f ? 1f : -1f;
        }

        private Vector3 GetClosedWorldForward()
        {
            Transform parent = hingeTransform != null ? hingeTransform.parent : transform.parent;
            Vector3 localForward = _closedLocalRotation * Vector3.forward;
            Vector3 worldForward = parent != null ? parent.TransformDirection(localForward) : localForward;
            worldForward.y = 0f;
            return worldForward.sqrMagnitude > 0.0001f ? worldForward.normalized : Vector3.forward;
        }

        private Vector3 GetDoorWorldCenter()
        {
            if (pairedDoor != null && pairedDoor != this)
            {
                return (transform.position + pairedDoor.transform.position) * 0.5f;
            }

            if (_solidColliders != null && _solidColliders.Length > 0 && _solidColliders[0] != null)
            {
                return _solidColliders[0].bounds.center;
            }

            return transform.position;
        }

        private void TemporarilyIgnoreController(CharacterController controller, float duration)
        {
            if (controller == null || _solidColliders == null || _solidColliders.Length == 0) return;

            if (_ignoreCollisionRoutine != null)
            {
                StopCoroutine(_ignoreCollisionRoutine);
            }
            _ignoreCollisionRoutine = StartCoroutine(IgnoreCollisionCoroutine(controller, duration));
        }

        private IEnumerator IgnoreCollisionCoroutine(CharacterController controller, float duration)
        {
            SetIgnoreCollision(controller, true);
            yield return new WaitForSeconds(duration);
            SetIgnoreCollision(controller, false);
            _ignoreCollisionRoutine = null;
        }

        private void SetIgnoreCollision(CharacterController controller, bool ignore)
        {
            if (controller == null || _solidColliders == null) return;
            for (int i = 0; i < _solidColliders.Length; i++)
            {
                if (_solidColliders[i] != null)
                {
                    Physics.IgnoreCollision(controller, _solidColliders[i], ignore);
                }
            }
        }

        private void PlayDoorSound(bool isOpening)
        {
            if (_audioSource == null || !_audioSource.enabled) return;

            AudioClip clip = isOpening ? openClip : (closeClip != null ? closeClip : openClip);
            if (clip != null)
            {
                _audioSource.pitch = Random.Range(0.96f, 1.04f);
                _audioSource.PlayOneShot(clip, audioVolume);
            }
        }
    }
}
