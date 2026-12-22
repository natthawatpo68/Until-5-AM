using System.Collections.Generic;
using UnityEngine;

namespace Until5AM.Enemy
{
    /// <summary>
    /// Procedural 2-legged horror running animator tailored for the Ghost (Scratch_Slendrina) Bip01 rig.
    /// Automatically detects the skeleton's true center and facing basis from the rest pose
    /// (immune to Scratch_Slendrina's built-in FBX offset and -47° Y rotation) and drives legs strictly straight ahead.
    /// </summary>
    public class GhostRunAnimator : MonoBehaviour
    {
        public enum RunStyle
        {
            HorrorSprint = 0,
            ChaseReach = 1
        }

        [Header("Playback")]
        [SerializeField] private bool animateInLateUpdate = true;
        [SerializeField] private bool isRunning = true;
        [SerializeField] private RunStyle runStyle = RunStyle.HorrorSprint;
        [SerializeField, Range(0.6f, 3.5f)] private float cyclesPerSecond = 1.35f;

        [Header("Torso & Bounce")]
        [SerializeField, Range(0f, 32f)] private float forwardLeanDegrees = 18f;
        [SerializeField, Range(0f, 0.10f)] private float verticalBounceRatio = 0.036f;
        [SerializeField, Range(0f, 0.08f)] private float crouchDropRatio = 0.035f;
        [SerializeField, Range(0f, 14f)] private float hipTwistDegrees = 7f;
        [SerializeField, Range(0f, 16f)] private float shoulderCounterTwist = 10f;

        [Header("Leg Stride (Straight Forward)")]
        [SerializeField, Range(0.25f, 0.85f)] private float strideLengthRatio = 0.54f;
        [SerializeField, Range(0.08f, 0.30f)] private float footLiftRatio = 0.17f;

        [Header("Arm Motion")]
        [SerializeField, Range(0.12f, 0.48f)] private float armSwingRatio = 0.26f;

        [Header("Horror Details")]
        [SerializeField, Range(0f, 1f)] private float headTwitchIntensity = 0.35f;
        [SerializeField, Range(0f, 35f)] private float jawOpenDegrees = 14f;
        [SerializeField, Range(0f, 1f)] private float hairBounceIntensity = 0.80f;

        private struct BoneRestPose
        {
            public Transform Bone;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
        }

        private Transform _bipRoot;
        private Transform _pelvis;
        private Transform _spine;
        private Transform _spine1;
        private Transform _spine2;
        private Transform _neck;
        private Transform _head;
        private Transform _jaw;

        private Transform _lClavicle, _lUpperArm, _lForearm, _lHand;
        private Transform _rClavicle, _rUpperArm, _rForearm, _rHand;
        private Transform _lThigh, _lCalf, _lFoot, _lToe;
        private Transform _rThigh, _rCalf, _rFoot, _rToe;

        private Transform _ponytail1, _ponytail11;
        private Transform _ponytail2, _ponytail21;
        private Transform _skirtFront, _skirtBack, _skirtLeft, _skirtRight;

        private readonly List<BoneRestPose> _restPoses = new List<BoneRestPose>(32);

        private bool _initialized;

        // Character frame in root-local space (auto-detected from rest bones so FBX offset/rotation never causes sideways motion)
        private Vector3 _charOriginLocal;
        private Vector3 _charRightLocal = Vector3.right;
        private Vector3 _charUpLocal = Vector3.up;
        private Vector3 _charForwardLocal = Vector3.forward;
        private Quaternion _charBasisRot = Quaternion.identity;

        // Measured rest anatomy in character-local meters
        private float _modelHeight = 1.65f;
        private float _restPelvisH = 0.90f;
        private float _restShoulderH = 1.35f;
        private float _restFootHalfWidth = 0.11f;
        private float _restShoulderHalfWidth = 0.20f;
        private float _restHipForwardOffset;

        private float _cyclePhase;
        private float _externalSpeedMultiplier = 1f;

        public float CyclesPerSecond => cyclesPerSecond;
        public bool IsRunning
        {
            get => isRunning;
            set => isRunning = value;
        }

