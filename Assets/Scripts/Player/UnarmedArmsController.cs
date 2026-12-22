using System;
using Until5AM.World;
using UnityEngine;

namespace Until5AM.Player
{
    /// <summary>
    /// Animates empty first-person arms when the player is unarmed (no weapon equipped),
    /// and automatically hides them as soon as a firearm is picked up.
    /// Supports both the rigged [FPS Female Arms].fbx skeleton (via analytical 2-bone IK &
    /// relaxed finger posing) and legacy procedural arms as fallback.
    /// </summary>
    public class UnarmedArmsController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private FirstPersonController playerController = null;
        [SerializeField] private PlayerWeaponInteractor weaponInteractor = null;
        [SerializeField] private Transform unarmedArmsRoot = null;

        [Header("Idle & Walk Animation")]
        [SerializeField] private float swayAmount = 0.016f;
        [SerializeField] private float swaySmooth = 9f;
        [SerializeField] private float breathAmplitude = 0.0045f;
        [SerializeField] private float breathSpeed = 1.9f;
        [SerializeField] private float walkBobAmplitude = 0.012f;

        [Header("Skinned FPS Arms Unarmed Pose (Local to UnarmedFPSArms)")]
        [SerializeField] private Vector3 leftWristIdleLocal = new Vector3(-0.20f, -0.24f, 0.28f);
        [SerializeField] private Vector3 rightWristIdleLocal = new Vector3(0.20f, -0.24f, 0.28f);
        [SerializeField] private Vector3 leftFingerDirLocal = new Vector3(0.32f, 0.22f, 0.92f);
        [SerializeField] private Vector3 leftPalmDirLocal = new Vector3(0.86f, -0.36f, -0.35f);
        [SerializeField] private Vector3 rightFingerDirLocal = new Vector3(-0.32f, 0.22f, 0.92f);
        [SerializeField] private Vector3 rightPalmDirLocal = new Vector3(-0.86f, -0.36f, -0.35f);
        [SerializeField] private Vector3 leftElbowPoleLocal = new Vector3(-0.42f, -0.52f, 0.04f);
        [SerializeField] private Vector3 rightElbowPoleLocal = new Vector3(0.42f, -0.52f, 0.04f);

        private Vector3 _restLocalPosition;
        private Quaternion _restLocalRotation;
        private Vector3 _currentSway;
        private float _bobTimer;
        private float _walkSwingPhase;
        private float _walkBlend;
        private bool _wasShowingArms;

        // Cached skinned rig bones (optional — active when [FPS Female Arms].fbx is child of unarmedArmsRoot)
        private Transform _shoulderL, _upperArmL, _forearmL, _handL;
        private Transform _shoulderR, _upperArmR, _forearmR, _handR;
        private Quaternion _shoulderLRest, _shoulderRRest;
        private readonly Transform[,] _leftFingers = new Transform[4, 3];
        private readonly Transform[,] _rightFingers = new Transform[4, 3];
        private readonly Quaternion[,] _leftFingersRest = new Quaternion[4, 3];
        private readonly Quaternion[,] _rightFingersRest = new Quaternion[4, 3];
        private readonly Transform[] _leftThumb = new Transform[3];
        private readonly Transform[] _rightThumb = new Transform[3];
        private readonly Quaternion[] _leftThumbRest = new Quaternion[3];
        private readonly Quaternion[] _rightThumbRest = new Quaternion[3];
        private bool _hasSkinnedRig;
        private static readonly float[] RelaxedFingerCurls = { 54f, 48f, 40f, 32f };
        private static readonly float[] BottleRightGripCurls = { 70f, 72f, 68f, 62f };
        private static readonly float[] BottleLeftCapPinchCurls = { 66f, 62f, 52f, 44f };

        // First-person health drink animation state
        private bool _isDrinking;
        private HealthDrinkItem _activeDrinkItem;
        private Transform _drinkBottlePivot;
        private float _drinkElapsed;
        private float _drinkDuration = 2.35f;
        private float _drinkBottleRadius = 0.033f;
        private float _drinkBottleHalfHeight = 0.11f;
        private bool _uncapSoundPlayed;
        private int _gulpsPlayed;
        private bool _healTriggered;
        private Action _onDrinkHealCallback;
        private Action _onDrinkCompleteCallback;

        // Live drinking pose state (in unarmedArmsRoot / camera local space)
        private Vector3 _curBottleLocalPos;
        private Quaternion _curBottleLocalRot = Quaternion.identity;
        private Vector3 _drinkLeftWristLocal;
        private Vector3 _drinkLeftFingerDir;
        private Vector3 _drinkLeftPalmDir;
        private Vector3 _drinkLeftPoleLocal;
        private float _drinkLeftPinchWeight;
        private Vector3 _drinkRightPoleLocal;

        private static readonly float[] GulpTimes = { 0.47f, 0.57f, 0.67f };

