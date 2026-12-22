using System.Collections.Generic;
using UnityEngine;

namespace Until5AM.Enemy
{
    /// <summary>
    /// Procedural 4-legged (quadruped) running animator tailored for the Ghost (Scratch_Slendrina) Bip01 rig.
    /// Uses root-space rotations + 2-bone analytical IK so it works cleanly regardless of 3ds Max Bip01 local bone axes.
    /// Can run directly at runtime in LateUpdate() or be sampled by GhostQuadrupedSetupEditor to bake a .anim AnimationClip.
    /// </summary>
    public class GhostQuadrupedAnimator : MonoBehaviour
    {
        public enum GaitStyle
        {
            Gallop = 0,
            SpiderCrawl = 1
        }

        [Header("Playback")]
        [SerializeField] private bool animateInLateUpdate = true;
        [SerializeField] private bool isRunning = true;
        [SerializeField] private GaitStyle gaitStyle = GaitStyle.Gallop;
        [SerializeField, Range(0.5f, 5.0f)] private float cyclesPerSecond = 2.35f;

        [Header("Posture (Relative to Model Height)")]
        [SerializeField, Range(0.20f, 0.55f)] private float pelvisHeightRatio = 0.34f;
        [SerializeField, Range(60f, 95f)] private float torsoForwardPitch = 82f;
        [SerializeField, Range(0.02f, 0.16f)] private float verticalBobRatio = 0.075f;
        [SerializeField, Range(0f, 25f)] private float spineFlexAmplitude = 15f;
        [SerializeField, Range(0f, 20f)] private float hipSwayAmplitude = 9f;

        [Header("Limb Stride")]
        [SerializeField, Range(0.20f, 0.85f)] private float strideLengthRatio = 0.48f;
        [SerializeField, Range(0.06f, 0.35f)] private float stepHeightRatio = 0.15f;
        [SerializeField, Range(0.10f, 0.40f)] private float handWidthRatio = 0.19f;
        [SerializeField, Range(0.10f, 0.40f)] private float footWidthRatio = 0.21f;
        [SerializeField, Range(0.20f, 0.70f)] private float handForwardOffsetRatio = 0.42f;
        [SerializeField, Range(0.05f, 0.55f)] private float footBackOffsetRatio = 0.28f;
        [SerializeField, Range(0.0f, 0.08f)] private float groundClearance = 0.03f;

        [Header("Horror Details")]
        [SerializeField, Range(0f, 1f)] private float headTwitchIntensity = 0.55f;
        [SerializeField, Range(0f, 35f)] private float jawOpenDegrees = 16f;
        [SerializeField, Range(0f, 1f)] private float hairBounceIntensity = 0.85f;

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
        private float _modelHeight = 1.65f;
        private float _restPelvisY = 0.90f;
        private float _forwardSign = 1f;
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
        /// Allows an AI/NavMeshAgent controller to drive animation speed smoothly.
        /// Pass 0 to pause in crouched-ready stance, or movement speed in m/s to scale stride cadence.
        /// </summary>
        public void SetMoveSpeed(float speedMetersPerSecond, float referenceRunSpeed = 5.5f)
        {
            isRunning = speedMetersPerSecond > 0.1f;
            _externalSpeedMultiplier = referenceRunSpeed > 0.01f
                ? Mathf.Clamp(speedMetersPerSecond / referenceRunSpeed, 0.35f, 2.2f)
                : 1f;
        }

        /// <summary>
        /// Binds Bip01 bones and caches their exact rest pose. Safe to call in Edit Mode for baking .anim clips.
        /// </summary>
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

            if (_bipRoot == null || _lUpperArm == null || _rUpperArm == null || _lThigh == null || _rThigh == null)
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

            // Measure actual model scale in root space
            Vector3 pelvisLocal = transform.InverseTransformPoint((_pelvis != null ? _pelvis : _bipRoot).position);
            Vector3 headLocal = _head != null ? transform.InverseTransformPoint(_head.position) : pelvisLocal + Vector3.up * 0.7f;
            Vector3 footLocal = _lFoot != null ? transform.InverseTransformPoint(_lFoot.position) : Vector3.zero;

            _restPelvisY = Mathf.Max(0.15f, pelvisLocal.y - footLocal.y);
            _modelHeight = Mathf.Max(0.4f, (headLocal.y - footLocal.y) * 1.12f);

            // Detect whether the FBX faces +Z or -Z by checking foot->toe direction in root space
            _forwardSign = 1f;
            if (_lFoot != null && _lToe != null)
            {
                Vector3 footToToe = transform.InverseTransformPoint(_lToe.position) - transform.InverseTransformPoint(_lFoot.position);
                if (footToToe.z < -0.01f)
                {
                    _forwardSign = -1f;
                }
            }