        private void Awake()
        {
            InitializeRigIfNeeded();
        }

        private void LateUpdate()
        {
            if (!animateInLateUpdate) return;
            InitializeRigIfNeeded();
            if (!_initialized) return;

            if (isRunning)
            {
                _cyclePhase = Mathf.Repeat(_cyclePhase + Time.deltaTime * cyclesPerSecond * _externalSpeedMultiplier, 1f);
            }

            EvaluatePose(_cyclePhase);
        }

        /// <summary>
        /// Drives running animation speed from an AI or NavMeshAgent velocity.
        /// </summary>
        public void SetMoveSpeed(float speedMetersPerSecond, float referenceRunSpeed = 4.5f)
        {
            isRunning = speedMetersPerSecond > 0.1f;
            _externalSpeedMultiplier = referenceRunSpeed > 0.01f
                ? Mathf.Clamp(speedMetersPerSecond / referenceRunSpeed, 0.4f, 2.0f)
                : 1f;
        }

        public void ReinitializeRig()
        {
            _initialized = false;
            InitializeRigIfNeeded();
        }

        public bool InitializeRigIfNeeded()
        {
            if (_initialized && _bipRoot != null) return true;

            _restPoses.Clear();
            Dictionary<string, Transform> map = new Dictionary<string, Transform>(96);
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (!map.ContainsKey(all[i].name))
                {
                    map.Add(all[i].name, all[i]);
                }
            }

            _bipRoot = FindBone(map, "Bip01");
            _pelvis = FindBone(map, "Bip01 Pelvis");
            _spine = FindBone(map, "Bip01 Spine");
            _spine1 = FindBone(map, "Bip01 Spine1");
            _spine2 = FindBone(map, "Bip01 Spine2");
            _neck = FindBone(map, "Bip01 Neck");
            _head = FindBone(map, "Bip01 Head");
            _jaw = FindBone(map, "Bone_jaw");

            _lClavicle = FindBone(map, "Bip01 L Clavicle");
            _lUpperArm = FindBone(map, "Bip01 L UpperArm");
            _lForearm = FindBone(map, "Bip01 L Forearm");
            _lHand = FindBone(map, "Bip01 L Hand");

            _rClavicle = FindBone(map, "Bip01 R Clavicle");
            _rUpperArm = FindBone(map, "Bip01 R UpperArm");
            _rForearm = FindBone(map, "Bip01 R Forearm");
            _rHand = FindBone(map, "Bip01 R Hand");

            _lThigh = FindBone(map, "Bip01 L Thigh");
            _lCalf = FindBone(map, "Bip01 L Calf");
            _lFoot = FindBone(map, "Bip01 L Foot");
            _lToe = FindBone(map, "Bip01 L Toe0");

            _rThigh = FindBone(map, "Bip01 R Thigh");
            _rCalf = FindBone(map, "Bip01 R Calf");
            _rFoot = FindBone(map, "Bip01 R Foot");
            _rToe = FindBone(map, "Bip01 R Toe0");

            _ponytail1 = FindBone(map, "Bip01 Ponytail1");
            _ponytail11 = FindBone(map, "Bip01 Ponytail11");
            _ponytail2 = FindBone(map, "Bip01 Ponytail2");
            _ponytail21 = FindBone(map, "Bip01 Ponytail21");

            _skirtFront = FindBone(map, "Bone_sk_front");
            _skirtBack = FindBone(map, "Bone_sk_back");
            _skirtLeft = FindBone(map, "Bone_sk_left");
            _skirtRight = FindBone(map, "Bone_sk_right");

            if (_bipRoot == null || _lUpperArm == null || _rUpperArm == null || _lThigh == null || _rThigh == null || _lFoot == null || _rFoot == null)
            {
                return false;
            }