        public bool IsDrinking => _isDrinking;
        public float DrinkProgress01 => _isDrinking ? Mathf.Clamp01(_drinkElapsed / Mathf.Max(0.01f, _drinkDuration)) : 0f;
        public HealthDrinkItem ActiveDrinkItem => _activeDrinkItem;

        private void Awake()
        {
            if (playerController == null) playerController = GetComponent<FirstPersonController>();
            if (weaponInteractor == null) weaponInteractor = GetComponent<PlayerWeaponInteractor>();

            if (unarmedArmsRoot == null && playerController != null && playerController.PlayerCamera != null)
            {
                unarmedArmsRoot = playerController.PlayerCamera.transform.Find("UnarmedFPSArms");
            }

            if (unarmedArmsRoot != null)
            {
                _restLocalPosition = unarmedArmsRoot.localPosition;
                _restLocalRotation = unarmedArmsRoot.localRotation;
                TryCacheSkinnedRig();
            }
        }

        private void TryCacheSkinnedRig()
        {
            if (unarmedArmsRoot == null) return;

            _shoulderL = FindDeepChild(unarmedArmsRoot, "Shoulder.L");
            _upperArmL = FindDeepChild(unarmedArmsRoot, "Shoulder_2.L");
            _forearmL = FindDeepChild(unarmedArmsRoot, "Forearm.L");
            _handL = FindDeepChild(unarmedArmsRoot, "Hand.L");

            _shoulderR = FindDeepChild(unarmedArmsRoot, "Shoulder.R");
            _upperArmR = FindDeepChild(unarmedArmsRoot, "Shoulder_2.R");
            _forearmR = FindDeepChild(unarmedArmsRoot, "Forearm.R");
            _handR = FindDeepChild(unarmedArmsRoot, "Hand.R");

            if (_upperArmL == null || _forearmL == null || _handL == null ||
                _upperArmR == null || _forearmR == null || _handR == null)
            {
                _hasSkinnedRig = false;
                return;
            }

            // Disable Animator so procedural IK owns the bones cleanly
            foreach (Animator anim in unarmedArmsRoot.GetComponentsInChildren<Animator>(true))
            {
                if (anim != null) anim.enabled = false;
            }
            foreach (SkinnedMeshRenderer smr in unarmedArmsRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null) continue;
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _shoulderLRest = _shoulderL != null ? _shoulderL.localRotation : Quaternion.identity;
            _shoulderRRest = _shoulderR != null ? _shoulderR.localRotation : Quaternion.identity;

            for (int f = 0; f < 4; f++)
            {
                int fingerNum = f + 1;
                for (int s = 0; s < 3; s++)
                {
                    int segNum = s + 2;
                    Transform lb = FindDeepChild(_handL, $"Finger_{fingerNum}.{segNum}.L");
                    Transform rb = FindDeepChild(_handR, $"Finger_{fingerNum}.{segNum}.R");
                    _leftFingers[f, s] = lb;
                    _rightFingers[f, s] = rb;
                    _leftFingersRest[f, s] = lb != null ? lb.localRotation : Quaternion.identity;
                    _rightFingersRest[f, s] = rb != null ? rb.localRotation : Quaternion.identity;
                }
            }

            for (int s = 0; s < 3; s++)
            {
                int segNum = s + 1;
                Transform lt = FindDeepChild(_handL, $"Finger_5.{segNum}.L");
                Transform rt = FindDeepChild(_handR, $"Finger_5.{segNum}.R");
                _leftThumb[s] = lt;
                _rightThumb[s] = rt;
                _leftThumbRest[s] = lt != null ? lt.localRotation : Quaternion.identity;
                _rightThumbRest[s] = rt != null ? rt.localRotation : Quaternion.identity;
            }

            _hasSkinnedRig = true;
        }