            _initialized = true;
            return true;
        }

        /// <summary>
        /// Returns all bones driven by this procedural animator (used by the Editor .anim baker).
        /// </summary>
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

        /// <summary>
        /// Restores every controlled bone back to its imported rest pose.
        /// </summary>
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
        /// Evaluates the 4-legged running pose at normalized cycle phase [0..1).
        /// </summary>
        public void EvaluatePose(float phase01)
        {
            if (!_initialized) return;

            RestoreRestPose();

            float p = Mathf.Repeat(phase01, 1f);
            float twoPi = Mathf.PI * 2f;
            float angle = p * twoPi;

            bool isSpider = gaitStyle == GaitStyle.SpiderCrawl;

            // Phase offsets for the 4 limbs
            float phaseLH = isSpider ? 0.00f : 0.00f;
            float phaseRH = isSpider ? 0.50f : 0.14f;
            float phaseRF = isSpider ? 0.06f : 0.52f;
            float phaseLF = isSpider ? 0.56f : 0.66f;

            float h = _modelHeight;
            float stanceRatio = isSpider ? 0.52f : 0.44f;

            // 1. Pelvis / Root height, forward pitch onto all fours, bounding bob & sway
            float basePelvisY = h * (isSpider ? pelvisHeightRatio * 0.86f : pelvisHeightRatio);
            float bobWave = isSpider
                ? Mathf.Sin(angle * 2f) * 0.5f
                : Mathf.Sin(angle - 0.55f);
            float pelvisYOffset = (basePelvisY - _restPelvisY) + bobWave * (h * verticalBobRatio);
            float forwardSurge = isSpider
                ? Mathf.Cos(angle * 2f) * (h * 0.025f)
                : Mathf.Cos(angle - 0.35f) * (h * 0.055f);
            float lateralSway = Mathf.Sin(angle) * (h * (isSpider ? 0.045f : 0.022f));

            Vector3 rootOffsetLocal = new Vector3(lateralSway, pelvisYOffset, forwardSurge * _forwardSign);
            _bipRoot.position += transform.TransformVector(rootOffsetLocal);

            float pitchRock = isSpider
                ? Mathf.Sin(angle * 2f) * 4.5f
                : Mathf.Sin(angle + 0.5f) * 11.5f;
            float yawSway = Mathf.Sin(angle) * (isSpider ? hipSwayAmplitude * 1.4f : hipSwayAmplitude * 0.7f);
            float rollSway = Mathf.Cos(angle) * (isSpider ? 8f : 4.5f);

            ApplyRootSpaceRotation(_bipRoot,
                Quaternion.AngleAxis((torsoForwardPitch + pitchRock) * _forwardSign, Vector3.right) *
                Quaternion.AngleAxis(yawSway, Vector3.up) *
                Quaternion.AngleAxis(rollSway, Vector3.forward));

            // 2. Spine arch / extension (gallop compression vs lunge) & creepy slither
            float spineFlex = isSpider
                ? Mathf.Sin(angle * 2f) * (spineFlexAmplitude * 0.45f)
                : -Mathf.Sin(angle + 0.25f) * spineFlexAmplitude;
            float spineYaw = -Mathf.Sin(angle) * (isSpider ? 14f : 5.5f);

            ApplyRootSpaceRotation(_spine,
                Quaternion.AngleAxis((spineFlex * 0.45f - 6f) * _forwardSign, Vector3.right) *
                Quaternion.AngleAxis(spineYaw * 0.45f, Vector3.up));
            ApplyRootSpaceRotation(_spine1,
                Quaternion.AngleAxis((spineFlex * 0.35f - 5f) * _forwardSign, Vector3.right) *
                Quaternion.AngleAxis(spineYaw * 0.35f, Vector3.up));
            ApplyRootSpaceRotation(_spine2,
                Quaternion.AngleAxis((spineFlex * 0.25f - 6f) * _forwardSign, Vector3.right) *
                Quaternion.AngleAxis(spineYaw * 0.25f, Vector3.up));

            // 3. Neck & Head: counter-pitch UP so the ghost glares straight ahead at the player + horror twitch
            float headCounterPitch = -(torsoForwardPitch * 0.78f + pitchRock * 0.5f);
            float twitchRoll = (Mathf.Sin(angle * 3f) * 7f + Mathf.Sin(angle * 7f + 1.1f) * 4.5f) * headTwitchIntensity;
            float twitchYaw = (Mathf.Cos(angle * 2f + 0.4f) * 6f + Mathf.Sin(angle * 5f) * 3.5f) * headTwitchIntensity;

            ApplyRootSpaceRotation(_neck,
                Quaternion.AngleAxis((headCounterPitch * 0.45f) * _forwardSign, Vector3.right) *
                Quaternion.AngleAxis(twitchYaw * 0.4f, Vector3.up));
            ApplyRootSpaceRotation(_head,
                Quaternion.AngleAxis((headCounterPitch * 0.55f) * _forwardSign, Vector3.right) *
                Quaternion.AngleAxis(twitchYaw * 0.6f, Vector3.up) *
                Quaternion.AngleAxis(twitchRoll, Vector3.forward));

            // Jaw slightly agape with breathing pulse
            if (_jaw != null && jawOpenDegrees > 0.1f)
            {
                float jawAngle = jawOpenDegrees * (0.75f + 0.25f * Mathf.Sin(angle));
                ApplyRootSpaceRotation(_jaw, Quaternion.AngleAxis(jawAngle * _forwardSign, Vector3.right));
            }

            // 4. Ponytails trailing behind with bouncy wave
            if (hairBounceIntensity > 0.01f)
            {
                float hairPitch = (-22f + Mathf.Sin(angle - 1.0f) * 16f) * hairBounceIntensity;
                float hairSway = Mathf.Cos(angle - 0.8f) * 14f * hairBounceIntensity;
                ApplyRootSpaceRotation(_ponytail1,
                    Quaternion.AngleAxis(hairPitch * _forwardSign, Vector3.right) *
                    Quaternion.AngleAxis(hairSway, Vector3.up));
                ApplyRootSpaceRotation(_ponytail11,
                    Quaternion.AngleAxis((hairPitch * 0.6f) * _forwardSign, Vector3.right));
                ApplyRootSpaceRotation(_ponytail2,
                    Quaternion.AngleAxis(hairPitch * _forwardSign, Vector3.right) *
                    Quaternion.AngleAxis(-hairSway, Vector3.up));
                ApplyRootSpaceRotation(_ponytail21,
                    Quaternion.AngleAxis((hairPitch * 0.6f) * _forwardSign, Vector3.right));
            }

            // 5. Subtle Clavicle reach forward with arm stride
            float lArmReach = Mathf.Cos((p + phaseLH) * twoPi) * 10f;
            float rArmReach = Mathf.Cos((p + phaseRH) * twoPi) * 10f;
            ApplyRootSpaceRotation(_lClavicle, Quaternion.AngleAxis(lArmReach, Vector3.up));
            ApplyRootSpaceRotation(_rClavicle, Quaternion.AngleAxis(-rArmReach, Vector3.up));

            // 6. Compute 4 limb floor targets in character-root space & solve 2-Bone IK
            float strideLen = h * strideLengthRatio;
            float stepH = h * stepHeightRatio;
            float handX = h * (isSpider ? handWidthRatio * 1.45f : handWidthRatio);
            float footX = h * (isSpider ? footWidthRatio * 1.40f : footWidthRatio);
            float handBaseZ = h * handForwardOffsetRatio * _forwardSign;
            float footBaseZ = -h * footBackOffsetRatio * _forwardSign;

            Vector3 lHandTarget = EvaluateLimbTarget(Mathf.Repeat(p + phaseLH, 1f), stanceRatio, -handX, handBaseZ, strideLen, stepH, groundClearance);
            Vector3 rHandTarget = EvaluateLimbTarget(Mathf.Repeat(p + phaseRH, 1f), stanceRatio, handX, handBaseZ, strideLen, stepH, groundClearance);
            Vector3 lFootTarget = EvaluateLimbTarget(Mathf.Repeat(p + phaseLF, 1f), stanceRatio, -footX, footBaseZ, strideLen, stepH * 0.95f, groundClearance);
            Vector3 rFootTarget = EvaluateLimbTarget(Mathf.Repeat(p + phaseRF, 1f), stanceRatio, footX, footBaseZ, strideLen, stepH * 0.95f, groundClearance);

            // Pole vectors (elbows bend backward & slightly outward; knees bend forward & slightly outward)
            float elbowOut = isSpider ? 0.55f : 0.28f;
            float kneeOut = isSpider ? 0.55f : 0.25f;

            Vector3 lElbowPole = transform.TransformPoint(new Vector3(-handX - h * elbowOut, basePelvisY + h * 0.25f, (handBaseZ - h * 0.45f * _forwardSign)));
            Vector3 rElbowPole = transform.TransformPoint(new Vector3(handX + h * elbowOut, basePelvisY + h * 0.25f, (handBaseZ - h * 0.45f * _forwardSign)));
            Vector3 lKneePole = transform.TransformPoint(new Vector3(-footX - h * kneeOut, basePelvisY + h * 0.25f, (footBaseZ + h * 0.50f * _forwardSign)));
            Vector3 rKneePole = transform.TransformPoint(new Vector3(footX + h * kneeOut, basePelvisY + h * 0.25f, (footBaseZ + h * 0.50f * _forwardSign)));

            SolveTwoBoneIK(_lUpperArm, _lForearm, _lHand, transform.TransformPoint(lHandTarget), lElbowPole);
            SolveTwoBoneIK(_rUpperArm, _rForearm, _rHand, transform.TransformPoint(rHandTarget), rElbowPole);
            SolveTwoBoneIK(_lThigh, _lCalf, _lFoot, transform.TransformPoint(lFootTarget), lKneePole);
            SolveTwoBoneIK(_rThigh, _rCalf, _rFoot, transform.TransformPoint(rFootTarget), rKneePole);

            // 7. Keep skirt flowing back cleanly out of the legs
            ApplyRootSpaceRotation(_skirtBack, Quaternion.AngleAxis((-18f + Mathf.Sin(angle) * 6f) * _forwardSign, Vector3.right));
            ApplyRootSpaceRotation(_skirtFront, Quaternion.AngleAxis((-14f) * _forwardSign, Vector3.right));
            ApplyRootSpaceRotation(_skirtLeft, Quaternion.AngleAxis(-12f, Vector3.forward));
            ApplyRootSpaceRotation(_skirtRight, Quaternion.AngleAxis(12f, Vector3.forward));
        }