            RegisterRest(_bipRoot);
            RegisterRest(_pelvis);
            RegisterRest(_spine);
            RegisterRest(_spine1);
            RegisterRest(_spine2);
            RegisterRest(_neck);
            RegisterRest(_head);
            RegisterRest(_jaw);
            RegisterRest(_lClavicle);
            RegisterRest(_lUpperArm);
            RegisterRest(_lForearm);
            RegisterRest(_lHand);
            RegisterRest(_rClavicle);
            RegisterRest(_rUpperArm);
            RegisterRest(_rForearm);
            RegisterRest(_rHand);
            RegisterRest(_lThigh);
            RegisterRest(_lCalf);
            RegisterRest(_lFoot);
            RegisterRest(_lToe);
            RegisterRest(_rThigh);
            RegisterRest(_rCalf);
            RegisterRest(_rFoot);
            RegisterRest(_rToe);
            RegisterRest(_ponytail1);
            RegisterRest(_ponytail11);
            RegisterRest(_ponytail2);
            RegisterRest(_ponytail21);
            RegisterRest(_skirtFront);
            RegisterRest(_skirtBack);
            RegisterRest(_skirtLeft);
            RegisterRest(_skirtRight);

            // Compute exact character center & facing basis in root-local space
            Vector3 lThighL = transform.InverseTransformPoint(_lThigh.position);
            Vector3 rThighL = transform.InverseTransformPoint(_rThigh.position);
            Vector3 lFootL = transform.InverseTransformPoint(_lFoot.position);
            Vector3 rFootL = transform.InverseTransformPoint(_rFoot.position);
            Vector3 lShoulderL = transform.InverseTransformPoint(_lUpperArm.position);
            Vector3 rShoulderL = transform.InverseTransformPoint(_rUpperArm.position);
            Vector3 pelvisL = transform.InverseTransformPoint((_pelvis != null ? _pelvis : _bipRoot).position);
            Vector3 headL = _head != null ? transform.InverseTransformPoint(_head.position) : pelvisL + Vector3.up * 0.7f;

            _charUpLocal = Vector3.up;

            // Left-to-right axis from actual hips + shoulders (horizontal)
            Vector3 hipRight = rThighL - lThighL;
            hipRight.y = 0f;
            Vector3 shoulderRight = rShoulderL - lShoulderL;
            shoulderRight.y = 0f;
            Vector3 avgRight = (hipRight.normalized + shoulderRight.normalized);
            avgRight.y = 0f;
            _charRightLocal = avgRight.sqrMagnitude > 0.0001f ? avgRight.normalized : Vector3.right;

            // Forward axis: Unity left-handed Cross(Right, Up) == Forward
            _charForwardLocal = Vector3.Cross(_charRightLocal, _charUpLocal).normalized;

            // Sanity-check against toe direction (foot -> toe always points forward)
            if (_lToe != null)
            {
                Vector3 footToToe = transform.InverseTransformPoint(_lToe.position) - lFootL;
                footToToe.y = 0f;
                if (footToToe.sqrMagnitude > 0.0001f && Vector3.Dot(_charForwardLocal, footToToe) < 0f)
                {
                    _charForwardLocal = -_charForwardLocal;
                    _charRightLocal = -_charRightLocal;
                }
            }

            _charBasisRot = Quaternion.LookRotation(_charForwardLocal, _charUpLocal);

            // Character origin: midpoint between the two ankles on the floor directly beneath the hips
            float floorAnkleY = (lFootL.y + rFootL.y) * 0.5f;
            Vector3 hipMid = (lThighL + rThighL) * 0.5f;
            _charOriginLocal = new Vector3(hipMid.x, floorAnkleY, hipMid.z);

            _restPelvisH = Mathf.Max(0.005f, pelvisL.y - floorAnkleY);
            _restShoulderH = Mathf.Max(_restPelvisH + 0.005f, ((lShoulderL.y + rShoulderL.y) * 0.5f) - floorAnkleY);
            _modelHeight = Mathf.Max(0.01f, (headL.y - floorAnkleY) * 1.12f);

            // Exact lateral hip/foot spacing so legs run strictly straight in their natural lane
            float hipHalfW = Mathf.Abs(Vector3.Dot(rThighL - lThighL, _charRightLocal)) * 0.5f;
            _restFootHalfWidth = Mathf.Clamp(hipHalfW, _modelHeight * 0.055f, _modelHeight * 0.095f);