        public bool StartDrinkAnimation(HealthDrinkItem drinkItem, Action onHealPoint, Action onFinished)
        {
            if (drinkItem == null || _isDrinking) return false;

            Transform anchorParent = unarmedArmsRoot;
            if (anchorParent == null && playerController != null && playerController.PlayerCamera != null)
            {
                anchorParent = playerController.PlayerCamera.transform;
            }
            if (anchorParent == null) return false;

            if (_drinkBottlePivot == null)
            {
                GameObject pivotGo = new GameObject("DrinkBottlePivot");
                pivotGo.transform.SetParent(anchorParent, false);
                _drinkBottlePivot = pivotGo.transform;
            }
            else
            {
                _drinkBottlePivot.SetParent(anchorParent, false);
                _drinkBottlePivot.gameObject.SetActive(true);
            }

            // Measure bottle bounds BEFORE reparenting so we normalize any world/FBX scale & axis cleanly
            drinkItem.GetLocalMeshBounds(out Vector3 localCenter, out Vector3 localSize);

            // Auto-align the bottle's tallest axis to +Y (handles both Y-up and Blender Z-up single-mesh FBX)
            Quaternion uprightRot;
            float rawHeight;
            float rawDiameter;
            if (localSize.y >= localSize.x && localSize.y >= localSize.z)
            {
                uprightRot = Quaternion.identity;
                rawHeight = Mathf.Max(0.01f, localSize.y);
                rawDiameter = Mathf.Max(localSize.x, localSize.z);
            }
            else if (localSize.z >= localSize.x && localSize.z >= localSize.y)
            {
                uprightRot = Quaternion.Euler(-90f, 0f, 0f);
                rawHeight = Mathf.Max(0.01f, localSize.z);
                rawDiameter = Mathf.Max(localSize.x, localSize.y);
            }
            else
            {
                uprightRot = Quaternion.Euler(0f, 0f, 90f);
                rawHeight = Mathf.Max(0.01f, localSize.x);
                rawDiameter = Mathf.Max(localSize.y, localSize.z);
            }

            float targetHeight = Mathf.Clamp(drinkItem.TargetHeldHeightMeters, 0.14f, 0.34f);
            float scaleFactor = targetHeight / rawHeight;

            _drinkBottleHalfHeight = targetHeight * 0.5f;
            _drinkBottleRadius = Mathf.Clamp(rawDiameter * 0.5f * scaleFactor, 0.022f, 0.052f);

            drinkItem.BeginDrinkCapture();
            drinkItem.transform.SetParent(_drinkBottlePivot, false);
            drinkItem.transform.localScale = Vector3.one * scaleFactor;
            Quaternion finalLocalRot = Quaternion.Euler(0f, drinkItem.HeldBottleYawOffset, 0f) * uprightRot;
            drinkItem.transform.localRotation = finalLocalRot;
            drinkItem.transform.localPosition = -(finalLocalRot * (localCenter * scaleFactor));

            _activeDrinkItem = drinkItem;
            _drinkDuration = Mathf.Max(1.0f, drinkItem.DrinkDuration);
            _drinkElapsed = 0f;
            _uncapSoundPlayed = false;
            _gulpsPlayed = 0;
            _healTriggered = false;
            _onDrinkHealCallback = onHealPoint;
            _onDrinkCompleteCallback = onFinished;
            _isDrinking = true;

            if (unarmedArmsRoot != null)
            {
                unarmedArmsRoot.gameObject.SetActive(true);
                unarmedArmsRoot.localPosition = _restLocalPosition;
                unarmedArmsRoot.localRotation = _restLocalRotation;
                _wasShowingArms = true;
            }

            EvaluateDrinkPose(0f);
            return true;
        }

        public void CancelDrinkAnimation()
        {
            if (!_isDrinking) return;

            if (playerController != null)
            {
                playerController.SetDrinkCameraOffset(0f, 0f);
            }

            if (_activeDrinkItem != null)
            {
                _activeDrinkItem.CancelDrinkAndRestore();
                _activeDrinkItem = null;
            }

            if (_drinkBottlePivot != null)
            {
                _drinkBottlePivot.gameObject.SetActive(false);
            }

            Action completeCb = _onDrinkCompleteCallback;
            _onDrinkHealCallback = null;
            _onDrinkCompleteCallback = null;
            _isDrinking = false;
            completeCb?.Invoke();
        }

        private void Update()
        {
            if (unarmedArmsRoot == null) return;

            if (_isDrinking)
            {
                if (!unarmedArmsRoot.gameObject.activeSelf)
                {
                    unarmedArmsRoot.gameObject.SetActive(true);
                }
                UpdateDrinkAnimation(Time.deltaTime);
                return;
            }

            bool shouldShow = weaponInteractor == null || weaponInteractor.EquippedGun == null;
            if (unarmedArmsRoot.gameObject.activeSelf != shouldShow)
            {
                unarmedArmsRoot.gameObject.SetActive(shouldShow);
            }

            if (!shouldShow)
            {
                _wasShowingArms = false;
                return;
            }

            // Slight raise-in when returning to unarmed hands after dropping a weapon
            if (!_wasShowingArms)
            {
                unarmedArmsRoot.localPosition = _restLocalPosition + new Vector3(0f, -0.14f, -0.04f);
                _wasShowingArms = true;
            }

            Vector2 lookDelta = playerController != null ? playerController.LastLookDelta : Vector2.zero;
            float moveSpeed = playerController != null ? playerController.NormalizedMoveSpeed : 0f;
            bool isGrounded = playerController == null || playerController.IsGrounded;

            Vector3 targetOffset = new Vector3(
                Mathf.Clamp(-lookDelta.x * 0.0018f, -swayAmount, swayAmount),
                Mathf.Clamp(-lookDelta.y * 0.0018f, -swayAmount, swayAmount),
                0f);

            // Subtle breathing motion
            targetOffset.y += Mathf.Sin(Time.time * breathSpeed) * breathAmplitude;

            // Walk / sprint bob
            float rollAngle = 0f;
            bool isMoving = isGrounded && moveSpeed > 0.05f;
            _walkBlend = Mathf.Lerp(_walkBlend, isMoving ? Mathf.Clamp01(moveSpeed) : 0f, Time.deltaTime * 8f);
            if (isMoving)
            {
                float stepRate = 7.2f + moveSpeed * 3.4f;
                _bobTimer += Time.deltaTime * stepRate;
                _walkSwingPhase += Time.deltaTime * (stepRate * 0.5f);
                float amp = walkBobAmplitude * Mathf.Clamp01(moveSpeed);
                targetOffset.x += Mathf.Cos(_bobTimer * 0.5f) * amp;
                targetOffset.y += Mathf.Abs(Mathf.Sin(_bobTimer)) * -amp;
                rollAngle = Mathf.Cos(_bobTimer * 0.5f) * 2.2f * Mathf.Clamp01(moveSpeed);
            }
            else
            {
                _bobTimer = 0f;
            }

            _currentSway = Vector3.Lerp(_currentSway, targetOffset, Time.deltaTime * swaySmooth);
            unarmedArmsRoot.localPosition = Vector3.Lerp(unarmedArmsRoot.localPosition, _restLocalPosition + _currentSway, Time.deltaTime * 11f);
            unarmedArmsRoot.localRotation = Quaternion.Slerp(unarmedArmsRoot.localRotation, _restLocalRotation * Quaternion.Euler(0f, 0f, rollAngle), Time.deltaTime * 10f);
        }

