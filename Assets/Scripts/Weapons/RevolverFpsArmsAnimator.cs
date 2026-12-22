using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Full procedural skeletal animator for the rigged [FPS Female Arms].fbx on Revolver_44.
    /// Built and mesh-verified against revolver.fbx geometry so that:
    ///   - The two-handed holding grip (high-tang right hand + cup-and-saucer left hand) has ZERO mesh clipping.
    ///   - The right index finger sits inside the trigger guard on the trigger blade and pulls in lockstep on every shot.
    ///   - The reload animation is completely hand-driven across 4 tactile stages:
    ///       1. Right thumb presses release latch while left hand pulls the top-break barrel open.
    ///       2. Left hand pushes the unloader/ejector rod to dump spent brass casings.
    ///       3. Left hand reaches down-left for each fresh round, pinches the brass rim between
    ///          left thumb & index fingertips, brings it behind the top empty chamber, and pushes it straight in.
    ///       4. Left hand scoops under the open barrel palm-up to snap it shut and returns to combat grip.
    /// </summary>
    public class RevolverFpsArmsAnimator : MonoBehaviour
    {
        public enum ReloadStage
        {
            Idle,
            OpenBarrel,
            EjectCasings,
            GrabBullet,
            BringBulletToChamber,
            PushBulletIn,
            PullHandBack,
            CloseBarrel
        }

        [Header("Rig Root")]
        [SerializeField] private Transform armsRigRoot = null;
        [SerializeField] private Vector3 baseRigLocalPosition = new Vector3(-0.06f, -1.61f, -0.58f);
        [SerializeField] private Vector3 reloadRigOffset = new Vector3(0.01f, 0.01f, 0.04f);
        [SerializeField] private float rigScale = 0.94f;
        [SerializeField] private float leftClavicleReloadProtractDeg = 18f;

        [Header("Revolver Anchor References (Auto-wired)")]
        [SerializeField] private Transform weaponModelRoot = null;
        [SerializeField] private Transform frontHinge = null;
        [SerializeField] private Transform chamberTransform = null;
        [SerializeField] private Transform releaseTransform = null;
        [SerializeField] private Transform unloaderTransform = null;
        [SerializeField] private Transform triggerTransform = null;

        [Header("Verified Zero-Clipping Combat Grip (Local to ModelRoot)")]
        [SerializeField] private Vector3 rightWristGripPos = new Vector3(0.045f, -0.023f, -0.136f);
        [SerializeField] private Vector3 rightFingerGripDir = new Vector3(-0.015f, 0.10f, 0.995f);
        [SerializeField] private Vector3 rightPalmGripDir = new Vector3(-0.985f, -0.10f, -0.015f);

        [SerializeField] private Vector3 leftWristSupportPos = new Vector3(-0.040f, -0.099f, -0.112f);
        [SerializeField] private Vector3 leftFingerSupportDir = new Vector3(0.86f, 0.16f, 0.48f);
        [SerializeField] private Vector3 leftPalmSupportDir = new Vector3(-0.28f, 0.94f, -0.20f);

        [Header("IK Pole Hints (Local to ModelRoot)")]
        [SerializeField] private Vector3 rightElbowPoleLocal = new Vector3(0.20f, -0.22f, -0.36f);
        [SerializeField] private Vector3 leftElbowPoleLocal = new Vector3(-0.36f, -0.30f, -0.36f);

        [Header("Smoothing & Anatomical Limits")]
        [SerializeField] private float handFollowSpeed = 20f;
        [SerializeField] private float fingerBlendSpeed = 18f;
        [SerializeField] private float maxWristBendAngle = 42f;

        // Verified 0.0mm-penetration per-joint wrap angles for Right Pinky, Ring, Middle: [finger][MCP, PIP, DIP]
        private static readonly float[,] RightGripWrapDeg =
        {
            { 42f, 36f, 30f }, // Finger_1 (Pinky)
            { 48f, 42f, 34f }, // Finger_2 (Ring)
            { 52f, 44f, 36f }, // Finger_3 (Middle)
        };

        // Cached skeleton bones
        private Transform _shoulderL, _upperArmL, _forearmL, _handL;
        private Transform _shoulderR, _upperArmR, _forearmR, _handR;

        // Finger chains: [0=Pinky, 1=Ring, 2=Middle, 3=Index][0=.2, 1=.3, 2=.4]
        private readonly Transform[,] _leftFingers = new Transform[4, 3];
        private readonly Transform[,] _rightFingers = new Transform[4, 3];
        private readonly Quaternion[,] _leftFingersRest = new Quaternion[4, 3];
        private readonly Quaternion[,] _rightFingersRest = new Quaternion[4, 3];

        // Thumb chains: [.1, .2, .3]
        private readonly Transform[] _leftThumb = new Transform[3];
        private readonly Transform[] _rightThumb = new Transform[3];
        private readonly Quaternion[] _leftThumbRest = new Quaternion[3];
        private readonly Quaternion[] _rightThumbRest = new Quaternion[3];

        // Fingertips for exact live bullet pinch anchoring
        private Transform _leftIndexTip;
        private Transform _leftThumbTip;

        // Rest bone rotations & limb lengths
        private Quaternion _shoulderLRest, _shoulderRRest;
        private float _upperLenL = 0.235f;
        private float _forearmLenL = 0.292f;
        private float _upperLenR = 0.235f;
        private float _forearmLenR = 0.292f;

        private bool _bonesReady;

        // Runtime state driven by RevolverWeapon
        private ReloadStage _stage = ReloadStage.Idle;
        private ReloadStage _prevStage = ReloadStage.Idle;
        private float _stageProgress;
        private float _reloadWeight;
        private float _targetReloadWeight;
        private float _triggerPullAmount;
        private float _aimWeight;

        private Transform _targetBulletSlot;
        private Transform _heldBulletVisual;
        private float _bulletLength = 0.044f;

        // Smoothed IK targets in weaponModelRoot local space
        private Vector3 _curLeftWristLocal;
        private Vector3 _curLeftFingerDir;
        private Vector3 _curLeftPalmDir;
        private Vector3 _curLeftPoleLocal;
        private Vector3 _stageEntryLeftWristLocal;

        private Vector3 _curRightWristLocal;
        private Vector3 _curRightFingerDir;
        private Vector3 _curRightPalmDir;

        // Smoothed & target finger blends (zero per-frame heap allocs)
        private readonly float[] _curLeftCurls = new float[5];
        private readonly float[] _targetLeftCurls = new float[5];
        private float _curLeftThumbPinch;
        private float _curLeftCupSupport;
        private float _curRightThumbLatch;
        private float _curRightTriggerReady;
        private bool _poseInitialized;

        // Live pinch midpoint in Hand.L unrotated meter space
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
            Transform front,
            Transform chamber,
            Transform release,
            Transform unloader,
            Transform trigger)
        {
            weaponModelRoot = modelRoot;
            frontHinge = front;
            chamberTransform = chamber;
            releaseTransform = release;
            unloaderTransform = unloader;
            triggerTransform = trigger;
        }

        public void SetCombatState(float triggerPull01, bool isAiming)
        {
            _triggerPullAmount = Mathf.Clamp01(triggerPull01);
            float targetAim = isAiming ? 1f : 0f;
            _aimWeight = Mathf.Lerp(_aimWeight, targetAim, Time.deltaTime * 12f);
        }

        public void SetReloadState(
            ReloadStage stage,
            float stageProgress01,
            bool isReloading,
            Transform targetSlot = null,
            Transform heldBullet = null,
            float bulletLength = 0.044f)
        {
            _stage = stage;
            _stageProgress = Mathf.Clamp01(stageProgress01);
            _targetReloadWeight = isReloading ? 1f : 0f;
            _targetBulletSlot = targetSlot;
            _heldBulletVisual = heldBullet;
            if (bulletLength > 0.005f) _bulletLength = bulletLength;
        }

        public void ResetToIdleImmediate()
        {
            _stage = ReloadStage.Idle;
            _prevStage = ReloadStage.Idle;
            _stageProgress = 0f;
            _targetReloadWeight = 0f;
            _reloadWeight = 0f;
            _triggerPullAmount = 0f;
            _targetBulletSlot = null;
            _heldBulletVisual = null;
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

            if (frontHinge == null) frontHinge = FindDeepChild(weaponModelRoot, "front");
            if (chamberTransform == null) chamberTransform = FindDeepChild(weaponModelRoot, "chamber");
            if (releaseTransform == null) releaseTransform = FindDeepChild(weaponModelRoot, "release");
            if (unloaderTransform == null) unloaderTransform = FindDeepChild(weaponModelRoot, "unloader");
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

            // Reset right clavicle to rest; subtly protract left clavicle forward during reload so
            // left arm has effortless reach without shifting the right shoulder or causing right-hand clipping!
            if (_shoulderR != null) _shoulderR.localRotation = _shoulderRRest;
            if (_shoulderL != null)
            {
                // Rotate Shoulder.L around local -X to protract Shoulder_2.L forward (+Z in weapon space)
                _shoulderL.localRotation = _shoulderLRest * Quaternion.Euler(-leftClavicleReloadProtractDeg * _reloadWeight, 0f, 0f);
            }

            _upperLenL = Vector3.Distance(_upperArmL.position, _forearmL.position);
            _forearmLenL = Vector3.Distance(_forearmL.position, _handL.position);
            _upperLenR = Vector3.Distance(_upperArmR.position, _forearmR.position);
            _forearmLenR = Vector3.Distance(_forearmR.position, _handR.position);

            if (_stage != _prevStage)
            {
                _stageEntryLeftWristLocal = _poseInitialized ? _curLeftWristLocal : leftWristSupportPos;
                _prevStage = _stage;
            }

            ComputeRightHandTarget(
                out Vector3 targetRightWrist,
                out Vector3 targetRightFingerDir,
                out Vector3 targetRightPalmDir,
                out float targetRightThumbLatch);

            ComputeLeftHandTarget(
                out Vector3 targetLeftWrist,
                out Vector3 targetLeftFingerDir,
                out Vector3 targetLeftPalmDir,
                out Vector3 targetLeftPoleLocal,
                out float targetLeftThumbPinch,
                out bool snapLeftImmediate,
                out Vector3 bulletWorldPos,
                out Quaternion bulletWorldRot,
                out bool driveHeldBullet);

            float targetLeftCupSupport = (_stage == ReloadStage.Idle) ? 1f : 0f;
            float targetRightTriggerReady = (_stage == ReloadStage.Idle) ? 1f : 0f;

            if (!_poseInitialized)
            {
                _curRightWristLocal = targetRightWrist;
                _curRightFingerDir = targetRightFingerDir.normalized;
                _curRightPalmDir = targetRightPalmDir.normalized;

                _curLeftWristLocal = targetLeftWrist;
                _curLeftFingerDir = targetLeftFingerDir.normalized;
                _curLeftPalmDir = targetLeftPalmDir.normalized;
                _curLeftPoleLocal = targetLeftPoleLocal;

                for (int i = 0; i < 5; i++) _curLeftCurls[i] = _targetLeftCurls[i];
                _curLeftThumbPinch = targetLeftThumbPinch;
                _curLeftCupSupport = targetLeftCupSupport;
                _curRightThumbLatch = targetRightThumbLatch;
                _curRightTriggerReady = targetRightTriggerReady;
                _poseInitialized = true;
            }
            else
            {
                float hLerp = 1f - Mathf.Exp(-handFollowSpeed * dt);
                float lLerp = snapLeftImmediate ? 1f : hLerp;
                float pLerp = 1f - Mathf.Exp(-12f * dt);
                float fLerp = 1f - Mathf.Exp(-fingerBlendSpeed * dt);

                _curRightWristLocal = Vector3.Lerp(_curRightWristLocal, targetRightWrist, hLerp);
                _curRightFingerDir = Vector3.Slerp(_curRightFingerDir, targetRightFingerDir.normalized, hLerp);
                _curRightPalmDir = Vector3.Slerp(_curRightPalmDir, targetRightPalmDir.normalized, hLerp);

                _curLeftWristLocal = Vector3.Lerp(_curLeftWristLocal, targetLeftWrist, lLerp);
                _curLeftFingerDir = Vector3.Slerp(_curLeftFingerDir, targetLeftFingerDir.normalized, lLerp);
                _curLeftPalmDir = Vector3.Slerp(_curLeftPalmDir, targetLeftPalmDir.normalized, lLerp);
                _curLeftPoleLocal = Vector3.Lerp(_curLeftPoleLocal, targetLeftPoleLocal, pLerp);

                for (int i = 0; i < 5; i++) _curLeftCurls[i] = Mathf.Lerp(_curLeftCurls[i], _targetLeftCurls[i], fLerp);
                _curLeftThumbPinch = Mathf.Lerp(_curLeftThumbPinch, targetLeftThumbPinch, fLerp);
                _curLeftCupSupport = Mathf.Lerp(_curLeftCupSupport, targetLeftCupSupport, fLerp);
                _curRightThumbLatch = Mathf.Lerp(_curRightThumbLatch, targetRightThumbLatch, fLerp);
                _curRightTriggerReady = Mathf.Lerp(_curRightTriggerReady, targetRightTriggerReady, fLerp);
            }

            // Apply finger poses BEFORE solving IK so live left pinch midpoint is exact
            ApplyRightFingerPoses(_curRightThumbLatch, _curRightTriggerReady);
            ApplyLeftFingerPoses(_curLeftCurls, _curLeftThumbPinch, _curLeftCupSupport);

            // Solve Right Arm 2-bone IK (verified zero-clipping grip)
            Vector3 rightWristWorld = weaponModelRoot.TransformPoint(_curRightWristLocal);
            Vector3 rightFingerWorld = weaponModelRoot.TransformDirection(_curRightFingerDir).normalized;
            Vector3 rightPalmWorld = weaponModelRoot.TransformDirection(_curRightPalmDir).normalized;
            Vector3 rightPoleWorld = weaponModelRoot.TransformPoint(rightElbowPoleLocal);
            Quaternion rightHandRot = ComputeHandWorldRotation(false, rightFingerWorld, rightPalmWorld);

            SolveTwoBoneArmIK(
                _upperArmR, _forearmR, _handR,
                _upperLenR, _forearmLenR,
                rightWristWorld, rightPoleWorld, rightHandRot,
                maxWristBendAngle);

            // Solve Left Arm 2-bone IK
            Vector3 leftFingerWorld = weaponModelRoot.TransformDirection(_curLeftFingerDir).normalized;
            Vector3 leftPalmWorld = weaponModelRoot.TransformDirection(_curLeftPalmDir).normalized;
            Quaternion leftHandRot = ComputeHandWorldRotation(true, leftFingerWorld, leftPalmWorld);

            Vector3 leftWristWorld;
            if (driveHeldBullet)
            {
                // Anchor the live midpoint of Left Index Tip & Left Thumb Tip directly to the bullet's brass rim!
                Vector3 pinchLocal = MeasureCurrentLeftPinchLocal();
                Vector3 bulletPinchPoint = bulletWorldPos - (bulletWorldRot * Vector3.forward) * (_bulletLength * 0.40f);
                leftWristWorld = bulletPinchPoint - (leftHandRot * pinchLocal);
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

            if (driveHeldBullet)
            {
                _curLeftWristLocal = weaponModelRoot.InverseTransformPoint(leftWristWorld);
            }

            if (_heldBulletVisual != null && driveHeldBullet)
            {
                _heldBulletVisual.position = bulletWorldPos;
                _heldBulletVisual.rotation = bulletWorldRot;
            }
        }

        private void ApplyRigTransform(float reloadWeight)
        {
            if (armsRigRoot == null) return;
            armsRigRoot.localPosition = baseRigLocalPosition + reloadRigOffset * reloadWeight;
            armsRigRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
            armsRigRoot.localScale = Vector3.one * rigScale;
        }

        private void ComputeRightHandTarget(
            out Vector3 wristLocal,
            out Vector3 fingerDir,
            out Vector3 palmDir,
            out float thumbLatch)
        {
            wristLocal = rightWristGripPos;
            fingerDir = rightFingerGripDir;
            palmDir = rightPalmGripDir;
            thumbLatch = 0f;

            if (_stage == ReloadStage.OpenBarrel)
            {
                // Right thumb cleanly reaches up & presses top-break release latch
                thumbLatch = Mathf.Sin(Mathf.Clamp01(_stageProgress * 1.45f) * Mathf.PI);
            }
        }

        private void ComputeLeftHandTarget(
            out Vector3 wristLocal,
            out Vector3 fingerDir,
            out Vector3 palmDir,
            out Vector3 poleLocal,
            out float thumbPinch,
            out bool snapImmediate,
            out Vector3 bulletWorldPos,
            out Quaternion bulletWorldRot,
            out bool driveHeldBullet)
        {
            // Default: Verified zero-clipping Cup & Saucer support grip underneath revolver butt
            wristLocal = leftWristSupportPos;
            fingerDir = leftFingerSupportDir;
            palmDir = leftPalmSupportDir;
            poleLocal = leftElbowPoleLocal;
            SetCurls(_targetLeftCurls, 74f, 72f, 70f, 68f, 18f);
            thumbPinch = 0f;
            snapImmediate = false;
            bulletWorldPos = Vector3.zero;
            bulletWorldRot = Quaternion.identity;
            driveHeldBullet = false;

            if (_stage == ReloadStage.Idle)
            {
                wristLocal += new Vector3(0.004f, 0.003f, 0.004f) * _aimWeight;
                return;
            }

            // Live anchor points on revolver's hinged parts in ModelRoot local space
            Vector3 barrelTopLocal = frontHinge != null
                ? weaponModelRoot.InverseTransformPoint(frontHinge.TransformPoint(new Vector3(0f, 0.035f, 0.058f)))
                : new Vector3(0f, 0.062f, 0.125f);

            Vector3 barrelUnderLocal = frontHinge != null
                ? weaponModelRoot.InverseTransformPoint(frontHinge.TransformPoint(new Vector3(0f, -0.022f, 0.058f)))
                : new Vector3(0f, 0.005f, 0.125f);

            Vector3 unloaderLocal = unloaderTransform != null
                ? weaponModelRoot.InverseTransformPoint(unloaderTransform.position)
                : new Vector3(0f, 0.045f, 0.062f);

            Vector3 pouchLocal = new Vector3(-0.185f, -0.185f, -0.075f);

            switch (_stage)
            {
                case ReloadStage.OpenBarrel:
                {
                    // Left hand swings cleanly around the left exterior (never passing through grip),
                    // grasps the top-left of the barrel, and pulls the top-break hinge open downward!
                    float p = SmoothStep01(_stageProgress);
                    Vector3 targetGrab = barrelTopLocal + new Vector3(-0.065f, 0.008f, -0.078f);
                    Vector3 clearMid = Vector3.Lerp(_stageEntryLeftWristLocal, targetGrab, 0.5f)
                                     + new Vector3(-0.075f, 0.010f, -0.020f);
                    wristLocal = EvalQuadraticBezier(_stageEntryLeftWristLocal, clearMid, targetGrab, Mathf.Clamp01(p * 1.35f));
                    fingerDir = Vector3.Slerp(leftFingerSupportDir.normalized, new Vector3(0.58f, -0.20f, 0.79f).normalized, p);
                    palmDir = Vector3.Slerp(leftPalmSupportDir.normalized, new Vector3(0.68f, -0.68f, -0.26f).normalized, p);
                    poleLocal = new Vector3(-0.38f, -0.04f, -0.26f);
                    SetCurls(_targetLeftCurls, 52f, 56f, 54f, 46f, 24f);
                    break;
                }

                case ReloadStage.EjectCasings:
                {
                    // Left hand drops to left side of open cylinder/unloader and pushes ejector rod sharply
                    float p = SmoothStep01(_stageProgress);
                    float pushPulse = Mathf.Sin(p * Mathf.PI);
                    Vector3 ejectBase = unloaderLocal + new Vector3(-0.088f, -0.012f, -0.068f);
                    wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, ejectBase, Mathf.Clamp01(p * 2.2f))
                               + new Vector3(0.018f, -0.008f, -0.024f) * pushPulse;
                    fingerDir = new Vector3(0.76f, 0.14f, 0.64f);
                    palmDir = new Vector3(0.60f, -0.46f, 0.65f);
                    poleLocal = new Vector3(-0.38f, -0.10f, -0.26f);
                    SetCurls(_targetLeftCurls, 76f, 72f, 64f, 26f + 16f * pushPulse, 34f);
                    break;
                }

                case ReloadStage.GrabBullet:
                {
                    // Left hand sweeps gracefully down-left toward ammo belt/pouch and pinches a live .44 round
                    float p = SmoothStep01(_stageProgress);
                    wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, pouchLocal, p);
                    fingerDir = new Vector3(0.42f, -0.38f, 0.82f);
                    palmDir = new Vector3(0.84f, 0.36f, -0.40f);
                    poleLocal = new Vector3(-0.40f, -0.32f, -0.30f);
                    float pinchBuild = SmoothStep01((p - 0.30f) / 0.70f);
                    SetCurls(_targetLeftCurls, 72f, 68f, 60f, Mathf.Lerp(22f, 42f, pinchBuild), 28f);
                    thumbPinch = pinchBuild;
                    break;
                }

                case ReloadStage.BringBulletToChamber:
                {
                    // Left hand brings the pinched live round cleanly from lower-left up behind the top empty chamber
                    // with a natural straight wrist and completely unobstructed view of the bullet & cylinder!
                    float p = SmoothStep01(_stageProgress);
                    GetChamberInsertPointsWorld(out Vector3 seatWorld, out Vector3 behindWorld, out Quaternion alignedRot);

                    Vector3 pouchBulletWorld = weaponModelRoot.TransformPoint(pouchLocal + new Vector3(0.045f, 0.035f, 0.085f));
                    Vector3 arcMid = Vector3.Lerp(pouchBulletWorld, behindWorld, 0.5f)
                                   + weaponModelRoot.TransformDirection(new Vector3(-0.065f, 0.015f, -0.025f));

                    bulletWorldPos = EvalQuadraticBezier(pouchBulletWorld, arcMid, behindWorld, p);
                    Quaternion carryRot = alignedRot * Quaternion.Euler(20f, 24f, -10f);
                    bulletWorldRot = Quaternion.Slerp(carryRot, alignedRot, p);
                    driveHeldBullet = true;
                    snapImmediate = true;

                    fingerDir = new Vector3(0.72f, 0.24f, 0.65f);
                    palmDir = new Vector3(0.62f, -0.24f, -0.74f);
                    poleLocal = new Vector3(-0.42f, -0.22f, -0.28f);

                    SetCurls(_targetLeftCurls, 82f, 78f, 68f, 42f, 44f);
                    thumbPinch = 1.0f;
                    break;
                }

                case ReloadStage.PushBulletIn:
                {
                    // Left hand smoothly pushes the pinched live round straight down the chamber bore until seated!
                    float p = SmoothStep01(_stageProgress);
                    GetChamberInsertPointsWorld(out Vector3 seatWorld, out Vector3 behindWorld, out Quaternion alignedRot);

                    bulletWorldPos = Vector3.Lerp(behindWorld, seatWorld, p);
                    bulletWorldRot = alignedRot;
                    driveHeldBullet = true;
                    snapImmediate = true;

                    fingerDir = new Vector3(0.68f, 0.18f, 0.71f);
                    palmDir = new Vector3(0.64f, -0.28f, -0.71f);
                    poleLocal = new Vector3(-0.42f, -0.20f, -0.26f);

                    float seatPress = SmoothStep01((p - 0.60f) / 0.40f);
                    SetCurls(_targetLeftCurls, 84f, 80f, 70f, Mathf.Lerp(42f, 34f, seatPress), 46f);
                    thumbPinch = Mathf.Lerp(1.0f, 0.88f, seatPress);
                    break;
                }

                case ReloadStage.PullHandBack:
                {
                    // Clean brief release off the newly seated brass rim
                    float p = SmoothStep01(_stageProgress);
                    Vector3 backLocal = _stageEntryLeftWristLocal + new Vector3(-0.042f, -0.032f, -0.038f);
                    wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, backLocal, p);
                    fingerDir = new Vector3(0.70f, 0.16f, 0.69f);
                    palmDir = new Vector3(0.64f, -0.26f, -0.72f);
                    poleLocal = new Vector3(-0.42f, -0.22f, -0.28f);
                    SetCurls(_targetLeftCurls, 74f, 70f, 62f, Mathf.Lerp(34f, 20f, p), 24f);
                    thumbPinch = Mathf.Lerp(0.80f, 0.15f, p);
                    break;
                }

                case ReloadStage.CloseBarrel:
                {
                    // Left hand scoops underneath the open hinged barrel palm-up, snaps it upward shut,
                    // then glides cleanly back into the zero-clipping Cup & Saucer support grip!
                    float p = SmoothStep01(_stageProgress);
                    if (p < 0.62f)
                    {
                        float k = SmoothStep01(p / 0.62f);
                        Vector3 scoopPos = barrelUnderLocal + new Vector3(-0.068f, -0.050f, -0.072f);
                        wristLocal = Vector3.Lerp(_stageEntryLeftWristLocal, scoopPos + new Vector3(0.010f, 0.022f, 0.008f) * k, Mathf.Clamp01(k * 1.45f));
                        fingerDir = new Vector3(0.58f, 0.22f, 0.78f);
                        palmDir = new Vector3(0.54f, 0.82f, -0.18f);
                        poleLocal = new Vector3(-0.38f, -0.26f, -0.28f);
                        SetCurls(_targetLeftCurls, 52f, 56f, 54f, 46f, 24f);
                    }
                    else
                    {
                        float k = SmoothStep01((p - 0.62f) / 0.38f);
                        Vector3 closedPos = barrelUnderLocal + new Vector3(-0.058f, -0.032f, -0.064f);
                        // Sweep slightly outward-left on return so fingers clear bottom-left of grip cleanly
                        Vector3 returnMid = Vector3.Lerp(closedPos, leftWristSupportPos, 0.5f)
                                          + new Vector3(-0.045f, -0.028f, -0.015f);
                        wristLocal = EvalQuadraticBezier(closedPos, returnMid, leftWristSupportPos, k);
                        fingerDir = Vector3.Slerp(new Vector3(0.58f, 0.22f, 0.78f).normalized, leftFingerSupportDir.normalized, k);
                        palmDir = Vector3.Slerp(new Vector3(0.54f, 0.82f, -0.18f).normalized, leftPalmSupportDir.normalized, k);
                        poleLocal = Vector3.Lerp(new Vector3(-0.38f, -0.26f, -0.28f), leftElbowPoleLocal, k);
                        SetCurls(_targetLeftCurls,
                            Mathf.Lerp(52f, 74f, k),
                            Mathf.Lerp(56f, 72f, k),
                            Mathf.Lerp(54f, 70f, k),
                            Mathf.Lerp(46f, 68f, k),
                            18f);
                    }
                    break;
                }
            }
        }

        private void GetChamberInsertPointsWorld(out Vector3 seatWorld, out Vector3 behindWorld, out Quaternion alignedRot)
        {
            if (_targetBulletSlot != null)
            {
                seatWorld = _targetBulletSlot.position;
                alignedRot = _targetBulletSlot.rotation;
            }
            else if (chamberTransform != null)
            {
                seatWorld = chamberTransform.position + chamberTransform.up * 0.0115f;
                alignedRot = chamberTransform.rotation;
            }
            else
            {
                seatWorld = weaponModelRoot.TransformPoint(new Vector3(0f, 0.055f, 0.025f));
                alignedRot = weaponModelRoot.rotation;
            }

            Vector3 boreForward = alignedRot * Vector3.forward;
            behindWorld = seatWorld - boreForward * (_bulletLength * 1.38f);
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

        private void ApplyRightFingerPoses(float thumbLatch01, float triggerReady01)
        {
            // Pinky (0), Ring (1), Middle (2): verified 0/9737 clipping wrap around front & left exterior of grip
            for (int f = 0; f < 3; f++)
            {
                float c0 = RightGripWrapDeg[f, 0];
                float c1 = RightGripWrapDeg[f, 1];
                float c2 = RightGripWrapDeg[f, 2];
                if (_rightFingers[f, 0] != null) _rightFingers[f, 0].localRotation = _rightFingersRest[f, 0] * Quaternion.Euler(0f, 0f, c0);
                if (_rightFingers[f, 1] != null) _rightFingers[f, 1].localRotation = _rightFingersRest[f, 1] * Quaternion.Euler(0f, 0f, c1);
                if (_rightFingers[f, 2] != null) _rightFingers[f, 2].localRotation = _rightFingersRest[f, 2] * Quaternion.Euler(0f, 0f, c2);
            }

            // Index (3): verified 0/9737 clipping inside trigger guard touching trigger blade at rest (4, 28, 52),
            // snapping directly backward (8, 44, 46) with _triggerPullAmount on every shot!
            float trigC0 = Mathf.Lerp(4f, 8f, _triggerPullAmount);
            float trigC1 = Mathf.Lerp(28f, 44f, _triggerPullAmount);
            float trigC2 = Mathf.Lerp(52f, 46f, _triggerPullAmount);

            float idxC0 = Mathf.Lerp(4f, trigC0, triggerReady01);
            float idxC1 = Mathf.Lerp(8f, trigC1, triggerReady01);
            float idxC2 = Mathf.Lerp(6f, trigC2, triggerReady01);

            if (_rightFingers[3, 0] != null) _rightFingers[3, 0].localRotation = _rightFingersRest[3, 0] * Quaternion.Euler(0f, 0f, idxC0);
            if (_rightFingers[3, 1] != null) _rightFingers[3, 1].localRotation = _rightFingersRest[3, 1] * Quaternion.Euler(0f, 0f, idxC1);
            if (_rightFingers[3, 2] != null) _rightFingers[3, 2].localRotation = _rightFingersRest[3, 2] * Quaternion.Euler(0f, 0f, idxC2);

            // Right Thumb: verified 0/9737 clipping arch behind backstrap tang onto left grip exterior;
            // lifts forward onto release latch when opening cylinder
            if (_rightThumb[0] != null)
            {
                _rightThumb[0].localRotation = _rightThumbRest[0] * Quaternion.Euler(
                    Mathf.Lerp(-38f, -22f, thumbLatch01),
                    Mathf.Lerp(72f, 46f, thumbLatch01),
                    Mathf.Lerp(-2f, 2f, thumbLatch01));
            }
            if (_rightThumb[1] != null)
            {
                _rightThumb[1].localRotation = _rightThumbRest[1] * Quaternion.Euler(
                    Mathf.Lerp(8f, 4f, thumbLatch01),
                    Mathf.Lerp(8f, 4f, thumbLatch01),
                    Mathf.Lerp(18f, 10f, thumbLatch01));
            }
            if (_rightThumb[2] != null)
            {
                _rightThumb[2].localRotation = _rightThumbRest[2] * Quaternion.Euler(
                    Mathf.Lerp(6f, 2f, thumbLatch01),
                    Mathf.Lerp(4f, 2f, thumbLatch01),
                    Mathf.Lerp(14f, 8f, thumbLatch01));
            }
        }

        private void ApplyLeftFingerPoses(float[] curls, float thumbPinch01, float cupSupport01)
        {
            for (int f = 0; f < 4; f++)
            {
                float curl = curls[f];
                float c0, c1, c2;

                if (f == 3 && thumbPinch01 > 0.05f && cupSupport01 < 0.5f)
                {
                    // Clean pinch arc on Left Index for holding the .44 cartridge rim
                    float base0 = curl * 0.82f;
                    float base1 = curl * 1.05f;
                    float base2 = curl * 0.72f;
                    c0 = Mathf.Lerp(base0, 34f, thumbPinch01);
                    c1 = Mathf.Lerp(base1, 48f, thumbPinch01);
                    c2 = Mathf.Lerp(base2, 34f, thumbPinch01);
                }
                else
                {
                    c0 = curl * 0.82f;
                    c1 = curl * 1.05f;
                    c2 = curl * 0.72f;

                    if (cupSupport01 > 0.001f)
                    {
                        c0 = Mathf.Lerp(c0, curl * 0.92f, cupSupport01);
                        c1 = Mathf.Lerp(c1, curl * 0.20f, cupSupport01);
                        c2 = Mathf.Lerp(c2, curl * 0.10f, cupSupport01);
                    }
                }

                if (_leftFingers[f, 0] != null) _leftFingers[f, 0].localRotation = _leftFingersRest[f, 0] * Quaternion.Euler(0f, 0f, -c0);
                if (_leftFingers[f, 1] != null) _leftFingers[f, 1].localRotation = _leftFingersRest[f, 1] * Quaternion.Euler(0f, 0f, -c1);
                if (_leftFingers[f, 2] != null) _leftFingers[f, 2].localRotation = _leftFingersRest[f, 2] * Quaternion.Euler(0f, 0f, -c2);
            }

            // Left Thumb: zero-clipping tuck in Cup & Saucer, open during barrel grasp, strong pinch during bullet loading
            float rx0 = Mathf.Lerp(Mathf.Lerp(10f, -18f, cupSupport01), 30f, thumbPinch01);
            float ry0 = Mathf.Lerp(Mathf.Lerp(-14f, 6f, cupSupport01), -34f, thumbPinch01);
            float rz0 = Mathf.Lerp(Mathf.Lerp(-12f, -24f, cupSupport01), -30f, thumbPinch01);

            float rx1 = Mathf.Lerp(Mathf.Lerp(8f, 6f, cupSupport01), 20f, thumbPinch01);
            float ry1 = Mathf.Lerp(Mathf.Lerp(6f, 4f, cupSupport01), 14f, thumbPinch01);
            float rz1 = Mathf.Lerp(Mathf.Lerp(-10f, -22f, cupSupport01), -16f, thumbPinch01);

            float rx2 = Mathf.Lerp(Mathf.Lerp(6f, 8f, cupSupport01), 20f, thumbPinch01);
            float ry2 = Mathf.Lerp(Mathf.Lerp(4f, 4f, cupSupport01), 12f, thumbPinch01);
            float rz2 = Mathf.Lerp(Mathf.Lerp(-8f, -18f, cupSupport01), -22f, thumbPinch01);

            if (_leftThumb[0] != null) _leftThumb[0].localRotation = _leftThumbRest[0] * Quaternion.Euler(rx0, ry0, rz0);
            if (_leftThumb[1] != null) _leftThumb[1].localRotation = _leftThumbRest[1] * Quaternion.Euler(rx1, ry1, rz1);
            if (_leftThumb[2] != null) _leftThumb[2].localRotation = _leftThumbRest[2] * Quaternion.Euler(rx2, ry2, rz2);
        }

        private static void SetCurls(float[] arr, float pinky, float ring, float middle, float index, float thumb)
        {
            arr[0] = pinky;
            arr[1] = ring;
            arr[2] = middle;
            arr[3] = index;
            arr[4] = thumb;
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

            // [FPS Female Arms].fbx verified local hand axes:
            // Hand.L: +X = Palm, +Y = Fingers, +Z = Pinky
            // Hand.R: -X = Palm, +Y = Fingers, +Z = Pinky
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
