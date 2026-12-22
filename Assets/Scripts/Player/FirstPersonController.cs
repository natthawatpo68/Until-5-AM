using Until5AM.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Until5AM.Player
{
    /// <summary>
    /// First-person player controller built for Unity 6 + New Input System.
    /// Supports WASD movement, sprinting, jumping, mouse look, stair climbing,
    /// ADS FOV zoom, and camera recoil kicks from firearms.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private Camera playerCamera;

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 4.6f;
        [SerializeField] private float sprintSpeed = 7.4f;
        [SerializeField] private float crouchSpeed = 2.4f;
        [SerializeField] private float jumpHeight = 1.25f;
        [SerializeField] private float gravity = -20f;

        [Header("Crouch")]
        [SerializeField] private float crouchHeight = 1.05f;
        [SerializeField] private float crouchCameraHeight = 0.92f;
        [SerializeField] private float crouchTransitionSpeed = 10f;
        [SerializeField] private bool toggleCrouchOnCtrl = false;
        [SerializeField] private LayerMask ceilingCheckMask = ~0;

        [Header("Fall Damage")]
        [SerializeField] private bool enableFallDamage = true;
        [SerializeField] private float minFallDamageSpeed = 11.5f;
        [SerializeField] private float fallDamageMultiplier = 6.0f;

        [Header("Mouse Look")]
        [SerializeField] private float mouseSensitivity = 0.14f;
        [SerializeField] private float minPitch = -85f;
        [SerializeField] private float maxPitch = 85f;

        [Header("Camera FOV & Recoil")]
        [SerializeField] private float defaultFov = 62f;
        [SerializeField] private float adsFov = 48f;
        [SerializeField] private float fovSmooth = 10f;
        [SerializeField] private float recoilRecoverySpeed = 12f;

        private CharacterController _controller;
        private PlayerHealth _playerHealth;
        private Vector3 _velocity;
        private float _pitch;
        private float _recoilPitchOffset;
        private float _damagePitchPunch;
        private float _damageRollPunch;
        private float _drinkPitchOffset;
        private float _drinkRollOffset;
        private bool _isAiming;
        private bool _isCrouching;
        private bool _crouchToggled;
        private bool _isDead;
        private bool _wasGrounded;
        private float _maxAirborneFallSpeed;

        private float _standingHeight = 1.8f;
        private float _standingCameraY = 1.62f;
        private Vector3 _cameraPivotBaseLocalPos;
        private float _deathCameraWeight;

        public Camera PlayerCamera => playerCamera;
        public Transform CameraPivot => cameraPivot;
        public Vector2 LastLookDelta { get; private set; }
        public float NormalizedMoveSpeed { get; private set; }
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsCrouching => _isCrouching;
        public bool IsDead => _isDead;
        public float CrouchBlend01
        {
            get
            {
                if (_controller == null) return _isCrouching ? 1f : 0f;
                float span = Mathf.Max(0.05f, _standingHeight - crouchHeight);
                return Mathf.Clamp01((_standingHeight - _controller.height) / span);
            }
        }
        public bool IsCursorLocked => Cursor.lockState == CursorLockMode.Locked;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _playerHealth = GetComponent<PlayerHealth>();

            if (_controller != null)
            {
                _standingHeight = Mathf.Max(1.2f, _controller.height);
                crouchHeight = Mathf.Clamp(crouchHeight, _controller.radius * 2f + 0.1f, _standingHeight - 0.15f);
            }

            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }
            if (cameraPivot == null && playerCamera != null)
            {
                cameraPivot = playerCamera.transform;
            }
            if (cameraPivot != null)
            {
                _cameraPivotBaseLocalPos = cameraPivot.localPosition;
                _standingCameraY = _cameraPivotBaseLocalPos.y;
                crouchCameraHeight = Mathf.Clamp(crouchCameraHeight, 0.45f, _standingCameraY - 0.12f);
            }
            if (playerCamera != null)
            {
                playerCamera.fieldOfView = defaultFov;
            }
            _wasGrounded = true;
        }

        private void Start()
        {
            LockCursor(true);
        }

        private void Update()
        {
            if (_isDead)
            {
                LastLookDelta = Vector2.zero;
                NormalizedMoveSpeed = 0f;
                UpdateDeathCamera();
                return;
            }

            HandleCursorLockToggle();
            HandleMouseLook();
            HandleCrouchInput();
            HandleMovement();
            UpdateCrouchHeightAndCamera();
            UpdateCameraFov();
        }

        public void AddCameraRecoil(float pitchKickDegrees)
        {
            _recoilPitchOffset = Mathf.Min(_recoilPitchOffset + pitchKickDegrees, 12f);
        }

        public void AddDamagePunch(float intensityDegrees)
        {
            float clamped = Mathf.Clamp(intensityDegrees, 1f, 12f);
            _damagePitchPunch = Mathf.Clamp(_damagePitchPunch + clamped * 0.55f, -10f, 10f);
            float sign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            _damageRollPunch = Mathf.Clamp(_damageRollPunch + sign * clamped, -12f, 12f);
        }

        public void SetDrinkCameraOffset(float pitchUpDegrees, float rollDegrees)
        {
            _drinkPitchOffset = Mathf.Clamp(pitchUpDegrees, -15f, 20f);
            _drinkRollOffset = Mathf.Clamp(rollDegrees, -12f, 12f);
        }

        public void OnPlayerDied()
        {
            _isDead = true;
            _isAiming = false;
            _drinkPitchOffset = 0f;
            _drinkRollOffset = 0f;
            _velocity = Vector3.zero;
            LockCursor(false);
        }

        public void OnPlayerRespawned()
        {
            _isDead = false;
            _deathCameraWeight = 0f;
            _isCrouching = false;
            _crouchToggled = false;
            _velocity = Vector3.zero;
            _maxAirborneFallSpeed = 0f;
            _wasGrounded = true;
            _damagePitchPunch = 0f;
            _damageRollPunch = 0f;
            _recoilPitchOffset = 0f;
            _drinkPitchOffset = 0f;
            _drinkRollOffset = 0f;

            if (_controller != null)
            {
                _controller.height = _standingHeight;
                _controller.center = new Vector3(0f, _standingHeight * 0.5f, 0f);
            }
            if (cameraPivot != null)
            {
                cameraPivot.localPosition = new Vector3(_cameraPivotBaseLocalPos.x, _standingCameraY, _cameraPivotBaseLocalPos.z);
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }

            LockCursor(true);
        }

        public void SetAimingFov(bool aiming)
        {
            _isAiming = aiming;
        }

        public void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleCursorLockToggle()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                LockCursor(false);
            }
            else if (!IsCursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                LockCursor(true);
            }
        }

        private void HandleMouseLook()
        {
            Mouse mouse = Mouse.current;
            if (IsCursorLocked && mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                LastLookDelta = delta;

                float sensMult = _isAiming ? 0.6f : 1.0f;
                float yaw = delta.x * mouseSensitivity * sensMult;
                float pitchDelta = delta.y * mouseSensitivity * sensMult;

                transform.Rotate(Vector3.up * yaw);
                _pitch = Mathf.Clamp(_pitch - pitchDelta, minPitch, maxPitch);
            }
            else
            {
                LastLookDelta = Vector2.zero;
            }

            _recoilPitchOffset = Mathf.Lerp(_recoilPitchOffset, 0f, Time.deltaTime * recoilRecoverySpeed);
            _damagePitchPunch = Mathf.Lerp(_damagePitchPunch, 0f, Time.deltaTime * 9f);
            _damageRollPunch = Mathf.Lerp(_damageRollPunch, 0f, Time.deltaTime * 9f);

            if (cameraPivot != null)
            {
                float finalPitch = Mathf.Clamp(_pitch - _recoilPitchOffset - _damagePitchPunch - _drinkPitchOffset, minPitch, maxPitch);
                cameraPivot.localRotation = Quaternion.Euler(finalPitch, 0f, _damageRollPunch + _drinkRollOffset);
            }
        }

        private void HandleCrouchInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // C always toggles crouch; Left Ctrl holds by default (or toggles if configured)
            if (kb.cKey.wasPressedThisFrame)
            {
                _crouchToggled = !_crouchToggled;
            }

            bool ctrlCrouch;
            if (toggleCrouchOnCtrl)
            {
                if (kb.leftCtrlKey.wasPressedThisFrame)
                {
                    _crouchToggled = !_crouchToggled;
                }
                ctrlCrouch = false;
            }
            else
            {
                ctrlCrouch = kb.leftCtrlKey.isPressed;
            }

            // Pressing Shift while crouch-toggled stands up if ceiling allows
            if (_crouchToggled && kb.leftShiftKey.wasPressedThisFrame && !ctrlCrouch && CanStandUp())
            {
                _crouchToggled = false;
            }

            bool wantsCrouch = _crouchToggled || ctrlCrouch;
            if (wantsCrouch)
            {
                _isCrouching = true;
            }
            else if (_isCrouching && CanStandUp())
            {
                _isCrouching = false;
            }
        }

        private bool CanStandUp()
        {
            if (_controller == null) return true;

            float radius = Mathf.Max(0.08f, _controller.radius - 0.04f);
            float currentTop = transform.position.y + _controller.height;
            float standingTop = transform.position.y + _standingHeight;
            float clearanceNeeded = standingTop - currentTop;
            if (clearanceNeeded <= 0.01f) return true;

            Vector3 sphereStart = new Vector3(transform.position.x, currentTop - radius, transform.position.z);
            RaycastHit[] hits = Physics.SphereCastAll(
                sphereStart,
                radius,
                Vector3.up,
                clearanceNeeded + 0.03f,
                ceilingCheckMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(transform) || col.transform == transform) continue;
                return false;
            }
            return true;
        }

        private void UpdateCrouchHeightAndCamera()
        {
            float dt = Time.deltaTime;
            float targetHeight = _isCrouching ? crouchHeight : _standingHeight;

            if (_controller != null)
            {
                float newHeight = Mathf.Lerp(_controller.height, targetHeight, dt * crouchTransitionSpeed);
                _controller.height = newHeight;
                _controller.center = new Vector3(0f, newHeight * 0.5f, 0f);
            }

            if (cameraPivot != null)
            {
                float targetCamY = _isCrouching ? crouchCameraHeight : _standingCameraY;
                Vector3 lp = cameraPivot.localPosition;
                lp.y = Mathf.Lerp(lp.y, targetCamY, dt * crouchTransitionSpeed);
                cameraPivot.localPosition = lp;
            }
        }

        private void UpdateDeathCamera()
        {
            _deathCameraWeight = Mathf.MoveTowards(_deathCameraWeight, 1f, Time.deltaTime * 2.2f);
            float ease = 1f - Mathf.Pow(1f - _deathCameraWeight, 3f);

            if (cameraPivot != null)
            {
                Vector3 lp = cameraPivot.localPosition;
                lp.y = Mathf.Lerp(lp.y, 0.28f, Time.deltaTime * 5f);
                cameraPivot.localPosition = lp;

                Quaternion targetDeathRot = Quaternion.Euler(18f, 0f, -62f);
                cameraPivot.localRotation = Quaternion.Slerp(cameraPivot.localRotation, targetDeathRot, ease * Time.deltaTime * 7f);
            }
        }

        private void HandleMovement()
        {
            Keyboard kb = Keyboard.current;
            float moveX = 0f;
            float moveZ = 0f;
            bool sprintHeld = false;
            bool jumpPressed = false;

            if (kb != null)
            {
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveX += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveX -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveZ += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveZ -= 1f;
                sprintHeld = kb.leftShiftKey.isPressed;
                jumpPressed = kb.spaceKey.wasPressedThisFrame;
            }

            Vector3 inputDir = transform.right * moveX + transform.forward * moveZ;
            if (inputDir.sqrMagnitude > 1f) inputDir.Normalize();

            bool canSprint = sprintHeld && !_isAiming && !_isCrouching;
            float speed = _isCrouching
                ? crouchSpeed
                : (canSprint ? sprintSpeed : walkSpeed);
            Vector3 horizontalMove = inputDir * speed;

            if (_controller.isGrounded)
            {
                if (!_wasGrounded && enableFallDamage && _playerHealth != null && _maxAirborneFallSpeed >= minFallDamageSpeed)
                {
                    float fallDmg = (_maxAirborneFallSpeed - minFallDamageSpeed) * fallDamageMultiplier;
                    if (fallDmg >= 1f)
                    {
                        _playerHealth.TakeDamage(fallDmg);
                    }
                }
                _maxAirborneFallSpeed = 0f;

                if (_velocity.y < 0f)
                {
                    _velocity.y = -2.5f;
                }

                if (jumpPressed)
                {
                    if (_isCrouching)
                    {
                        // Pressing Space while crouched stands up cleanly if unobstructed
                        if (CanStandUp())
                        {
                            _crouchToggled = false;
                            _isCrouching = false;
                        }
                    }
                    else
                    {
                        _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
                    }
                }
            }
            else if (_velocity.y < 0f)
            {
                _maxAirborneFallSpeed = Mathf.Max(_maxAirborneFallSpeed, -_velocity.y);
            }

            _wasGrounded = _controller.isGrounded;
            _velocity.y += gravity * Time.deltaTime;
            _controller.Move((horizontalMove + _velocity) * Time.deltaTime);

            float moveBobMult = _isCrouching ? 0.55f : (canSprint ? 1.35f : 1.0f);
            NormalizedMoveSpeed = inputDir.magnitude * moveBobMult;
        }

        private void UpdateCameraFov()
        {
            if (playerCamera == null) return;
            float targetFov = _isAiming ? adsFov : defaultFov;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, Time.deltaTime * fovSmooth);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.collider == null) return;
            PushOpenDoor door = hit.collider.GetComponentInParent<PushOpenDoor>();
            if (door != null)
            {
                door.PushOpenFrom(transform.position, hit.moveDirection, _controller);
            }
        }
    }
}