            float shHalfW = Mathf.Abs(Vector3.Dot(rShoulderL - lShoulderL, _charRightLocal)) * 0.5f;
            _restShoulderHalfWidth = Mathf.Clamp(shHalfW * 1.18f, _modelHeight * 0.12f, _modelHeight * 0.22f);

            Vector3 footMid = (lFootL + rFootL) * 0.5f;
            _restHipForwardOffset = Vector3.Dot(footMid - hipMid, _charForwardLocal);

            _initialized = true;
            return true;
        }

        public List<Transform> GetControlledBones()
        {
            InitializeRigIfNeeded();
            List<Transform> list = new List<Transform>(_restPoses.Count);
            for (int i = 0; i < _restPoses.Count; i++)
            {
                if (_restPoses[i].Bone != null) list.Add(_restPoses[i].Bone);
            }
            return list;
        }

        public void RestoreRestPose()
        {
            for (int i = 0; i < _restPoses.Count; i++)
            {
                BoneRestPose rp = _restPoses[i];
                if (rp.Bone == null) continue;
                rp.Bone.localPosition = rp.LocalPosition;
                rp.Bone.localRotation = rp.LocalRotation;
            }
        }

        /// <summary>
        /// Evaluates a straight-forward 2-legged horror run pose at normalized cycle phase [0..1).
        /// </summary>
        public void EvaluatePose(float phase01)
        {
            if (!_initialized) return;

            RestoreRestPose();

            float p = Mathf.Repeat(phase01, 1f);
            float twoPi = Mathf.PI * 2f;
            float angle = p * twoPi;
            float h = _modelHeight;
            bool isChaseReach = runStyle == RunStyle.ChaseReach;

            // 1. Root bounce along true character frame (strictly vertical + tiny forward surge, almost zero sideways drift)
            float bounceWave = -Mathf.Cos(angle * 2f);
            float rootYOffset = -h * crouchDropRatio + bounceWave * (h * verticalBounceRatio);
            float lateralShift = Mathf.Sin(angle) * (h * 0.008f);
            float forwardSurge = Mathf.Sin(angle * 2f) * (h * 0.012f);

            _bipRoot.position += CharVectorToWorld(lateralShift, rootYOffset, forwardSurge);

            // Pelvis upright with subtle running pitch & twist (Thighs are under Bip01 Spine)
            float hipYaw = Mathf.Sin(angle) * hipTwistDegrees;
            float hipRoll = Mathf.Cos(angle) * 2.5f;
            float pelvisPitch = forwardLeanDegrees * 0.22f + Mathf.Sin(angle * 2f) * 2.0f;

            ApplyCharSpaceRotation(_bipRoot,
                Quaternion.AngleAxis(pelvisPitch, Vector3.right) *
                Quaternion.AngleAxis(hipYaw, Vector3.up) *
                Quaternion.AngleAxis(hipRoll, Vector3.forward));

            // 2. Upper Spine forward lean & counter-twist (Spine1 & Spine2 are above Thighs)
            float upperLean = forwardLeanDegrees * (isChaseReach ? 0.95f : 0.78f);
            float counterYaw = -Mathf.Sin(angle) * (isChaseReach ? shoulderCounterTwist * 0.6f : shoulderCounterTwist);
            float upperRoll = -Mathf.Cos(angle) * 2.5f;

            ApplyCharSpaceRotation(_spine1,
                Quaternion.AngleAxis(upperLean * 0.50f, Vector3.right) *
                Quaternion.AngleAxis(counterYaw * 0.50f, Vector3.up) *
                Quaternion.AngleAxis(upperRoll * 0.5f, Vector3.forward));

            ApplyCharSpaceRotation(_spine2,
                Quaternion.AngleAxis(upperLean * 0.50f, Vector3.right) *
                Quaternion.AngleAxis(counterYaw * 0.50f, Vector3.up) *
                Quaternion.AngleAxis(upperRoll * 0.5f, Vector3.forward));

            // 3. Head gaze straight forward & eerie twitch (keep Bip01 Neck neutral because Clavicles are under Neck!)
            float headCounterPitch = -(pelvisPitch + upperLean) * 0.72f;
            float twitchRoll = (Mathf.Sin(angle * 2f + 0.5f) * 4.5f + Mathf.Sin(angle * 5f) * 2.2f) * headTwitchIntensity;
            float twitchYaw = (Mathf.Cos(angle + 0.3f) * 3.5f + Mathf.Sin(angle * 3f) * 1.8f) * headTwitchIntensity;

            ApplyCharSpaceRotation(_head,
                Quaternion.AngleAxis(headCounterPitch, Vector3.right) *
                Quaternion.AngleAxis(twitchYaw, Vector3.up) *
                Quaternion.AngleAxis(twitchRoll, Vector3.forward));

            if (_jaw != null && jawOpenDegrees > 0.1f)
            {
                float jawPulse = jawOpenDegrees * (0.75f + 0.25f * Mathf.Sin(angle * 2f));
                ApplyCharSpaceRotation(_jaw, Quaternion.AngleAxis(jawPulse, Vector3.right));
            }

            // 4. Ponytails trailing behind with running bounce
            if (hairBounceIntensity > 0.01f)
            {
                float hairLift = (-16f + Mathf.Sin(angle * 2f - 0.8f) * 13f) * hairBounceIntensity;
                float hairSway = Mathf.Cos(angle - 0.6f) * 12f * hairBounceIntensity;
                ApplyCharSpaceRotation(_ponytail1,
                    Quaternion.AngleAxis(hairLift, Vector3.right) *
                    Quaternion.AngleAxis(hairSway, Vector3.up));
                ApplyCharSpaceRotation(_ponytail11,
                    Quaternion.AngleAxis(hairLift * 0.65f, Vector3.right));
                ApplyCharSpaceRotation(_ponytail2,
                    Quaternion.AngleAxis(hairLift, Vector3.right) *
                    Quaternion.AngleAxis(-hairSway, Vector3.up));
                ApplyCharSpaceRotation(_ponytail21,
                    Quaternion.AngleAxis(hairLift * 0.65f, Vector3.right));
            }

            // 5. Legs: 2-Bone Analytical IK strictly along straight forward/back lanes!
            float strideLen = h * strideLengthRatio;
            float footLift = h * footLiftRatio;
            float footX = _restFootHalfWidth;

            Vector3 lFootChar = EvaluateRunFootTarget(p, -footX, strideLen, footLift, out float lFootPitch);
            Vector3 rFootChar = EvaluateRunFootTarget(Mathf.Repeat(p + 0.5f, 1f), footX, strideLen, footLift, out float rFootPitch);

            // Knees point strictly straight ahead in each leg's own lane (zero outward bowing!)
            Vector3 lKneePole = CharPointToWorld(-footX, _restPelvisH * 0.58f, h * 0.65f);
            Vector3 rKneePole = CharPointToWorld(footX, _restPelvisH * 0.58f, h * 0.65f);

            SolveTwoBoneIK(_lThigh, _lCalf, _lFoot, CharPointToWorld(lFootChar.x, lFootChar.y, lFootChar.z), lKneePole);
            SolveTwoBoneIK(_rThigh, _rCalf, _rFoot, CharPointToWorld(rFootChar.x, rFootChar.y, rFootChar.z), rKneePole);

            ApplyCharSpaceRotation(_lFoot, Quaternion.AngleAxis(lFootPitch, Vector3.right));
            ApplyCharSpaceRotation(_rFoot, Quaternion.AngleAxis(rFootPitch, Vector3.right));

            // 6. Arms: 2-Bone Analytical IK aligned in true character space
            float armX = _restShoulderHalfWidth;
            float armSwing = h * armSwingRatio;
            float handBaseY = _restPelvisH + h * 0.05f;

            Vector3 lHandChar;
            Vector3 rHandChar;
            Vector3 lElbowPole;
            Vector3 rElbowPole;

            if (isChaseReach)
            {
                float lReachZ = h * 0.42f + Mathf.Sin(angle) * h * 0.055f;
                float rReachZ = h * 0.42f - Mathf.Sin(angle) * h * 0.055f;
                float lReachY = _restShoulderH - h * 0.06f + Mathf.Cos(angle) * h * 0.04f;
                float rReachY = _restShoulderH - h * 0.06f - Mathf.Cos(angle) * h * 0.04f;

                lHandChar = new Vector3(-armX * 1.0f, lReachY, lReachZ);
                rHandChar = new Vector3(armX * 1.0f, rReachY, rReachZ);

                lElbowPole = CharPointToWorld(-armX * 1.45f, _restShoulderH - h * 0.28f, -h * 0.20f);
                rElbowPole = CharPointToWorld(armX * 1.45f, _restShoulderH - h * 0.28f, -h * 0.20f);
            }
            else
            {
                // Natural opposite arm swing (Left Arm forward when Right Leg forward)
                float lSwing = -Mathf.Cos(angle);
                float rSwing = Mathf.Cos(angle);

                float lHandZ = h * 0.06f + lSwing * armSwing;
                float rHandZ = h * 0.06f + rSwing * armSwing;
                float lHandY = handBaseY + Mathf.Max(0f, lSwing) * (h * 0.11f) + Mathf.Abs(lSwing) * (h * 0.025f);
                float rHandY = handBaseY + Mathf.Max(0f, rSwing) * (h * 0.11f) + Mathf.Abs(rSwing) * (h * 0.025f);

                lHandChar = new Vector3(-armX, lHandY, lHandZ);
                rHandChar = new Vector3(armX, rHandY, rHandZ);

                lElbowPole = CharPointToWorld(-armX * 1.35f, handBaseY - h * 0.10f, -h * 0.50f);
                rElbowPole = CharPointToWorld(armX * 1.35f, handBaseY - h * 0.10f, -h * 0.50f);
            }

            SolveTwoBoneIK(_lUpperArm, _lForearm, _lHand, CharPointToWorld(lHandChar.x, lHandChar.y, lHandChar.z), lElbowPole);
            SolveTwoBoneIK(_rUpperArm, _rForearm, _rHand, CharPointToWorld(rHandChar.x, rHandChar.y, rHandChar.z), rElbowPole);

            // 7. Skirt motion following leg stride
            float legDrive = Mathf.Cos(angle);
            ApplyCharSpaceRotation(_skirtFront, Quaternion.AngleAxis(-12f - Mathf.Abs(legDrive) * 14f, Vector3.right));
            ApplyCharSpaceRotation(_skirtBack, Quaternion.AngleAxis(18f + Mathf.Abs(legDrive) * 12f, Vector3.right));
            ApplyCharSpaceRotation(_skirtLeft, Quaternion.AngleAxis(-6f - legDrive * 5f, Vector3.forward));
            ApplyCharSpaceRotation(_skirtRight, Quaternion.AngleAxis(6f - legDrive * 5f, Vector3.forward));
        }