        private void UpdateDrinkAnimation(float dt)
        {
            // Keep gentle sway while drinking so it feels alive while walking
            Vector2 lookDelta = playerController != null ? playerController.LastLookDelta : Vector2.zero;
            Vector3 gentleSway = new Vector3(
                Mathf.Clamp(-lookDelta.x * 0.0008f, -0.008f, 0.008f),
                Mathf.Clamp(-lookDelta.y * 0.0008f, -0.008f, 0.008f),
                0f);
            _currentSway = Vector3.Lerp(_currentSway, gentleSway, dt * 10f);
            unarmedArmsRoot.localPosition = Vector3.Lerp(unarmedArmsRoot.localPosition, _restLocalPosition + _currentSway, dt * 14f);
            unarmedArmsRoot.localRotation = Quaternion.Slerp(unarmedArmsRoot.localRotation, _restLocalRotation, dt * 14f);

            _drinkElapsed += dt;
            float t = Mathf.Clamp01(_drinkElapsed / Mathf.Max(0.01f, _drinkDuration));

            EvaluateDrinkPose(t);

            // Audio & heal cues synchronized with animation milestones
            if (!_uncapSoundPlayed && t >= 0.27f)
            {
                _uncapSoundPlayed = true;
                if (_activeDrinkItem != null) _activeDrinkItem.PlayUncapSound();
            }

            while (_gulpsPlayed < GulpTimes.Length && t >= GulpTimes[_gulpsPlayed])
            {
                if (_activeDrinkItem != null) _activeDrinkItem.PlayGulpSound(_gulpsPlayed);
                _gulpsPlayed++;
            }

            float healTime = _activeDrinkItem != null ? _activeDrinkItem.HealTriggerNormalizedTime : 0.62f;
            if (!_healTriggered && t >= healTime)
            {
                _healTriggered = true;
                _onDrinkHealCallback?.Invoke();
            }

            if (t >= 1f)
            {
                FinishDrinkAnimation();
            }
        }

