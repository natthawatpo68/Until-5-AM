using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Drives the FPS arm rig for both shotgun actions. The left hand cycles the pump
    /// or supports the Winchester while the right hand cycles its lever.
    /// </summary>
    public class ShotgunFpsArmsAnimator : MonoBehaviour
    {
        public enum ReloadStage
        {
            Idle,
            PumpRack,
            TiltForReload,
            GrabShell,
            BringShellToPort,
            PushShellIn,
            PullHandBack,
            ReturnToPump
        }

        [Header("Rig Root (Bladed Shotgun Stance)")]
        [SerializeField] private Transform armsRigRoot = null;
        [SerializeField] private Vector3 baseRigLocalPosition = new Vector3(-0.05f, -1.58f, -0.42f);
        [SerializeField] private Vector3 reloadRigOffset = new Vector3(0.02f, 0.02f, 0.03f);
        [SerializeField] private float rigYawOffsetDeg = 42f;
        [SerializeField] private float rigScale = 0.94f;

        [Header("Shotgun Anchor References (Auto-wired)")]
        [SerializeField] private Transform weaponModelRoot = null;
        [SerializeField] private Transform pumpTransform = null;
        [SerializeField] private Transform inserterTransform = null;
        [SerializeField] private Transform triggerTransform = null;
        private Transform _lever;

        [Header("Verified Zero-Clipping Shotgun Hold (Local to ModelRoot)")]
        [SerializeField] private Vector3 rightWristGripPos = new Vector3(0.050f, -0.029f, -0.148f);
        [SerializeField] private Vector3 rightFingerGripDir = new Vector3(-0.01f, 0.08f, 0.996f);
        [SerializeField] private Vector3 rightPalmGripDir = new Vector3(-0.985f, -0.10f, -0.01f);

        [SerializeField] private Vector3 leftWristPumpBasePos = new Vector3(-0.034f, -0.084f, 0.218f);
        [SerializeField] private Vector3 leftFingerPumpDir = new Vector3(0.64f, 0.00f, 0.77f);
        [SerializeField] private Vector3 leftPalmPumpDir = new Vector3(0.04f, 0.99f, -0.12f);

        [Header("IK Pole Hints (Local to ModelRoot)")]
        [SerializeField] private Vector3 rightElbowPoleLocal = new Vector3(0.22f, -0.22f, -0.32f);
        [SerializeField] private Vector3 leftElbowPoleLocal = new Vector3(-0.34f, -0.28f, -0.02f);

        [Header("Smoothing & Anatomical Limits")]
        [SerializeField] private float handFollowSpeed = 22f;
        [SerializeField] private float fingerBlendSpeed = 18f;
        [SerializeField] private float maxWristBendAngle = 42f;

        // Verified zero-clipping wrap for Right Pinky, Ring, Middle around birdshead grip
        private static readonly float[,] RightGripWrapDeg =
        {
            { 42f, 34f, 28f }, // Pinky
            { 48f, 40f, 32f }, // Ring
            { 52f, 42f, 34f }, // Middle
        };

        // Verified zero-clipping cradle for Left fingers under wooden pump forend
        private static readonly float[,] LeftPumpWrapDeg =
        {
            { 54f, 16f, 10f }, // Pinky
            { 56f, 16f, 10f }, // Ring
            { 56f, 16f, 10f }, // Middle
            { 52f, 14f, 10f }, // Index
        };

        // Skeleton bones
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

        private Transform _leftIndexTip;
        private Transform _leftThumbTip;

        private float _upperLenL = 0.235f;
        private float _forearmLenL = 0.292f;
        private float _upperLenR = 0.235f;
        private float _forearmLenR = 0.292f;
        private bool _bonesReady;

        // Runtime state driven by ShotgunWeapon
        private ReloadStage _stage = ReloadStage.Idle;
        private ReloadStage _prevStage = ReloadStage.Idle;
        private float _stageProgress;
        private float _pumpOffsetZ;
        private float _reloadWeight;
        private float _targetReloadWeight;
        private float _triggerPullAmount;
        private float _aimWeight;

        private Transform _heldShellVisual;
        private float _shellLength = 0.064f;

        // Smoothed targets in weaponModelRoot local space
        private Vector3 _curLeftWristLocal;
        private Vector3 _curLeftFingerDir;
        private Vector3 _curLeftPalmDir;
        private Vector3 _curLeftPoleLocal;
        private Vector3 _stageEntryLeftWristLocal;

        private Vector3 _curRightWristLocal;
        private Vector3 _curRightFingerDir;
        private Vector3 _curRightPalmDir;

        private float _curLeftPumpGrip;
        private float _curLeftThumbPinch;
        private float _curRightTriggerReady;
        private readonly float[] _curLeftCurls = new float[4];
        private readonly float[] _targetLeftCurls = new float[4];
        private bool _poseInitialized;

        private Vector3 _pinchOffsetInHandL = new Vector3(0.050f, 0.097f, 0.003f);

        private void Awake()
        {
            AutoWireReferences();
            CacheBones();
        }

        private void OnEnable()
        {
            if (!_bonesReady)
            {
                AutoWireReferences();
                CacheBones();
            }

            _poseInitialized = false;
            ApplyRigTransform(0f);
        }

        public void SetWeaponReferences(
            Transform modelRoot,
            Transform pump,
            Transform inserter,
            Transform trigger,
            Transform lever = null)
        {
            weaponModelRoot = modelRoot;
            pumpTransform = pump;
            inserterTransform = inserter;
            triggerTransform = trigger;
            _lever = lever;
        }

        public void SetCombatState(float triggerPull01, float pumpOffsetZ, bool isAiming)
        {
            _triggerPullAmount = Mathf.Clamp01(triggerPull01);
            _pumpOffsetZ = pumpOffsetZ;
            _aimWeight = Mathf.Lerp(_aimWeight, isAiming ? 1f : 0f, Time.deltaTime * 12f);
        }

        public void SetReloadState(
            ReloadStage stage,
            float stageProgress01,
            bool isReloading,
            Transform heldShell = null,
            float shellLength = 0.064f)
        {
            _stage = stage;
            _stageProgress = Mathf.Clamp01(stageProgress01);
            _targetReloadWeight = isReloading ? 1f : 0f;
            _heldShellVisual = heldShell;
            if (shellLength > 0.01f) _shellLength = shellLength;
        }

        public void ResetToIdleImmediate()
        {
            _stage = ReloadStage.Idle;
            _prevStage = ReloadStage.Idle;
            _stageProgress = 0f;
            _pumpOffsetZ = 0f;
            _targetReloadWeight = 0f;
            _reloadWeight = 0f;
            _triggerPullAmount = 0f;
            _heldShellVisual = null;
            _poseInitialized = false;
        }

        private void AutoWireReferences()
        {
            if (weaponModelRoot == null)
            {
                weaponModelRoot = transform.parent != null ? transform.parent : transform;
            }
            if (armsRigRoot == null)
            {
                Transform rig = FindDeepChild(transform, "[FPS Female Arms] RIG");
                armsRigRoot = rig != null && rig.parent != null ? rig.parent : transform;
            }
            if (pumpTransform == null) pumpTransform = FindDeepChild(weaponModelRoot, "pump");
            if (inserterTransform == null) inserterTransform = FindDeepChild(weaponModelRoot, "inserter");
            if (triggerTransform == null) triggerTransform = FindDeepChild(weaponModelRoot, "trigger");
        }

        private void CacheBones()
        {
            if (armsRigRoot == null) return;

            foreach (Animator anim in armsRigRoot.GetComponentsInChildren<Animator>(true))
            {
                if (anim != null) anim.enabled = false;
            }
            foreach (SkinnedMeshRenderer smr in armsRigRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null) continue;
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _shoulderL = FindDeepChild(armsRigRoot, "Shoulder.L");
            _upperArmL = FindDeepChild(armsRigRoot, "Shoulder_2.L");
            _forearmL = FindDeepChild(armsRigRoot, "Forearm.L");
            _handL = FindDeepChild(armsRigRoot, "Hand.L");

            _shoulderR = FindDeepChild(armsRigRoot, "Shoulder.R");
            _upperArmR = FindDeepChild(armsRigRoot, "Shoulder_2.R");
            _forearmR = FindDeepChild(armsRigRoot, "Forearm.R");
            _handR = FindDeepChild(armsRigRoot, "Hand.R");

            if (_upperArmL == null || _forearmL == null || _handL == null ||
                _upperArmR == null || _forearmR == null || _handR == null)
            {
                _bonesReady = false;
                return;
            }

            _shoulderLRest = _shoulderL != null ? _shoulderL.localRotation : Quaternion.identity;
            _shoulderRRest = _shoulderR != null ? _shoulderR.localRotation : Quaternion.identity;

            for (int f = 0; f < 4; f++)
            {
                int fn = f + 1;
                for (int s = 0; s < 3; s++)
                {
                    int sn = s + 2;
                    Transform lb = FindDeepChild(_handL, $"Finger_{fn}.{sn}.L");
                    Transform rb = FindDeepChild(_handR, $"Finger_{fn}.{sn}.R");
                    _leftFingers[f, s] = lb;
                    _rightFingers[f, s] = rb;
                    _leftFingersRest[f, s] = lb != null ? lb.localRotation : Quaternion.identity;
                    _rightFingersRest[f, s] = rb != null ? rb.localRotation : Quaternion.identity;
                }
            }

            for (int s = 0; s < 3; s++)
            {
                int sn = s + 1;
                Transform lt = FindDeepChild(_handL, $"Finger_5.{sn}.L");
                Transform rt = FindDeepChild(_handR, $"Finger_5.{sn}.R");
                _leftThumb[s] = lt;
                _rightThumb[s] = rt;
                _leftThumbRest[s] = lt != null ? lt.localRotation : Quaternion.identity;
                _rightThumbRest[s] = rt != null ? rt.localRotation : Quaternion.identity;
            }

            _leftIndexTip = FindDeepChild(_handL, "Finger_4.4.L_end") ?? _leftFingers[3, 2];
            _leftThumbTip = FindDeepChild(_handL, "Finger_5.3.L_end") ?? _leftThumb[2];

            _bonesReady = true;
        }

        private void LateUpdate()
        {
            if (!_bonesReady || weaponModelRoot == null) return;

            float dt = Time.deltaTime;
            _reloadWeight = Mathf.Lerp(_reloadWeight, _targetReloadWeight, dt * 11f);
            ApplyRigTransform(_reloadWeight);

            if (_shoulderR != null) _shoulderR.localRotation = _shoulderRRest;
            if (_shoulderL != null) _shoulderL.localRotation = _shoulderLRest;

            _upperLenL = Vector3.Distance(_upperArmL.position, _forearmL.position);
            _forearmLenL = Vector3.Distance(_forearmL.position, _handL.position);
            _upperLenR = Vector3.Distance(_upperArmR.position, _forearmR.position);
            _forearmLenR = Vector3.Distance(_forearmR.position, _handR.position);

            if (_stage != _prevStage)
            {
                _stageEntryLeftWristLocal = _poseInitialized ? _curLeftWristLocal : leftWristPumpBasePos;
                _prevStage = _stage;
            }

            // Right hand stays cleanly locked onto birdshead grip
            Vector3 targetRightWrist = rightWristGripPos;
            Vector3 targetRightFinger = rightFingerGripDir;
            Vector3 targetRightPalm = rightPalmGripDir;

            ComputeLeftHandTarget(
                out Vector3 targetLeftWrist,
                out Vector3 targetLeftFinger,
                out Vector3 targetLeftPalm,
                out Vector3 targetLeftPole,
                out float targetPumpGrip,
                out float targetThumbPinch,
                out bool snapLeftImmediate,
                out Vector3 shellWorldPos,
                out Quaternion shellWorldRot,
                out bool driveHeldShell);

            bool triggerSafe = (_lever != null && _stage == ReloadStage.PumpRack)
                            || _stage == ReloadStage.TiltForReload || _stage == ReloadStage.GrabShell
                            || _stage == ReloadStage.BringShellToPort || _stage == ReloadStage.PushShellIn
                            || _stage == ReloadStage.PullHandBack;
            float targetRightTriggerReady = triggerSafe ? 0f : 1f;

            if (!_poseInitialized)
            {
                _curRightWristLocal = targetRightWrist;
                _curRightFingerDir = targetRightFinger.normalized;
                _curRightPalmDir = targetRightPalm.normalized;

                _curLeftWristLocal = targetLeftWrist;
                _curLeftFingerDir = targetLeftFinger.normalized;
                _curLeftPalmDir = targetLeftPalm.normalized;
                _curLeftPoleLocal = targetLeftPole;

                _curLeftPumpGrip = targetPumpGrip;
                _curLeftThumbPinch = targetThumbPinch;
                _curRightTriggerReady = targetRightTriggerReady;
                for (int i = 0; i < 4; i++) _curLeftCurls[i] = _targetLeftCurls[i];
                _poseInitialized = true;
            }
            else
            {
                float hLerp = 1f - Mathf.Exp(-handFollowSpeed * dt);
                float lLerp = snapLeftImmediate ? 1f : hLerp;
                float pLerp = 1f - Mathf.Exp(-12f * dt);
                float fLerp = 1f - Mathf.Exp(-fingerBlendSpeed * dt);

                _curRightWristLocal = Vector3.Lerp(_curRightWristLocal, targetRightWrist, hLerp);
                _curRightFingerDir = Vector3.Slerp(_curRightFingerDir, targetRightFinger.normalized, hLerp);
                _curRightPalmDir = Vector3.Slerp(_curRightPalmDir, targetRightPalm.normalized, hLerp);

                _curLeftWristLocal = Vector3.Lerp(_curLeftWristLocal, targetLeftWrist, lLerp);
                _curLeftFingerDir = Vector3.Slerp(_curLeftFingerDir, targetLeftFinger.normalized, lLerp);
                _curLeftPalmDir = Vector3.Slerp(_curLeftPalmDir, targetLeftPalm.normalized, lLerp);
                _curLeftPoleLocal = Vector3.Lerp(_curLeftPoleLocal, targetLeftPole, pLerp);

                _curLeftPumpGrip = Mathf.Lerp(_curLeftPumpGrip, targetPumpGrip, fLerp);
                _curLeftThumbPinch = Mathf.Lerp(_curLeftThumbPinch, targetThumbPinch, fLerp);
                _curRightTriggerReady = Mathf.Lerp(_curRightTriggerReady, targetRightTriggerReady, fLerp);
                for (int i = 0; i < 4; i++) _curLeftCurls[i] = Mathf.Lerp(_curLeftCurls[i], _targetLeftCurls[i], fLerp);
            }

            // Apply fingers BEFORE IK so live left pinch midpoint is exact
            ApplyRightFingerPoses(_curRightTriggerReady);
            ApplyLeftFingerPoses(_curLeftCurls, _curLeftPumpGrip, _curLeftThumbPinch);

            // Solve Right Arm IK
            Vector3 rightWristWorld = weaponModelRoot.TransformPoint(_curRightWristLocal);
            Vector3 rightFingerWorld = weaponModelRoot.TransformDirection(_curRightFingerDir).normalized;
            Vector3 rightPalmWorld = weaponModelRoot.TransformDirection(_curRightPalmDir).normalized;
            Vector3 rightPoleWorld = weaponModelRoot.TransformPoint(rightElbowPoleLocal);
            Quaternion rightHandRot = ComputeHandWorldRotation(false, rightFingerWorld, rightPalmWorld);
            if (_lever != null)
            {
                // The Winchester's right fingers follow the lever loop. The support hand stays still.
                Quaternion swing = _lever.rotation * Quaternion.Inverse(weaponModelRoot.rotation);
                rightWristWorld = _lever.position + swing * (rightWristWorld - _lever.position);
                rightHandRot = swing * rightHandRot;
            }

            SolveTwoBoneArmIK(
                _upperArmR, _forearmR, _handR,
                _upperLenR, _forearmLenR,
                rightWristWorld, rightPoleWorld, rightHandRot,
                maxWristBendAngle);

            // Solve Left Arm IK
            Vector3 leftFingerWorld = weaponModelRoot.TransformDirection(_curLeftFingerDir).normalized;
            Vector3 leftPalmWorld = weaponModelRoot.TransformDirection(_curLeftPalmDir).normalized;
            Quaternion leftHandRot = ComputeHandWorldRotation(true, leftFingerWorld, leftPalmWorld);

            Vector3 leftWristWorld;
            Vector3 pinchLocal = Vector3.zero;
            Vector3 shellPinchPoint = Vector3.zero;
            if (driveHeldShell)
            {
                // Anchor live midpoint of Left Index & Left Thumb fingertips onto the rear brass head of the 12-gauge shell!
                pinchLocal = MeasureCurrentLeftPinchLocal();
                shellPinchPoint = shellWorldPos - (shellWorldRot * Vector3.forward) * (_shellLength * 0.34f);
                if (_lever != null && _stage == ReloadStage.PushShellIn)
                {
                    // Release the rim as the shell slides below the top of the receiver.
                    float release = SmoothStep01((_stageProgress - 0.45f) / 0.55f);
                    shellPinchPoint += weaponModelRoot.TransformDirection(new Vector3(-0.018f, 0.043f, -0.019f)) * release;
                }
                leftWristWorld = shellPinchPoint - (leftHandRot * pinchLocal);
            }
            else
            {
                leftWristWorld = weaponModelRoot.TransformPoint(_curLeftWristLocal);
            }

            Vector3 leftPoleWorld = weaponModelRoot.TransformPoint(_curLeftPoleLocal);
            SolveTwoBoneArmIK(
                _upperArmL, _forearmL, _handL,
                _upperLenL, _forearmLenL,
                leftWristWorld, leftPoleWorld, leftHandRot,
                maxWristBendAngle);

            if (driveHeldShell)
            {
                // Refit the wrist after the bend limit changes the reach of the fingertips.
                if (_lever != null)
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        leftWristWorld = shellPinchPoint - _handL.rotation * pinchLocal;
                        SolveTwoBoneArmIK(_upperArmL, _forearmL, _handL, _upperLenL, _forearmLenL,
                            leftWristWorld, leftPoleWorld, leftHandRot, maxWristBendAngle);
                    }
                }
                _curLeftWristLocal = weaponModelRoot.InverseTransformPoint(leftWristWorld);
            }

            if (_heldShellVisual != null && driveHeldShell)
            {
                _heldShellVisual.position = shellWorldPos;
                _heldShellVisual.rotation = shellWorldRot;
            }
        }

        private void ApplyRigTransform(float reloadWeight)
        {
            if (armsRigRoot == null) return;
            armsRigRoot.localPosition = baseRigLocalPosition + reloadRigOffset * reloadWeight;
            armsRigRoot.localRotation = Quaternion.Euler(0f, 180f + rigYawOffsetDeg, 0f);
            armsRigRoot.localScale = Vector3.one * rigScale;
        }

        private void ComputeLeftHandTarget(
            out Vector3 wristLocal,
            out Vector3 fingerDir,
            out Vector3 palmDir,
            out Vector3 poleLocal,
            out float pumpGrip01,
            out float thumbPinch01,
            out bool snapImmediate,
            out Vector3 shellWorldPos,
            out Quaternion shellWorldRot,
            out bool driveHeldShell)
        {
            // Default: locked directly onto the sliding wooden pump forend (moves 1:1 with _pumpOffsetZ!)
            float stroke = _lever == null ? _pumpOffsetZ : 0f;
            Vector3 pumpHandPos = leftWristPumpBasePos + new Vector3(0f, 0f, stroke);
            wristLocal = pumpHandPos;
            fingerDir = leftFingerPumpDir;
            palmDir = leftPalmPumpDir;
            poleLocal = leftElbowPoleLocal + new Vector3(0f, 0f, stroke * 0.65f);
            pumpGrip01 = 1f;
            thumbPinch01 = 0f;
            snapImmediate = (_stage == ReloadStage.PumpRack);
            shellWorldPos = Vector3.zero;
            shellWorldRot = Quaternion.identity;
            driveHeldShell = false;
            _targetLeftCurls[0] = 54f; _targetLeftCurls[1] = 56f; _targetLeftCurls[2] = 56f; _targetLeftCurls[3] = 52f;

            if (_stage == ReloadStage.Idle || _stage == ReloadStage.PumpRack)
            {
                if (_stage == ReloadStage.Idle)
                {
                    wristLocal += new Vector3(0.002f, 0.002f, 0.003f) * _aimWeight;
                }
                return;
            }

            // Approach the open Winchester from above, or the pump's loading gate from below.
            bool topLoad = _lever != null;
            Vector3 portCenterLocal = inserterTransform != null
                ? weaponModelRoot.InverseTransformPoint(inserterTransform.position)
                : new Vector3(0f, -0.004f, 0.088f);
            if (!topLoad && inserterTransform != null) portCenterLocal += new Vector3(0f, -0.008f, 0.032f);
            Vector3 portAlignLocal = portCenterLocal + (topLoad
                ? new Vector3(-0.006f, 0.048f, -0.018f) : new Vector3(-0.004f, -0.056f, -0.044f));
            float entryPitch = topLoad ? 24f : -26f;

            Vector3 pouchLocal = new Vector3(-0.18f, -0.22f, -0.04f);

            switch (_stage)
            {
                case ReloadStage.TiltForReload:
                {
                    // Left hand drops smoothly off the pump forend downward-left as shotgun rolls to expose loading port
                    float p = SmoothStep01(_stageProgress);
                    Vector3 clearTarget = new Vector3(-0.14f, -0.17f, 0.04f);
                    wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, clearTarget, p);
                    fingerDir = Vector3.Slerp(leftFingerPumpDir.normalized, new Vector3(0.50f, -0.25f, 0.83f).normalized, p);
                    palmDir = Vector3.Slerp(leftPalmPumpDir.normalized, new Vector3(0.75f, 0.55f, -0.36f).normalized, p);
                    poleLocal = new Vector3(-0.36f, -0.34f, -0.14f);
                    pumpGrip01 = 1f - p;
                    _targetLeftCurls[0] = 66f; _targetLeftCurls[1] = 62f; _targetLeftCurls[2] = 56f; _targetLeftCurls[3] = 34f;
                    break;
                }

                case ReloadStage.GrabShell:
                {
                    // Left hand dips cleanly to shell belt/pouch and pinches a fresh red 12-gauge shell
                    float p = SmoothStep01(_stageProgress);
                    wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, pouchLocal, p);
                    fingerDir = new Vector3(0.45f, -0.35f, 0.82f);
                    palmDir = new Vector3(0.80f, 0.45f, -0.39f);
                    poleLocal = new Vector3(-0.38f, -0.38f, -0.20f);
                    pumpGrip01 = 0f;
                    float pinchBuild = SmoothStep01((p - 0.30f) / 0.70f);
                    thumbPinch01 = pinchBuild;
                    _targetLeftCurls[0] = 74f; _targetLeftCurls[1] = 70f; _targetLeftCurls[2] = 62f; _targetLeftCurls[3] = Mathf.Lerp(24f, 42f, pinchBuild);
                    break;
                }

                case ReloadStage.BringShellToPort:
                {
                    // Carry the shell around the receiver to the loading port.
                    float p = SmoothStep01(_stageProgress);
                    Vector3 pouchShellLocal = pouchLocal + new Vector3(0.055f, 0.045f, 0.075f);
                    Vector3 arcMidLocal = Vector3.Lerp(pouchShellLocal, portAlignLocal, 0.5f)
                        + (topLoad ? new Vector3(-0.105f, 0.145f, 0f) : new Vector3(-0.045f, -0.020f, 0.010f));

                    Vector3 shellLocal = EvalQuadraticBezier(pouchShellLocal, arcMidLocal, portAlignLocal, p);
                    shellWorldPos = weaponModelRoot.TransformPoint(shellLocal);

                    Quaternion alignedLocalRot = Quaternion.Euler(entryPitch, 0f, 0f);
                    Quaternion carryLocalRot = Quaternion.Euler(-12f, 24f, -18f);
                    shellWorldRot = weaponModelRoot.rotation * Quaternion.Slerp(carryLocalRot, alignedLocalRot, p);

                    driveHeldShell = true;
                    snapImmediate = true;
                    pumpGrip01 = 0f;
                    thumbPinch01 = 1f;

                    fingerDir = topLoad ? new Vector3(0.78f, -0.12f, 0.60f) : new Vector3(0.56f, 0.44f, 0.70f);
                    palmDir = topLoad ? new Vector3(0.30f, -0.85f, -0.42f) : new Vector3(0.44f, 0.78f, -0.44f);
                    poleLocal = new Vector3(-0.38f, -0.34f, -0.14f);
                    _targetLeftCurls[0] = 80f; _targetLeftCurls[1] = 76f; _targetLeftCurls[2] = 66f; _targetLeftCurls[3] = 42f;
                    break;
                }

                case ReloadStage.PushShellIn:
                {
                    float p = SmoothStep01(_stageProgress);
                    Vector3 seatedLocal = portCenterLocal + (topLoad
                        ? new Vector3(0f, -0.036f, 0.052f) : new Vector3(0f, 0.008f, 0.042f));

                    Vector3 shellLocal = Vector3.Lerp(portAlignLocal, seatedLocal, p);
                    if (topLoad) shellLocal.z -= 0.022f * Mathf.Sin(p * Mathf.PI);
                    shellWorldPos = weaponModelRoot.TransformPoint(shellLocal);
                    shellWorldRot = weaponModelRoot.rotation * Quaternion.Euler(Mathf.Lerp(entryPitch, topLoad ? 4f : -4f, p), 0f, 0f);

                    driveHeldShell = true;
                    snapImmediate = true;
                    pumpGrip01 = 0f;
                    thumbPinch01 = Mathf.Lerp(1f, 0.80f, SmoothStep01((p - 0.65f) / 0.35f));

                    fingerDir = topLoad ? new Vector3(0.78f, -0.12f, 0.60f) : new Vector3(0.52f, 0.40f, 0.75f);
                    palmDir = topLoad ? new Vector3(0.30f, -0.85f, -0.42f) : new Vector3(0.46f, 0.76f, -0.45f);
                    poleLocal = new Vector3(-0.38f, -0.32f, -0.10f);
                    _targetLeftCurls[0] = 82f; _targetLeftCurls[1] = 78f; _targetLeftCurls[2] = 68f; _targetLeftCurls[3] = 36f;
                    break;
                }

                case ReloadStage.PullHandBack:
                {
                    // Clean brief withdrawal off the loading gate after the shell clicks into the magazine tube
                    float p = SmoothStep01(_stageProgress);
                    Vector3 backLocal = _stageEntryLeftWristLocal + new Vector3(-0.040f, topLoad ? 0.065f : -0.055f, -0.025f);
                    wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, backLocal, p);
                    fingerDir = new Vector3(0.52f, 0.32f, 0.79f);
                    palmDir = new Vector3(0.48f, 0.76f, -0.43f);
                    poleLocal = new Vector3(-0.38f, -0.34f, -0.14f);
                    pumpGrip01 = 0f;
                    thumbPinch01 = Mathf.Lerp(0.75f, 0.1f, p);
                    _targetLeftCurls[0] = 72f; _targetLeftCurls[1] = 66f; _targetLeftCurls[2] = 58f; _targetLeftCurls[3] = 24f;
                    break;
                }

                case ReloadStage.ReturnToPump:
                {
                    // Smooth arc back up underneath the wooden pump forend into ready hold
                    float p = SmoothStep01(_stageProgress);
                    Vector3 midLocal = Vector3.Lerp(_stageEntryLeftWristLocal, pumpHandPos, 0.5f)
                                     + new Vector3(-0.045f, -0.035f, 0.020f);
                    wristLocal = EvalQuadraticBezier(_stageEntryLeftWristLocal, midLocal, pumpHandPos, p);
                    fingerDir = Vector3.Slerp(new Vector3(0.52f, 0.32f, 0.79f).normalized, leftFingerPumpDir.normalized, p);
                    palmDir = Vector3.Slerp(new Vector3(0.48f, 0.76f, -0.43f).normalized, leftPalmPumpDir.normalized, p);
                    poleLocal = Vector3.Lerp(new Vector3(-0.38f, -0.34f, -0.14f), leftElbowPoleLocal, p);
                    pumpGrip01 = p;
                    thumbPinch01 = 0f;
                    break;
                }
            }
        }

        private Vector3 MeasureCurrentLeftPinchLocal()
        {
            if (_handL == null || _leftIndexTip == null || _leftThumbTip == null)
            {
                return _pinchOffsetInHandL;
            }
            Vector3 tipMidWorld = 0.5f * (_leftIndexTip.position + _leftThumbTip.position);
            Vector3 local = Quaternion.Inverse(_handL.rotation) * (tipMidWorld - _handL.position);
            if (local.sqrMagnitude > 0.0005f && local.sqrMagnitude < 0.06f)
            {
                _pinchOffsetInHandL = local;
            }
            return _pinchOffsetInHandL;
        }

        private void ApplyRightFingerPoses(float triggerReady01)
        {
            for (int f = 0; f < 3; f++)
            {
                if (_rightFingers[f, 0] != null) _rightFingers[f, 0].localRotation = _rightFingersRest[f, 0] * Quaternion.Euler(0f, 0f, RightGripWrapDeg[f, 0]);
                if (_rightFingers[f, 1] != null) _rightFingers[f, 1].localRotation = _rightFingersRest[f, 1] * Quaternion.Euler(0f, 0f, RightGripWrapDeg[f, 1]);
                if (_rightFingers[f, 2] != null) _rightFingers[f, 2].localRotation = _rightFingersRest[f, 2] * Quaternion.Euler(0f, 0f, RightGripWrapDeg[f, 2]);
            }

            // Right Index finger inside shotgun trigger guard — twitches/pulls in lockstep with `triggerTransform`!
            float trigC0 = Mathf.Lerp(4f, 10f, _triggerPullAmount);
            float trigC1 = Mathf.Lerp(28f, 44f, _triggerPullAmount);
            float trigC2 = Mathf.Lerp(50f, 44f, _triggerPullAmount);

            float idxC0 = Mathf.Lerp(4f, trigC0, triggerReady01);
            float idxC1 = Mathf.Lerp(8f, trigC1, triggerReady01);
            float idxC2 = Mathf.Lerp(6f, trigC2, triggerReady01);

            if (_rightFingers[3, 0] != null) _rightFingers[3, 0].localRotation = _rightFingersRest[3, 0] * Quaternion.Euler(0f, 0f, idxC0);
            if (_rightFingers[3, 1] != null) _rightFingers[3, 1].localRotation = _rightFingersRest[3, 1] * Quaternion.Euler(0f, 0f, idxC1);
            if (_rightFingers[3, 2] != null) _rightFingers[3, 2].localRotation = _rightFingersRest[3, 2] * Quaternion.Euler(0f, 0f, idxC2);

            // Right Thumb arched cleanly over top of curved birdshead grip
            if (_rightThumb[0] != null) _rightThumb[0].localRotation = _rightThumbRest[0] * Quaternion.Euler(-54f, 52f, -12f);
            if (_rightThumb[1] != null) _rightThumb[1].localRotation = _rightThumbRest[1] * Quaternion.Euler(12f, 8f, 22f);
            if (_rightThumb[2] != null) _rightThumb[2].localRotation = _rightThumbRest[2] * Quaternion.Euler(10f, 6f, 18f);
        }

        private void ApplyLeftFingerPoses(float[] curls, float pumpGrip01, float thumbPinch01)
        {
            for (int f = 0; f < 4; f++)
            {
                float c = curls[f];
                float free0 = c * 0.82f;
                float free1 = c * 1.05f;
                float free2 = c * 0.72f;

                if (f == 3 && thumbPinch01 > 0.05f)
                {
                    free0 = Mathf.Lerp(free0, 34f, thumbPinch01);
                    free1 = Mathf.Lerp(free1, 48f, thumbPinch01);
                    free2 = Mathf.Lerp(free2, 34f, thumbPinch01);
                }

                float c0 = Mathf.Lerp(free0, LeftPumpWrapDeg[f, 0], pumpGrip01);
                float c1 = Mathf.Lerp(free1, LeftPumpWrapDeg[f, 1], pumpGrip01);
                float c2 = Mathf.Lerp(free2, LeftPumpWrapDeg[f, 2], pumpGrip01);
                // Wrap the fingertips further around the narrower Winchester forearm.
                if (_lever != null)
                {
                    c1 += 32f * pumpGrip01;
                    c2 += 22f * pumpGrip01;
                }

                if (_leftFingers[f, 0] != null) _leftFingers[f, 0].localRotation = _leftFingersRest[f, 0] * Quaternion.Euler(0f, 0f, -c0);
                if (_leftFingers[f, 1] != null) _leftFingers[f, 1].localRotation = _leftFingersRest[f, 1] * Quaternion.Euler(0f, 0f, -c1);
                if (_leftFingers[f, 2] != null) _leftFingers[f, 2].localRotation = _leftFingersRest[f, 2] * Quaternion.Euler(0f, 0f, -c2);
            }

            // Left Thumb: exterior rest on pump forend vs pinching red 12-gauge shell!
            float rx0 = Mathf.Lerp(Mathf.Lerp(10f, -24f, pumpGrip01), 28f, thumbPinch01);
            if (_lever != null) rx0 += 30f * pumpGrip01;
            float ry0 = Mathf.Lerp(Mathf.Lerp(-12f, 14f, pumpGrip01), -32f, thumbPinch01);
            float rz0 = Mathf.Lerp(Mathf.Lerp(-12f, -8f, pumpGrip01), -28f, thumbPinch01);

            float rx1 = Mathf.Lerp(Mathf.Lerp(8f, 4f, pumpGrip01), 18f, thumbPinch01);
            float ry1 = Mathf.Lerp(Mathf.Lerp(6f, 4f, pumpGrip01), 14f, thumbPinch01);
            float rz1 = Mathf.Lerp(Mathf.Lerp(-10f, -10f, pumpGrip01), -16f, thumbPinch01);

            float rx2 = Mathf.Lerp(Mathf.Lerp(6f, 4f, pumpGrip01), 18f, thumbPinch01);
            float ry2 = Mathf.Lerp(Mathf.Lerp(4f, 4f, pumpGrip01), 12f, thumbPinch01);
            float rz2 = Mathf.Lerp(Mathf.Lerp(-8f, -8f, pumpGrip01), -20f, thumbPinch01);

            if (_leftThumb[0] != null) _leftThumb[0].localRotation = _leftThumbRest[0] * Quaternion.Euler(rx0, ry0, rz0);
            if (_leftThumb[1] != null) _leftThumb[1].localRotation = _leftThumbRest[1] * Quaternion.Euler(rx1, ry1, rz1);
            if (_leftThumb[2] != null) _leftThumb[2].localRotation = _leftThumbRest[2] * Quaternion.Euler(rx2, ry2, rz2);
        }

        private static Quaternion ComputeHandWorldRotation(bool isLeft, Vector3 fingerDirWorld, Vector3 palmDirWorld)
        {
            Vector3 yAxis = fingerDirWorld.normalized;
            if (yAxis.sqrMagnitude < 1e-6f) yAxis = Vector3.forward;

            Vector3 palmOrtho = palmDirWorld - Vector3.Dot(palmDirWorld, yAxis) * yAxis;
            if (palmOrtho.sqrMagnitude < 1e-6f)
            {
                palmOrtho = Vector3.Cross(Vector3.up, yAxis);
                if (palmOrtho.sqrMagnitude < 1e-6f) palmOrtho = Vector3.right;
            }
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
            Quaternion targetHandRot,
            float maxWristBendDeg)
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
            if (bendDir.sqrMagnitude < 1e-6f)
            {
                bendDir = Vector3.Cross(targetDir, Vector3.up);
                if (bendDir.sqrMagnitude < 1e-6f) bendDir = Vector3.down;
            }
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

            Vector3 wristZ = targetHandRot * Vector3.forward;
            Vector3 blendedOut = Vector3.Slerp(bendDir, wristZ, 0.62f);
            Vector3 forearmOut = blendedOut - Vector3.Dot(blendedOut, forearmDir) * forearmDir;
            if (forearmOut.sqrMagnitude < 1e-6f)
            {
                forearmOut = bendDir - Vector3.Dot(bendDir, forearmDir) * forearmDir;
            }
            forearmOut.Normalize();
            forearm.rotation = Quaternion.LookRotation(forearmOut, forearmDir);

            Quaternion finalHandRot = targetHandRot;
            if (maxWristBendDeg > 1f)
            {
                Vector3 handY = targetHandRot * Vector3.up;
                float bendAngle = Vector3.Angle(forearmDir, handY);
                if (bendAngle > maxWristBendDeg)
                {
                    float keepRatio = maxWristBendDeg / bendAngle;
                    Vector3 clampedY = Vector3.Slerp(forearmDir, handY, keepRatio).normalized;
                    Quaternion delta = Quaternion.FromToRotation(handY, clampedY);
                    finalHandRot = delta * targetHandRot;
                }
            }
            hand.rotation = finalHandRot;
        }

        private static Vector3 EvalQuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return (u * u) * a + (2f * u * t) * b + (t * t) * c;
        }

        private static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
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