        private Vector3 EvaluateRunFootTarget(
            float limbPhase,
            float lateralX,
            float strideLen,
            float footLift,
            out float anklePitchDeg)
        {
            const float stanceRatio = 0.44f;
            float zOffset;
            float yOffset;

            if (limbPhase < stanceRatio)
            {
                // Stance: planted cleanly on floor (y = 0 in char frame) pushing straight back
                float t = limbPhase / stanceRatio;
                zOffset = _restHipForwardOffset + Mathf.Lerp(0.46f, -0.54f, t) * strideLen;
                yOffset = 0f;
                anklePitchDeg = Mathf.Lerp(-10f, 20f, t);
            }
            else
            {
                // Swing: heel lifts up & knee drives straight forward to next strike
                float t = (limbPhase - stanceRatio) / (1f - stanceRatio);
                float smoothT = t * t * (3f - 2f * t);
                zOffset = _restHipForwardOffset + Mathf.Lerp(-0.54f, 0.46f, smoothT) * strideLen;
                float liftCurve = Mathf.Sin(Mathf.Pow(t, 0.85f) * Mathf.PI);
                yOffset = liftCurve * footLift;
                anklePitchDeg = Mathf.Lerp(22f, -12f, smoothT);
            }

            return new Vector3(lateralX, yOffset, zOffset);
        }