        private void EvaluateDrinkPose(float t)
        {
            // Keyframe bottle poses in camera / unarmedArmsRoot local space
            Vector3 posStart = new Vector3(0.24f, -0.34f, 0.22f);
            Quaternion rotStart = Quaternion.Euler(16f, -24f, 20f);

            Vector3 posPresent = new Vector3(0.082f, -0.092f, 0.335f);
            Quaternion rotPresent = Quaternion.Euler(6f, -15f, 9f);

            Vector3 posDrink = new Vector3(0.048f, -0.022f, 0.245f);
            Quaternion rotDrink = Quaternion.Euler(-104f, -10f, 14f);

            Vector3 posPost = new Vector3(0.135f, -0.145f, 0.295f);
            Quaternion rotPost = Quaternion.Euler(10f, -18f, 12f);

            Vector3 posEnd = new Vector3(0.26f, -0.38f, 0.20f);
            Quaternion rotEnd = Quaternion.Euler(24f, -28f, 22f);

            float camPitchUp = 0f;
            float camRoll = 0f;
            float elbowFlare = 0f;

            if (t < 0.22f)
            {
                // Stage 1: Raise bottle from lower-right into clear view
                float u = Smooth01(t / 0.22f);
                _curBottleLocalPos = Vector3.Lerp(posStart, posPresent, u);
                _curBottleLocalRot = Quaternion.Slerp(rotStart, rotPresent, u);
                elbowFlare = u * 0.25f;
            }
            else if (t < 0.36f)
            {
                // Stage 2: Steady bottle while left hand twists and pops cap
                float u = (t - 0.22f) / 0.14f;
                float twistPulse = Mathf.Sin(Mathf.Clamp01((u - 0.12f) / 0.65f) * Mathf.PI);
                _curBottleLocalPos = posPresent + new Vector3(0.004f, -0.005f, 0f) * twistPulse;
                _curBottleLocalRot = rotPresent * Quaternion.Euler(0f, -5.5f * twistPulse, 3.5f * twistPulse);
                elbowFlare = 0.25f;
            }
            else if (t < 0.48f)
            {
                // Stage 3a: Lift bottle smoothly to mouth and tip up
                float u = Smooth01((t - 0.36f) / 0.12f);
                Vector3 arcMid = new Vector3(0.085f, -0.035f, 0.295f);
                _curBottleLocalPos = EvalQuadBezier(posPresent, arcMid, posDrink, u);
                _curBottleLocalRot = Quaternion.Slerp(rotPresent, rotDrink, u);
                camPitchUp = 7.5f * u;
                camRoll = 2.0f * u;
                elbowFlare = Mathf.Lerp(0.25f, 1.0f, u);
            }
            else if (t < 0.76f)
            {
                // Stage 3b: Tipped up chugging with 3 rhythmic gulp bobs
                float u = (t - 0.48f) / 0.28f;
                float gulpWave = Mathf.Sin(u * Mathf.PI * 3f);
                float gulpPulse = Mathf.Max(0f, gulpWave);
                float deepTilt = Mathf.Lerp(0f, -7.5f, u) - gulpPulse * 7.0f;

                _curBottleLocalPos = posDrink + new Vector3(-0.004f * gulpPulse, 0.009f * gulpPulse, -0.008f * gulpPulse);
                _curBottleLocalRot = rotDrink * Quaternion.Euler(deepTilt, 0f, 2.5f * gulpPulse);

                camPitchUp = 7.5f + gulpPulse * 2.2f + u * 1.4f;
                camRoll = 2.0f + gulpPulse * 0.9f;
                elbowFlare = 1.0f;
            }
            else if (t < 0.87f)
            {
                // Stage 4a: Lower bottle back upright from mouth
                float u = Smooth01((t - 0.76f) / 0.11f);
                _curBottleLocalPos = Vector3.Lerp(posDrink, posPost, u);
                _curBottleLocalRot = Quaternion.Slerp(rotDrink * Quaternion.Euler(-7.5f, 0f, 0f), rotPost, u);
                camPitchUp = 8.9f * (1f - u);
                camRoll = 2.0f * (1f - u);
                elbowFlare = Mathf.Lerp(1.0f, 0.25f, u);
            }
            else
            {
                // Stage 4b: Sweep empty bottle down-right out of view
                float u = Smooth01((t - 0.87f) / 0.13f);
                _curBottleLocalPos = Vector3.Lerp(posPost, posEnd, u);
                _curBottleLocalRot = Quaternion.Slerp(rotPost, rotEnd, u);
                camPitchUp = 0f;
                camRoll = 0f;
                elbowFlare = Mathf.Lerp(0.25f, 0f, u);
            }

            if (_drinkBottlePivot != null)
            {
                _drinkBottlePivot.localPosition = _curBottleLocalPos;
                _drinkBottlePivot.localRotation = _curBottleLocalRot;
            }

            if (playerController != null)
            {
                playerController.SetDrinkCameraOffset(camPitchUp, camRoll);
            }

            _drinkRightPoleLocal = Vector3.Lerp(rightElbowPoleLocal, new Vector3(0.50f, -0.18f, 0.14f), elbowFlare);

            // Compute left hand uncapping & resting choreography
            Vector3 capPosLocal = _curBottleLocalPos + _curBottleLocalRot * new Vector3(0f, _drinkBottleHalfHeight + 0.008f, 0f);
            Vector3 leftRestPos = new Vector3(-0.25f, -0.30f, 0.22f);
            Vector3 leftCapApproach = capPosLocal + new Vector3(-0.075f, 0.025f, -0.055f);
            Vector3 leftCapGrip = capPosLocal + new Vector3(-0.052f, 0.008f, -0.052f);
            Vector3 leftCapPopOff = capPosLocal + new Vector3(-0.115f, 0.048f, -0.045f);

            Vector3 leftCapFinger = new Vector3(0.68f, -0.14f, 0.72f).normalized;
            Vector3 leftCapPalmBase = new Vector3(0.76f, -0.54f, -0.36f).normalized;

            if (t < 0.22f)
            {
                float u = Smooth01(t / 0.22f);
                _drinkLeftWristLocal = Vector3.Lerp(leftWristIdleLocal, leftCapApproach, u);
                _drinkLeftFingerDir = Vector3.Slerp(leftFingerDirLocal.normalized, leftCapFinger, u);
                _drinkLeftPalmDir = Vector3.Slerp(leftPalmDirLocal.normalized, leftCapPalmBase, u);
                _drinkLeftPoleLocal = Vector3.Lerp(leftElbowPoleLocal, new Vector3(-0.42f, -0.34f, 0.06f), u);
                _drinkLeftPinchWeight = u * 0.45f;
            }
            else if (t < 0.30f)
            {
                // Grip and twist cap counter-clockwise
                float u = Smooth01((t - 0.22f) / 0.08f);
                _drinkLeftWristLocal = Vector3.Lerp(leftCapApproach, leftCapGrip, Mathf.Clamp01(u * 1.8f));
                Quaternion twist = Quaternion.AngleAxis(-52f * u, Vector3.up);
                _drinkLeftFingerDir = (twist * leftCapFinger).normalized;
                _drinkLeftPalmDir = (twist * leftCapPalmBase).normalized;
                _drinkLeftPoleLocal = new Vector3(-0.42f, -0.32f, 0.08f);
                _drinkLeftPinchWeight = Mathf.Lerp(0.45f, 1f, u);
            }
            else if (t < 0.36f)
            {
                // Pull cap cleanly up-left off the bottle
                float u = Smooth01((t - 0.30f) / 0.06f);
                _drinkLeftWristLocal = Vector3.Lerp(leftCapGrip, leftCapPopOff, u);
                _drinkLeftFingerDir = Vector3.Slerp(leftCapFinger, leftFingerDirLocal.normalized, u * 0.4f);
                _drinkLeftPalmDir = Vector3.Slerp(leftCapPalmBase, leftPalmDirLocal.normalized, u * 0.4f);
                _drinkLeftPoleLocal = new Vector3(-0.44f, -0.38f, 0.06f);
                _drinkLeftPinchWeight = 1f - u * 0.5f;
            }
            else if (t < 0.50f)
            {
                // Lower left hand smoothly out of the way while drinking
                float u = Smooth01((t - 0.36f) / 0.14f);
                _drinkLeftWristLocal = Vector3.Lerp(leftCapPopOff, leftRestPos, u);
                _drinkLeftFingerDir = Vector3.Slerp(leftCapFinger, leftFingerDirLocal.normalized, u);
                _drinkLeftPalmDir = Vector3.Slerp(leftCapPalmBase, leftPalmDirLocal.normalized, u);
                _drinkLeftPoleLocal = Vector3.Lerp(new Vector3(-0.44f, -0.38f, 0.06f), leftElbowPoleLocal, u);
                _drinkLeftPinchWeight = (1f - u) * 0.5f;
            }
            else if (t < 0.86f)
            {
                _drinkLeftWristLocal = leftRestPos;
                _drinkLeftFingerDir = leftFingerDirLocal.normalized;
                _drinkLeftPalmDir = leftPalmDirLocal.normalized;
                _drinkLeftPoleLocal = leftElbowPoleLocal;
                _drinkLeftPinchWeight = 0f;
            }
            else
            {
                // Return left hand toward idle ready pose at end of drink
                float u = Smooth01((t - 0.86f) / 0.14f);
                _drinkLeftWristLocal = Vector3.Lerp(leftRestPos, leftWristIdleLocal, u);
                _drinkLeftFingerDir = leftFingerDirLocal.normalized;
                _drinkLeftPalmDir = leftPalmDirLocal.normalized;
                _drinkLeftPoleLocal = leftElbowPoleLocal;
                _drinkLeftPinchWeight = 0f;
            }
        }