        private Vector3 EvaluateLimbTarget(
            float limbPhase,
            float stanceRatio,
            float lateralX,
            float baseZ,
            float strideLen,
            float stepHeight,
            float floorY)
        {
            float zOffset;
            float yOffset;

            if (limbPhase < stanceRatio)
            {
                // Stance: planted on floor sweeping from front (+0.5) to back (-0.5)
                float t = limbPhase / Mathf.Max(0.01f, stanceRatio);
                zOffset = Mathf.Lerp(0.5f, -0.5f, t) * strideLen * _forwardSign;
                yOffset = floorY;
            }
            else
            {
                // Swing: snappy arc forward from back (-0.5) to front (+0.5)
                float t = (limbPhase - stanceRatio) / Mathf.Max(0.01f, 1f - stanceRatio);
                float smoothT = t * t * (3f - 2f * t);
                zOffset = Mathf.Lerp(-0.5f, 0.5f, smoothT) * strideLen * _forwardSign;
                yOffset = floorY + Mathf.Sin(t * Mathf.PI) * stepHeight;
            }

            return new Vector3(lateralX, yOffset, baseZ + zOffset);
        }

        private void ApplyRootSpaceRotation(Transform bone, Quaternion rootSpaceDelta)
        {
            if (bone == null) return;
            Quaternion rootRot = transform.rotation;
            Quaternion worldDelta = rootRot * rootSpaceDelta * Quaternion.Inverse(rootRot);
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

            // Pole direction perpendicular to root->target
            Vector3 poleVec = poleWorldPos - a;
            Vector3 polePerp = poleVec - Vector3.Dot(poleVec, dirAT) * dirAT;
            if (polePerp.sqrMagnitude < 0.00001f)
            {
                polePerp = Vector3.Cross(dirAT, Vector3.up);
                if (polePerp.sqrMagnitude < 0.00001f) polePerp = Vector3.Cross(dirAT, Vector3.right);
            }
            polePerp.Normalize();

            // Law of cosines for angle at root joint
            float cosAngleA = Mathf.Clamp(
                (lenAB * lenAB + clampedDist * clampedDist - lenBC * lenBC) / (2f * lenAB * clampedDist),
                -1f, 1f);
            float sinAngleA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngleA * cosAngleA));

            Vector3 desiredMidPos = a + (dirAT * cosAngleA + polePerp * sinAngleA) * lenAB;

            // Rotate root bone to align current upper-limb vector with desiredMidPos
            Vector3 curUpperDir = (midBone.position - rootBone.position).normalized;
            Vector3 desUpperDir = (desiredMidPos - rootBone.position).normalized;
            if (curUpperDir.sqrMagnitude > 0.0001f && desUpperDir.sqrMagnitude > 0.0001f)
            {
                rootBone.rotation = Quaternion.FromToRotation(curUpperDir, desUpperDir) * rootBone.rotation;
            }

            // Rotate mid bone to align current lower-limb vector with targetWorldPos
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