        private Vector3 CharPointToWorld(float right, float up, float forward)
        {
            Vector3 localPos = _charOriginLocal
                + _charRightLocal * right
                + _charUpLocal * up
                + _charForwardLocal * forward;
            return transform.TransformPoint(localPos);
        }

        private Vector3 CharVectorToWorld(float right, float up, float forward)
        {
            Vector3 localVec = _charRightLocal * right
                + _charUpLocal * up
                + _charForwardLocal * forward;
            return transform.TransformVector(localVec);
        }

        private void ApplyCharSpaceRotation(Transform bone, Quaternion charSpaceDelta)
        {
            if (bone == null) return;
            Quaternion worldCharRot = transform.rotation * _charBasisRot;
            Quaternion worldDelta = worldCharRot * charSpaceDelta * Quaternion.Inverse(worldCharRot);
            bone.rotation = worldDelta * bone.rotation;
        }

        private static void SolveTwoBoneIK(
            Transform rootBone,
            Transform midBone,
            Transform endBone,
            Vector3 targetWorldPos,
            Vector3 poleWorldPos)
        {
            if (rootBone == null || midBone == null || endBone == null) return;

            Vector3 a = rootBone.position;
            Vector3 b = midBone.position;
            Vector3 c = endBone.position;

            float lenAB = Vector3.Distance(a, b);
            float lenBC = Vector3.Distance(b, c);
            if (lenAB < 0.0001f || lenBC < 0.0001f) return;

            Vector3 toTarget = targetWorldPos - a;
            float dist = toTarget.magnitude;
            if (dist < 0.0001f) return;

            float minDist = Mathf.Abs(lenAB - lenBC) + 0.005f;
            float maxDist = (lenAB + lenBC) * 0.995f;
            float clampedDist = Mathf.Clamp(dist, minDist, maxDist);

            Vector3 dirAT = toTarget / dist;

            Vector3 poleVec = poleWorldPos - a;
            Vector3 polePerp = poleVec - Vector3.Dot(poleVec, dirAT) * dirAT;
            if (polePerp.sqrMagnitude < 0.00001f)
            {
                polePerp = Vector3.Cross(dirAT, Vector3.up);
                if (polePerp.sqrMagnitude < 0.00001f) polePerp = Vector3.Cross(dirAT, Vector3.right);
            }
            polePerp.Normalize();

            float cosAngleA = Mathf.Clamp(
                (lenAB * lenAB + clampedDist * clampedDist - lenBC * lenBC) / (2f * lenAB * clampedDist),
                -1f, 1f);
            float sinAngleA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngleA * cosAngleA));

            Vector3 desiredMidPos = a + (dirAT * cosAngleA + polePerp * sinAngleA) * lenAB;

            Vector3 curUpperDir = (midBone.position - rootBone.position).normalized;
            Vector3 desUpperDir = (desiredMidPos - rootBone.position).normalized;
            if (curUpperDir.sqrMagnitude > 0.0001f && desUpperDir.sqrMagnitude > 0.0001f)
            {
                rootBone.rotation = Quaternion.FromToRotation(curUpperDir, desUpperDir) * rootBone.rotation;
            }

            Vector3 curLowerDir = (endBone.position - midBone.position).normalized;
            Vector3 desLowerDir = (targetWorldPos - midBone.position).normalized;
            if (curLowerDir.sqrMagnitude > 0.0001f && desLowerDir.sqrMagnitude > 0.0001f)
            {
                midBone.rotation = Quaternion.FromToRotation(curLowerDir, desLowerDir) * midBone.rotation;
            }
        }

        private static Transform FindBone(Dictionary<string, Transform> map, string name)
        {
            return map.TryGetValue(name, out Transform t) ? t : null;
        }

        private void RegisterRest(Transform bone)
        {
            if (bone == null) return;
            _restPoses.Add(new BoneRestPose
            {
                Bone = bone,
                LocalPosition = bone.localPosition,
                LocalRotation = bone.localRotation
            });
        }
    }
}