        private void FinishDrinkAnimation()
        {
            if (playerController != null)
            {
                playerController.SetDrinkCameraOffset(0f, 0f);
            }

            if (_activeDrinkItem != null)
            {
                _activeDrinkItem.CompleteDrink();
                _activeDrinkItem = null;
            }

            if (_drinkBottlePivot != null)
            {
                _drinkBottlePivot.gameObject.SetActive(false);
            }

            Action completeCb = _onDrinkCompleteCallback;
            _onDrinkHealCallback = null;
            _onDrinkCompleteCallback = null;
            _isDrinking = false;
            completeCb?.Invoke();
        }

        private void LateUpdate()
        {
            if (!_hasSkinnedRig || unarmedArmsRoot == null || !unarmedArmsRoot.gameObject.activeInHierarchy)
                return;

            if (_shoulderL != null) _shoulderL.localRotation = _shoulderLRest;
            if (_shoulderR != null) _shoulderR.localRotation = _shoulderRRest;

            float upperLenL = Vector3.Distance(_upperArmL.position, _forearmL.position);
            float forearmLenL = Vector3.Distance(_forearmL.position, _handL.position);
            float upperLenR = Vector3.Distance(_upperArmR.position, _forearmR.position);
            float forearmLenR = Vector3.Distance(_forearmR.position, _handR.position);

            if (_isDrinking)
            {
                // Right hand stays locked onto the bottle barrel throughout raise, tilt, gulp, and lower
                Vector3 rightWristInBottle = new Vector3(_drinkBottleRadius + 0.030f, -0.020f, -0.052f);
                Vector3 rightFingerInBottle = new Vector3(-0.34f, 0.06f, 0.94f).normalized;
                Vector3 rightPalmInBottle = new Vector3(-0.92f, 0.04f, -0.36f).normalized;

                Vector3 rightWristLocal = _curBottleLocalPos + _curBottleLocalRot * rightWristInBottle;
                Vector3 rightFingerLocal = _curBottleLocalRot * rightFingerInBottle;
                Vector3 rightPalmLocal = _curBottleLocalRot * rightPalmInBottle;

                Vector3 leftWristWorldDrink = unarmedArmsRoot.TransformPoint(_drinkLeftWristLocal);
                Vector3 leftPoleWorldDrink = unarmedArmsRoot.TransformPoint(_drinkLeftPoleLocal);
                Quaternion leftHandRotDrink = ComputeHandWorldRotation(
                    true,
                    unarmedArmsRoot.TransformDirection(_drinkLeftFingerDir),
                    unarmedArmsRoot.TransformDirection(_drinkLeftPalmDir));

                Vector3 rightWristWorldDrink = unarmedArmsRoot.TransformPoint(rightWristLocal);
                Vector3 rightPoleWorldDrink = unarmedArmsRoot.TransformPoint(_drinkRightPoleLocal);
                Quaternion rightHandRotDrink = ComputeHandWorldRotation(
                    false,
                    unarmedArmsRoot.TransformDirection(rightFingerLocal),
                    unarmedArmsRoot.TransformDirection(rightPalmLocal));

                SolveTwoBoneArmIK(_upperArmL, _forearmL, _handL, upperLenL, forearmLenL, leftWristWorldDrink, leftPoleWorldDrink, leftHandRotDrink);
                SolveTwoBoneArmIK(_upperArmR, _forearmR, _handR, upperLenR, forearmLenR, rightWristWorldDrink, rightPoleWorldDrink, rightHandRotDrink);

                ApplyBlendedFingers(true, RelaxedFingerCurls, BottleLeftCapPinchCurls, _drinkLeftPinchWeight);
                ApplyBlendedFingers(false, RelaxedFingerCurls, BottleRightGripCurls, 1f);
                return;
            }

            float breath = Mathf.Sin(Time.time * breathSpeed) * 0.005f;
            float swing = Mathf.Sin(_walkSwingPhase) * _walkBlend;

            Vector3 leftSwingOffset = new Vector3(0f, breath + Mathf.Abs(swing) * 0.012f, swing * 0.032f);
            Vector3 rightSwingOffset = new Vector3(0f, breath + Mathf.Abs(swing) * 0.012f, -swing * 0.032f);

            Vector3 leftWristWorld = unarmedArmsRoot.TransformPoint(leftWristIdleLocal + leftSwingOffset);
            Vector3 leftPoleWorld = unarmedArmsRoot.TransformPoint(leftElbowPoleLocal);
            Quaternion leftHandRot = ComputeHandWorldRotation(
                true,
                unarmedArmsRoot.TransformDirection(leftFingerDirLocal),
                unarmedArmsRoot.TransformDirection(leftPalmDirLocal));

            Vector3 rightWristWorld = unarmedArmsRoot.TransformPoint(rightWristIdleLocal + rightSwingOffset);
            Vector3 rightPoleWorld = unarmedArmsRoot.TransformPoint(rightElbowPoleLocal);
            Quaternion rightHandRot = ComputeHandWorldRotation(
                false,
                unarmedArmsRoot.TransformDirection(rightFingerDirLocal),
                unarmedArmsRoot.TransformDirection(rightPalmDirLocal));

            SolveTwoBoneArmIK(_upperArmL, _forearmL, _handL, upperLenL, forearmLenL, leftWristWorld, leftPoleWorld, leftHandRot);
            SolveTwoBoneArmIK(_upperArmR, _forearmR, _handR, upperLenR, forearmLenR, rightWristWorld, rightPoleWorld, rightHandRot);

            ApplyRelaxedFingers(true);
            ApplyRelaxedFingers(false);
        }

        private void ApplyRelaxedFingers(bool isLeft)
        {
            ApplyBlendedFingers(isLeft, RelaxedFingerCurls, RelaxedFingerCurls, 0f);
        }

        private void ApplyBlendedFingers(bool isLeft, float[] curlsA, float[] curlsB, float weight)
        {
            Transform[,] fingers = isLeft ? _leftFingers : _rightFingers;
            Quaternion[,] fingersRest = isLeft ? _leftFingersRest : _rightFingersRest;
            Transform[] thumb = isLeft ? _leftThumb : _rightThumb;
            Quaternion[] thumbRest = isLeft ? _leftThumbRest : _rightThumbRest;

            float w = Mathf.Clamp01(weight);
            float zSign = isLeft ? -1f : 1f;
            for (int f = 0; f < 4; f++)
            {
                float c = Mathf.Lerp(curlsA[f], curlsB[f], w);
                if (fingers[f, 0] != null) fingers[f, 0].localRotation = fingersRest[f, 0] * Quaternion.Euler(0f, 0f, zSign * c * 0.78f);
                if (fingers[f, 1] != null) fingers[f, 1].localRotation = fingersRest[f, 1] * Quaternion.Euler(0f, 0f, zSign * c * 1.00f);
                if (fingers[f, 2] != null) fingers[f, 2].localRotation = fingersRest[f, 2] * Quaternion.Euler(0f, 0f, zSign * c * 0.65f);
            }

            float ySign = isLeft ? -1f : 1f;
            float thumbOppose = Mathf.Lerp(14f, 34f, w);
            float thumbCurl = Mathf.Lerp(10f, 28f, w);
            if (thumb[0] != null) thumb[0].localRotation = thumbRest[0] * Quaternion.Euler(thumbOppose, ySign * Mathf.Lerp(16f, 28f, w), zSign * Mathf.Lerp(12f, 24f, w));
            if (thumb[1] != null) thumb[1].localRotation = thumbRest[1] * Quaternion.Euler(thumbCurl, -ySign * 6f, zSign * Mathf.Lerp(10f, 22f, w));
            if (thumb[2] != null) thumb[2].localRotation = thumbRest[2] * Quaternion.Euler(thumbCurl * 0.8f, -ySign * 6f, zSign * Mathf.Lerp(8f, 18f, w));
        }

        private static float Smooth01(float x)
        {
            float c = Mathf.Clamp01(x);
            return c * c * (3f - 2f * c);
        }

        private static Vector3 EvalQuadBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1f - t;
            return u * u * p0 + 2f * u * t * p1 + t * t * p2;
        }

        private static Quaternion ComputeHandWorldRotation(bool isLeft, Vector3 fingerDirWorld, Vector3 palmDirWorld)
        {
            Vector3 yAxis = fingerDirWorld.normalized;
            if (yAxis.sqrMagnitude < 1e-6f) yAxis = Vector3.forward;

            Vector3 palmOrtho = palmDirWorld - Vector3.Dot(palmDirWorld, yAxis) * yAxis;
            if (palmOrtho.sqrMagnitude < 1e-6f) palmOrtho = Vector3.right;
            palmOrtho.Normalize();

            Vector3 xAxis = isLeft ? palmOrtho : -palmOrtho;
            Vector3 zAxis = Vector3.Cross(xAxis, yAxis).normalized;
            return Quaternion.LookRotation(zAxis, yAxis);
        }

        private static void SolveTwoBoneArmIK(
            Transform upperArm,
            Transform forearm,
            Transform hand,
            float upperLen,
            float forearmLen,
            Vector3 targetHandPos,
            Vector3 elbowPoleWorld,
            Quaternion targetHandRot)
        {
            Vector3 rootPos = upperArm.position;
            Vector3 toTarget = targetHandPos - rootPos;
            float dist = Mathf.Clamp(
                toTarget.magnitude,
                Mathf.Abs(upperLen - forearmLen) + 0.015f,
                (upperLen + forearmLen) * 0.992f);
            Vector3 targetDir = toTarget.sqrMagnitude > 1e-8f ? toTarget.normalized : Vector3.forward;

            Vector3 toPole = elbowPoleWorld - rootPos;
            Vector3 bendDir = toPole - Vector3.Dot(toPole, targetDir) * targetDir;
            if (bendDir.sqrMagnitude < 1e-6f) bendDir = Vector3.down;
            bendDir.Normalize();

            float cosAngle = Mathf.Clamp(
                (upperLen * upperLen + dist * dist - forearmLen * forearmLen) / (2f * upperLen * dist),
                -1f, 1f);
            float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));
            Vector3 elbowPos = rootPos + targetDir * (upperLen * cosAngle) + bendDir * (upperLen * sinAngle);

            Vector3 upperDir = (elbowPos - rootPos).normalized;
            Vector3 upperElbowOut = (bendDir - Vector3.Dot(bendDir, upperDir) * upperDir).normalized;
            if (upperElbowOut.sqrMagnitude < 1e-6f) upperElbowOut = bendDir;
            upperArm.rotation = Quaternion.LookRotation(upperElbowOut, upperDir);

            Vector3 forearmDir = (targetHandPos - forearm.position).normalized;
            if (forearmDir.sqrMagnitude < 1e-6f) forearmDir = targetDir;
            Vector3 blendedOut = Vector3.Slerp(bendDir, targetHandRot * Vector3.forward, 0.35f);
            Vector3 forearmOut = blendedOut - Vector3.Dot(blendedOut, forearmDir) * forearmDir;
            if (forearmOut.sqrMagnitude < 1e-6f) forearmOut = bendDir - Vector3.Dot(bendDir, forearmDir) * forearmDir;
            forearmOut.Normalize();
            forearm.rotation = Quaternion.LookRotation(forearmOut, forearmDir);

            hand.rotation = targetHandRot;
        }

        private static Transform FindDeepChild(Transform parent, string targetName)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name == targetName) return c;
                Transform found = FindDeepChild(c, targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
