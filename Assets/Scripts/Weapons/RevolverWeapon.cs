using System.Collections;
using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Top-break 6-shot Revolver extending GunWeapon.
    /// - Fires real 3D BulletProjectiles cloned from the model's `projectile` mesh that ricochet on impact.
    /// - Animates hammer, trigger, and 60-degree cylinder rotation per shot.
    /// - Performs an authentic shell-by-shell reload: unlatches `release`, breaks open `front`,
    ///   pushes `unloader` to physically eject spent `bullet` casings onto the ground, inserts live
    ///   `bullet` + `projectile` rounds one at a time (interruptible by firing), then snaps shut.
    /// </summary>
    public class RevolverWeapon : GunWeapon
    {
        private enum ChamberState
        {
            Empty,
            Spent,
            Loaded
        }

        [Header("Revolver Parts (Auto-wired from revolver.fbx)")]
        [SerializeField] private Transform frontHinge = null;
        [SerializeField] private Transform chamberTransform = null;
        [SerializeField] private Transform hammerTransform = null;
        [SerializeField] private Transform triggerTransform = null;
        [SerializeField] private Transform releaseTransform = null;
        [SerializeField] private Transform unloaderTransform = null;
        [SerializeField] private RevolverFpsArmsAnimator fpsArmsAnimator = null;
        [SerializeField] private GameObject[] chamberBullets = new GameObject[6];
        [SerializeField] private GameObject[] chamberProjectiles = new GameObject[6];

        [Header("Projectile & Ejected Casing Settings")]
        [SerializeField] private float projectileSpeed = 95f;
        [SerializeField] private float projectileGravity = 4.5f;
        [SerializeField] private float projectileVisualScale = 1.35f;
        [SerializeField] private float casingEjectSpeed = 2.4f;
        [SerializeField] private float casingLifetime = 7f;

        [Header("Revolver Reload Timing")]
        [SerializeField] private float breakOpenAngle = 55f;
        [SerializeField] private float openDuration = 0.40f;
        [SerializeField] private float ejectDuration = 0.42f;
        [SerializeField] private float shellInsertDuration = 0.50f;
        [SerializeField] private float closeDuration = 0.38f;

        [Header("Revolver Custom Reload Audio (Procedural Fallback If Null)")]
        [Tooltip("Sound played repeatedly each time a single bullet is inserted into the cylinder.")]
        [SerializeField] private AudioClip shellInsertClip = null;
        [SerializeField] [Range(0f, 1.5f)] private float shellInsertVolume = 0.90f;
        [SerializeField] private float shellInsertPitchMin = 0.94f;
        [SerializeField] private float shellInsertPitchMax = 1.06f;
        [Tooltip("Optional sound when unlatching & breaking the cylinder open (uses Reload Clip if null).")]
        [SerializeField] private AudioClip cylinderOpenClip = null;
        [Tooltip("Optional sound when snapping the barrel/cylinder shut (silent if null).")]
        [SerializeField] private AudioClip cylinderCloseClip = null;
        [Tooltip("Optional sound when ejecting spent casings.")]
        [SerializeField] private AudioClip casingDropClip = null;

        private readonly ChamberState[] _chambers = new ChamberState[6];
        private int _activeChamberIndex;

        // Rest transforms captured in Awake
        private Quaternion _frontRestRot;
        private Quaternion _chamberRestRot;
        private Quaternion _hammerRestRot;
        private Quaternion _triggerRestRot;
        private Quaternion _releaseRestRot;
        private Vector3 _unloaderRestPos;

        // Cached meshes/materials from model's own bullet & projectile
        private Mesh _bulletMesh;
        private Material _bulletMaterial;
        private Mesh _projectileMesh;
        private Material _projectileMaterial;
        private Vector3 _projectileLocalOffsetInBullet;
        private Vector3 _bulletLocalScale = Vector3.one;
        private Vector3 _projectileLocalScale = Vector3.one;

        // Procedural animation targets
        private float _currentBreakAngle;
        private float _targetBreakAngle;
        private float _currentReleaseAngle;
        private float _targetReleaseAngle;
        private float _currentUnloaderOffset;
        private float _targetUnloaderOffset;
        private float _currentCylinderAngle;
        private float _targetCylinderAngle;
        private float _hammerStrikeTimer;
        private float _triggerPullTimer;
        private float _reloadPoseWeight;
        private float _targetReloadPoseWeight;
        private Vector3 _reloadMicroPos;
        private Vector3 _reloadMicroEuler;
        private bool _cancelReloadRequested;

        private GameObject _activeReloadBulletVisual;

        private static readonly string[] BulletNodeNames = { "bullet", "bullet2", "bullet3", "bullet4", "bullet5", "bullet6" };
        private static readonly string[] ProjectileNodeNames = { "projectile", "projectile_2", "projectile_3", "projectile_4", "projectile_5", "projectile_6" };

        protected override void Awake()
        {
            base.Awake();

            if (frontHinge != null) _frontRestRot = frontHinge.localRotation;
            if (chamberTransform != null) _chamberRestRot = chamberTransform.localRotation;
            if (hammerTransform != null) _hammerRestRot = hammerTransform.localRotation;
            if (triggerTransform != null) _triggerRestRot = triggerTransform.localRotation;
            if (releaseTransform != null) _releaseRestRot = releaseTransform.localRotation;
            if (unloaderTransform != null) _unloaderRestPos = unloaderTransform.localPosition;

            CacheBulletAndProjectileTemplates();

            int loaded = Mathf.Clamp(_currentAmmo, 0, _chambers.Length);
            for (int i = 0; i < _chambers.Length; i++)
            {
                _chambers[i] = i < loaded ? ChamberState.Loaded : ChamberState.Empty;
            }
            _activeChamberIndex = 0;
            SyncAllChamberVisuals();
        }

        protected override void AutoWireChildReferences()
        {
            base.AutoWireChildReferences();

            if (frontHinge == null) frontHinge = FindDeepChild(transform, "front");
            if (chamberTransform == null) chamberTransform = FindDeepChild(transform, "chamber");
            if (hammerTransform == null) hammerTransform = FindDeepChild(transform, "hammer");
            if (triggerTransform == null) triggerTransform = FindDeepChild(transform, "trigger");
            if (releaseTransform == null) releaseTransform = FindDeepChild(transform, "release");
            if (unloaderTransform == null) unloaderTransform = FindDeepChild(transform, "unloader");
            if (fpsArmsAnimator == null) fpsArmsAnimator = GetComponentInChildren<RevolverFpsArmsAnimator>(true);
            if (fpsArmsAnimator != null)
            {
                Transform modelRoot = FindDeepChild(transform, "ModelRoot") ?? transform;
                fpsArmsAnimator.SetWeaponReferences(modelRoot, frontHinge, chamberTransform, releaseTransform, unloaderTransform, triggerTransform);
            }

            if (chamberBullets == null || chamberBullets.Length != 6)
                chamberBullets = new GameObject[6];
            if (chamberProjectiles == null || chamberProjectiles.Length != 6)
                chamberProjectiles = new GameObject[6];

            for (int i = 0; i < 6; i++)
            {
                if (chamberBullets[i] == null)
                {
                    Transform bt = FindDeepChild(transform, BulletNodeNames[i]);
                    if (bt != null) chamberBullets[i] = bt.gameObject;
                }
                if (chamberProjectiles[i] == null)
                {
                    Transform pt = FindDeepChild(transform, ProjectileNodeNames[i]);
                    if (pt != null) chamberProjectiles[i] = pt.gameObject;
                }
            }
        }

        private void CacheBulletAndProjectileTemplates()
        {
            for (int i = 0; i < 6; i++)
            {
                if (_bulletMesh == null && chamberBullets[i] != null)
                {
                    MeshFilter mf = chamberBullets[i].GetComponent<MeshFilter>();
                    MeshRenderer mr = chamberBullets[i].GetComponent<MeshRenderer>();
                    if (mf != null) _bulletMesh = mf.sharedMesh;
                    if (mr != null) _bulletMaterial = mr.sharedMaterial;
                    _bulletLocalScale = chamberBullets[i].transform.localScale;
                }

                if (_projectileMesh == null && chamberProjectiles[i] != null)
                {
                    MeshFilter mf = chamberProjectiles[i].GetComponent<MeshFilter>();
                    MeshRenderer mr = chamberProjectiles[i].GetComponent<MeshRenderer>();
                    if (mf != null) _projectileMesh = mf.sharedMesh;
                    if (mr != null) _projectileMaterial = mr.sharedMaterial;
                    _projectileLocalOffsetInBullet = chamberProjectiles[i].transform.localPosition;
                    _projectileLocalScale = chamberProjectiles[i].transform.localScale;
                }
            }
        }

        protected override AudioClip GetShootSound()
        {
            return shootClip != null ? shootClip : ProceduralGunAudio.RevolverShot;
        }

        public override bool RequestInterruptReload()
        {
            if (!_isReloading || _currentAmmo <= 0) return false;
            _cancelReloadRequested = true;
            return true;
        }

        protected override void OnDryFire()
        {
            _hammerStrikeTimer = 0.14f;
            _triggerPullTimer = 0.16f;
        }

        // Vent beside the top chamber, independent of the cylinder's rotation.
        protected override Vector3 ChamberVent => chamberTransform != null
            ? chamberTransform.position + transform.rotation * new Vector3(.016f, .013f, .018f)
            : base.ChamberVent;

        protected override void FireShot()
        {
            // Find the current loaded chamber (usually _activeChamberIndex)
            int fireSlot = FindNextChamberWithState(ChamberState.Loaded, _activeChamberIndex);
            if (fireSlot >= 0)
            {
                _chambers[fireSlot] = ChamberState.Spent;
                SyncChamberVisual(fireSlot);
                _activeChamberIndex = (fireSlot + 1) % _chambers.Length;
            }
            else
            {
                _activeChamberIndex = (_activeChamberIndex + 1) % _chambers.Length;
            }

            // Advance cylinder 60 degrees & animate hammer + trigger
            _targetCylinderAngle -= 60f;
            _hammerStrikeTimer = 0.16f;
            _triggerPullTimer = 0.18f;

            SpawnModelProjectile();
        }

        private void SpawnModelProjectile()
        {
            Vector3 rayOrigin = _aimCamera != null
                ? _aimCamera.transform.position
                : (muzzlePoint != null ? muzzlePoint.position : transform.position);
            Vector3 rayDir = _aimCamera != null ? _aimCamera.transform.forward : transform.forward;

            // Aim point along crosshair ray so projectile converges accurately on target
            Vector3 aimPoint = rayOrigin + rayDir * maxRange;
            Ray aimRay = new Ray(rayOrigin, rayDir);
            RaycastHit[] hits = Physics.RaycastAll(aimRay, maxRange, shootMask, QueryTriggerInteraction.Ignore);
            float closestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;
                if (_ownerRoot != null && h.collider.transform.IsChildOf(_ownerRoot)) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance < closestDist && h.distance > 0.4f)
                {
                    closestDist = h.distance;
                    aimPoint = h.point;
                }
            }

            Vector3 spawnPos = muzzlePoint != null ? muzzlePoint.position : rayOrigin + rayDir * 0.4f;
            Vector3 launchDir = (aimPoint - spawnPos).normalized;

            GameObject projObj = new GameObject("Revolver_Projectile");
            projObj.transform.position = spawnPos;
            projObj.transform.rotation = Quaternion.LookRotation(launchDir);

            // Use exact `projectile` mesh & material from revolver.fbx
            Vector3 worldScale = chamberProjectiles[0] != null
                ? chamberProjectiles[0].transform.lossyScale
                : Vector3.one;
            projObj.transform.localScale = worldScale * projectileVisualScale;

            MeshFilter mf = projObj.AddComponent<MeshFilter>();
            mf.sharedMesh = _projectileMesh;

            MeshRenderer mr = projObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _projectileMaterial != null ? _projectileMaterial : GetSharedTracerMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Subtle tracer tail behind the 3D projectile
            TrailRenderer tr = projObj.AddComponent<TrailRenderer>();
            tr.time = 0.045f;
            tr.startWidth = 0.011f;
            tr.endWidth = 0.002f;
            tr.sharedMaterial = GetSharedTracerMaterial();
            tr.startColor = new Color(1f, 0.88f, 0.45f, 0.85f);
            tr.endColor = new Color(1f, 0.50f, 0.12f, 0f);
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;

            BulletProjectile proj = projObj.AddComponent<BulletProjectile>();
            proj.Launch(
                launchDir,
                projectileSpeed,
                projectileGravity,
                damage,
                hitImpulse,
                shootMask,
                _ownerRoot,
                transform,
                InvokeHitSomething,
                SpawnImpactMarker);
        }

        protected override IEnumerator ReloadRoutine()
        {
            _isReloading = true;
            _cancelReloadRequested = false;
            _reloadProgress = 0f;

            // --- PHASE 1: Right thumb unlatches `release` while Left hand grasps & breaks barrel open ---
            _targetReloadPoseWeight = 1f;
            _targetReleaseAngle = -24f;
            AudioClip openClip = cylinderOpenClip != null ? cylinderOpenClip : (reloadClip != null ? reloadClip : ProceduralGunAudio.CylinderOpen);
            PlayClip(openClip, 0.90f, 1.0f);

            float t = 0f;
            while (t < openDuration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / openDuration);
                // Smoothly swing barrel open in lockstep as left hand grabs & pulls it down
                float swingP = SmoothStep01((p - 0.25f) / 0.70f);
                _targetBreakAngle = breakOpenAngle * swingP;
                _reloadProgress = p * 0.18f;
                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(RevolverFpsArmsAnimator.ReloadStage.OpenBarrel, p, true);
                }
                yield return null;
            }
            _targetBreakAngle = breakOpenAngle;

            // --- PHASE 2: Tilt & slap unloader rod with left hand to eject spent brass casings ---
            bool hadSpent = HasAnyChamberWithState(ChamberState.Spent);
            if (hadSpent)
            {
                float unloaderStroke = (_bulletMesh != null && _bulletMesh.bounds.size.z > 0.001f)
                    ? _bulletMesh.bounds.size.z * 0.65f
                    : 0.024f;

                bool ejected = false;
                t = 0f;
                while (t < ejectDuration)
                {
                    t += Time.deltaTime;
                    float p = Mathf.Clamp01(t / ejectDuration);
                    _targetUnloaderOffset = (p >= 0.28f && p < 0.78f) ? -unloaderStroke : 0f;

                    // Crisp rearward tip of revolver to help dump spent shells out
                    float tipWave = Mathf.Sin(p * Mathf.PI);
                    _reloadMicroEuler = Vector3.Lerp(_reloadMicroEuler, new Vector3(-14f * tipWave, 0f, 5f * tipWave), Time.deltaTime * 16f);

                    if (!ejected && p >= 0.46f)
                    {
                        ejected = true;
                        EjectAllSpentCasings();
                        _reloadMicroPos += new Vector3(0f, 0.012f, -0.010f);
                    }

                    if (fpsArmsAnimator != null)
                    {
                        fpsArmsAnimator.SetReloadState(RevolverFpsArmsAnimator.ReloadStage.EjectCasings, p, true);
                    }
                    _reloadProgress = 0.18f + 0.08f * p;
                    yield return null;
                }
                _targetUnloaderOffset = 0f;
            }

            // --- PHASE 3: Left hand grabs & inserts live rounds ONE BY ONE into empty chambers ---
            int roundsToLoad = magazineSize - _currentAmmo;
            if (!infiniteReserveAmmo)
            {
                roundsToLoad = Mathf.Min(roundsToLoad, _currentReserve);
            }

            int loadedCount = 0;
            while (loadedCount < roundsToLoad && !_cancelReloadRequested)
            {
                int slotIdx = FindNextChamberWithState(ChamberState.Empty, 0);
                if (slotIdx < 0) break;

                // Rotate cylinder so this empty slot sits cleanly at the 12 o'clock top position
                _targetCylinderAngle = slotIdx * -60f;
                yield return StartCoroutine(AnimateSingleBulletInsert(slotIdx));

                _chambers[slotIdx] = ChamberState.Loaded;
                SyncChamberVisual(slotIdx);

                _currentAmmo++;
                if (!infiniteReserveAmmo)
                {
                    _currentReserve = Mathf.Max(0, _currentReserve - 1);
                }

                loadedCount++;
                _reloadProgress = 0.26f + 0.58f * (loadedCount / (float)Mathf.Max(1, roundsToLoad));
                AudioClip insertClip = shellInsertClip != null ? shellInsertClip : ProceduralGunAudio.ShellInsert;
                float pitchMin = Mathf.Min(shellInsertPitchMin, shellInsertPitchMax);
                float pitchMax = Mathf.Max(shellInsertPitchMin, shellInsertPitchMax);
                PlayClip(insertClip, shellInsertVolume, UnityEngine.Random.Range(pitchMin, pitchMax));

                // Tactile seating micro-nudge as the left hand presses the round home
                _reloadMicroPos += new Vector3(0.004f, -0.005f, 0.006f);
                _reloadMicroEuler += new Vector3(2.8f, 1.5f, -1.8f);

                // Brief pull-back/release off the seated bullet before grabbing the next round
                if (fpsArmsAnimator != null)
                {
                    float pullDur = 0.065f;
                    float pt = 0f;
                    Transform slotT = chamberBullets[slotIdx] != null ? chamberBullets[slotIdx].transform : null;
                    while (pt < pullDur)
                    {
                        pt += Time.deltaTime;
                        fpsArmsAnimator.SetReloadState(
                            RevolverFpsArmsAnimator.ReloadStage.PullHandBack,
                            Mathf.Clamp01(pt / pullDur),
                            true,
                            slotT,
                            null,
                            GetCachedBulletLengthMeters());
                        yield return null;
                    }
                }
                else
                {
                    yield return new WaitForSeconds(0.06f);
                }
            }

            CleanupReloadBulletVisual();

            // Align cylinder to the first loaded chamber so the next shot fires cleanly
            int readySlot = FindNextChamberWithState(ChamberState.Loaded, 0);
            if (readySlot >= 0)
            {
                _activeChamberIndex = readySlot;
                _targetCylinderAngle = readySlot * -60f;
            }

            // --- PHASE 4: Left hand scoops under barrel & snaps it shut, then returns to combat grip ---
            _targetUnloaderOffset = 0f;
            bool playedCloseSound = false;

            t = 0f;
            while (t < closeDuration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / closeDuration);

                if (p >= 0.22f)
                {
                    _targetBreakAngle = 0f;
                    _targetReleaseAngle = 0f;
                    if (!playedCloseSound)
                    {
                        playedCloseSound = true;
                        if (cylinderCloseClip != null)
                        {
                            PlayClip(cylinderCloseClip, 0.88f, 1.0f);
                        }
                        _reloadMicroPos += new Vector3(0f, 0.012f, -0.006f);
                        _reloadMicroEuler += new Vector3(-6.5f, 0f, -3f);
                    }
                }

                if (p >= 0.58f)
                {
                    _targetReloadPoseWeight = 0f;
                }

                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(RevolverFpsArmsAnimator.ReloadStage.CloseBarrel, p, p < 0.75f);
                }

                _reloadProgress = 0.84f + 0.16f * p;
                yield return null;
            }

            _targetBreakAngle = 0f;
            _targetReleaseAngle = 0f;
            _targetReloadPoseWeight = 0f;
            if (fpsArmsAnimator != null)
            {
                fpsArmsAnimator.SetReloadState(RevolverFpsArmsAnimator.ReloadStage.Idle, 0f, false);
            }

            _isReloading = false;
            _cancelReloadRequested = false;
            _reloadProgress = 0f;
            _reloadRoutine = null;
        }

        private float GetCachedBulletLengthMeters()
        {
            if (_bulletMesh != null && chamberBullets[0] != null)
            {
                float len = _bulletMesh.bounds.size.z * chamberBullets[0].transform.lossyScale.z;
                if (len > 0.01f && len < 0.12f) return len;
            }
            return 0.044f;
        }

        private GameObject CreateAnimatedReloadBullet(int slotIdx)
        {
            GameObject reloadRound = new GameObject("Reloading_Bullet");
            reloadRound.transform.SetParent(chamberTransform, false);
            reloadRound.transform.localScale = _bulletLocalScale;
            reloadRound.transform.localRotation = chamberBullets[slotIdx].transform.localRotation;

            MeshFilter bmf = reloadRound.AddComponent<MeshFilter>();
            bmf.sharedMesh = _bulletMesh;
            MeshRenderer bmr = reloadRound.AddComponent<MeshRenderer>();
            bmr.sharedMaterial = _bulletMaterial;
            bmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (_projectileMesh != null)
            {
                GameObject tip = new GameObject("Reloading_Projectile");
                tip.transform.SetParent(reloadRound.transform, false);
                tip.transform.localPosition = _projectileLocalOffsetInBullet;
                tip.transform.localRotation = Quaternion.identity;
                tip.transform.localScale = _projectileLocalScale;

                MeshFilter pmf = tip.AddComponent<MeshFilter>();
                pmf.sharedMesh = _projectileMesh;
                MeshRenderer pmr = tip.AddComponent<MeshRenderer>();
                pmr.sharedMaterial = _projectileMaterial != null ? _projectileMaterial : _bulletMaterial;
                pmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return reloadRound;
        }

        private IEnumerator AnimateSingleBulletInsert(int slotIdx)
        {
            if (chamberTransform == null || chamberBullets[slotIdx] == null || _bulletMesh == null)
            {
                yield return new WaitForSeconds(shellInsertDuration);
                yield break;
            }

            CleanupReloadBulletVisual();

            // Hand-driven insertion using RevolverFpsArmsAnimator
            if (fpsArmsAnimator != null)
            {
                Transform slotTransform = chamberBullets[slotIdx].transform;
                float bulletLenMeters = GetCachedBulletLengthMeters();

                float grabDur = shellInsertDuration * 0.28f;
                float bringDur = shellInsertDuration * 0.38f;
                float pushDur = shellInsertDuration * 0.34f;

                // Sub-phase A: Left hand reaches down-left to ammo pouch & pinches a fresh bullet
                float elapsed = 0f;
                while (elapsed < grabDur)
                {
                    elapsed += Time.deltaTime;
                    float p = Mathf.Clamp01(elapsed / grabDur);
                    fpsArmsAnimator.SetReloadState(
                        RevolverFpsArmsAnimator.ReloadStage.GrabBullet,
                        p,
                        true,
                        slotTransform,
                        null,
                        bulletLenMeters);
                    yield return null;
                }

                // Spawn the live 3D bullet right as the fingers finish pinching it
                GameObject reloadRound = CreateAnimatedReloadBullet(slotIdx);
                _activeReloadBulletVisual = reloadRound;

                // Sub-phase B: Left hand carries the pinched bullet up and aligns it behind the empty chamber
                elapsed = 0f;
                while (elapsed < bringDur && _isEquipped && reloadRound != null)
                {
                    elapsed += Time.deltaTime;
                    float p = Mathf.Clamp01(elapsed / bringDur);
                    fpsArmsAnimator.SetReloadState(
                        RevolverFpsArmsAnimator.ReloadStage.BringBulletToChamber,
                        p,
                        true,
                        slotTransform,
                        reloadRound != null ? reloadRound.transform : null,
                        bulletLenMeters);
                    yield return null;
                }

                // Sub-phase C: Left hand & fingers push the bullet smoothly straight into the chamber!
                elapsed = 0f;
                while (elapsed < pushDur && _isEquipped && reloadRound != null)
                {
                    elapsed += Time.deltaTime;
                    float p = Mathf.Clamp01(elapsed / pushDur);
                    fpsArmsAnimator.SetReloadState(
                        RevolverFpsArmsAnimator.ReloadStage.PushBulletIn,
                        p,
                        true,
                        slotTransform,
                        reloadRound != null ? reloadRound.transform : null,
                        bulletLenMeters);
                    yield return null;
                }

                CleanupReloadBulletVisual();
                yield break;
            }

            // Fallback (if no FPS arms animator is present)
            GameObject fallbackRound = CreateAnimatedReloadBullet(slotIdx);
            _activeReloadBulletVisual = fallbackRound;

            Vector3 seatPos = chamberBullets[slotIdx].transform.localPosition;
            float bulletLength = _bulletMesh.bounds.size.z;
            if (bulletLength < 0.001f) bulletLength = 0.04f;

            Vector3 approachStart = seatPos + new Vector3(-bulletLength * 0.8f, -bulletLength * 1.1f, -bulletLength * 2.2f);
            Vector3 alignedBehind = seatPos + new Vector3(0f, 0f, -bulletLength * 1.15f);

            float fallbackElapsed = 0f;
            while (fallbackElapsed < shellInsertDuration && _isEquipped && fallbackRound != null)
            {
                fallbackElapsed += Time.deltaTime;
                float u = Mathf.Clamp01(fallbackElapsed / shellInsertDuration);

                if (u < 0.45f)
                {
                    float p = SmoothStep01(u / 0.45f);
                    fallbackRound.transform.localPosition = Vector3.Lerp(approachStart, alignedBehind, p);
                    fallbackRound.transform.localRotation = Quaternion.Slerp(
                        Quaternion.Euler(22f, 24f, 0f),
                        chamberBullets[slotIdx].transform.localRotation,
                        p);
                }
                else
                {
                    float p = SmoothStep01((u - 0.45f) / 0.55f);
                    fallbackRound.transform.localPosition = Vector3.Lerp(alignedBehind, seatPos, p);
                    fallbackRound.transform.localRotation = chamberBullets[slotIdx].transform.localRotation;
                }

                yield return null;
            }

            CleanupReloadBulletVisual();
        }

        private void EjectAllSpentCasings()
        {
            int ejectedCount = 0;
            for (int i = 0; i < _chambers.Length; i++)
            {
                if (_chambers[i] != ChamberState.Spent) continue;

                Transform src = chamberBullets[i] != null ? chamberBullets[i].transform : chamberTransform;
                if (src != null && _bulletMesh != null)
                {
                    SpawnEjectedCasing(src.position, src.rotation, src.lossyScale);
                    ejectedCount++;
                }

                _chambers[i] = ChamberState.Empty;
                SyncChamberVisual(i);
            }

            if (ejectedCount > 0)
            {
                AudioClip dropClip = casingDropClip != null ? casingDropClip : ProceduralGunAudio.CasingDrop;
                PlayClip(dropClip, 0.72f, UnityEngine.Random.Range(0.92f, 1.08f));
            }
        }

        private void SpawnEjectedCasing(Vector3 worldPos, Quaternion worldRot, Vector3 worldScale)
        {
            GameObject casing = new GameObject("Ejected_Revolver_BulletCasing");
            casing.transform.position = worldPos;
            casing.transform.rotation = worldRot;
            casing.transform.localScale = worldScale;

            MeshFilter mf = casing.AddComponent<MeshFilter>();
            mf.sharedMesh = _bulletMesh;
            MeshRenderer mr = casing.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _bulletMaterial;

            CapsuleCollider col = casing.AddComponent<CapsuleCollider>();
            col.direction = 2; // Along Z
            col.radius = Mathf.Max(0.003f, _bulletMesh.bounds.extents.x);
            col.height = Mathf.Max(0.015f, _bulletMesh.bounds.size.z);

            Rigidbody rb = casing.AddComponent<Rigidbody>();
            rb.mass = 0.04f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            // Pop backward out of the open cylinder with natural upward arc & side scatter
            Vector3 ejectDir = (worldRot * Vector3.back) * 0.85f
                             + Vector3.up * 0.45f
                             + (transform.right * UnityEngine.Random.Range(-0.35f, 0.45f));
            Vector3 vel = ejectDir.normalized * (casingEjectSpeed * UnityEngine.Random.Range(0.85f, 1.25f));

#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = vel;
#else
            rb.velocity = vel;
#endif
            rb.angularVelocity = new Vector3(
                UnityEngine.Random.Range(-18f, 18f),
                UnityEngine.Random.Range(-14f, 14f),
                UnityEngine.Random.Range(-16f, 16f));

            Destroy(casing, casingLifetime);
        }

        protected override void GetReloadPoseOffset(out Vector3 posOffset, out Vector3 eulerOffset)
        {
            // Center-frame hero reload presentation: tilts open 6-shot cylinder directly toward camera
            // so left hand grabbing & pushing each live round into the bore is completely unobstructed
            posOffset = new Vector3(-0.075f, 0.018f, -0.045f) * _reloadPoseWeight + _reloadMicroPos;
            eulerOffset = new Vector3(16f, -26f, 14f) * _reloadPoseWeight + _reloadMicroEuler;
        }

        protected override void UpdateCustomWeaponParts()
        {
            float dt = Time.deltaTime;

            _reloadPoseWeight = Mathf.Lerp(_reloadPoseWeight, _targetReloadPoseWeight, dt * 10f);
            _reloadMicroPos = Vector3.Lerp(_reloadMicroPos, Vector3.zero, dt * 14f);
            _reloadMicroEuler = Vector3.Lerp(_reloadMicroEuler, Vector3.zero, dt * 14f);
            _currentBreakAngle = Mathf.Lerp(_currentBreakAngle, _targetBreakAngle, dt * 13f);
            _currentReleaseAngle = Mathf.Lerp(_currentReleaseAngle, _targetReleaseAngle, dt * 18f);
            _currentUnloaderOffset = Mathf.Lerp(_currentUnloaderOffset, _targetUnloaderOffset, dt * 18f);
            _currentCylinderAngle = Mathf.Lerp(_currentCylinderAngle, _targetCylinderAngle, dt * 18f);

            if (frontHinge != null)
            {
                frontHinge.localRotation = _frontRestRot * Quaternion.Euler(_currentBreakAngle, 0f, 0f);
            }

            if (releaseTransform != null)
            {
                releaseTransform.localRotation = _releaseRestRot * Quaternion.Euler(_currentReleaseAngle, 0f, 0f);
            }

            if (unloaderTransform != null)
            {
                unloaderTransform.localPosition = _unloaderRestPos + new Vector3(0f, 0f, _currentUnloaderOffset);
            }

            if (chamberTransform != null)
            {
                chamberTransform.localRotation = _chamberRestRot * Quaternion.Euler(0f, 0f, _currentCylinderAngle);
            }

            if (hammerTransform != null)
            {
                float hammerAngle = 0f;
                if (_hammerStrikeTimer > 0f)
                {
                    _hammerStrikeTimer = Mathf.Max(0f, _hammerStrikeTimer - dt);
                    float u = _hammerStrikeTimer / 0.14f;
                    // Quickly cocks back then snaps forward
                    hammerAngle = -42f * Mathf.Sin(u * Mathf.PI);
                }
                hammerTransform.localRotation = _hammerRestRot * Quaternion.Euler(hammerAngle, 0f, 0f);
            }

            if (triggerTransform != null)
            {
                float trigAngle = 0f;
                if (_triggerPullTimer > 0f)
                {
                    _triggerPullTimer = Mathf.Max(0f, _triggerPullTimer - dt);
                    float u = _triggerPullTimer / 0.18f;
                    trigAngle = 28f * Mathf.Sin(u * Mathf.PI);
                }
                triggerTransform.localRotation = _triggerRestRot * Quaternion.Euler(trigAngle, 0f, 0f);
            }

            if (fpsArmsAnimator != null)
            {
                float trigPull01 = _triggerPullTimer > 0f ? Mathf.Sin((_triggerPullTimer / 0.18f) * Mathf.PI) : 0f;
                fpsArmsAnimator.SetCombatState(trigPull01, _isAiming);
            }
        }

        public override void OnDropped(Vector3 dropPosition, Vector3 throwVelocity)
        {
            CleanupReloadBulletVisual();
            _cancelReloadRequested = false;
            _targetReloadPoseWeight = 0f;
            _reloadPoseWeight = 0f;
            _reloadMicroPos = Vector3.zero;
            _reloadMicroEuler = Vector3.zero;
            if (fpsArmsAnimator != null)
            {
                fpsArmsAnimator.ResetToIdleImmediate();
            }
            _targetBreakAngle = 0f;
            _currentBreakAngle = 0f;
            _targetReleaseAngle = 0f;
            _currentReleaseAngle = 0f;
            _targetUnloaderOffset = 0f;
            _currentUnloaderOffset = 0f;

            if (frontHinge != null) frontHinge.localRotation = _frontRestRot;
            if (releaseTransform != null) releaseTransform.localRotation = _releaseRestRot;
            if (unloaderTransform != null) unloaderTransform.localPosition = _unloaderRestPos;
            if (hammerTransform != null) hammerTransform.localRotation = _hammerRestRot;
            if (triggerTransform != null) triggerTransform.localRotation = _triggerRestRot;

            base.OnDropped(dropPosition, throwVelocity);
        }

        private void CleanupReloadBulletVisual()
        {
            if (_activeReloadBulletVisual != null)
            {
                Destroy(_activeReloadBulletVisual);
                _activeReloadBulletVisual = null;
            }
        }

        private void SyncAllChamberVisuals()
        {
            for (int i = 0; i < _chambers.Length; i++)
            {
                SyncChamberVisual(i);
            }
        }

        private void SyncChamberVisual(int index)
        {
            if (index < 0 || index >= _chambers.Length) return;
            ChamberState state = _chambers[index];

            if (chamberBullets[index] != null)
            {
                chamberBullets[index].SetActive(state != ChamberState.Empty);
            }
            if (chamberProjectiles[index] != null)
            {
                chamberProjectiles[index].SetActive(state == ChamberState.Loaded);
            }
        }

        private int FindNextChamberWithState(ChamberState desired, int startIndex)
        {
            for (int offset = 0; offset < _chambers.Length; offset++)
            {
                int idx = (startIndex + offset) % _chambers.Length;
                if (_chambers[idx] == desired) return idx;
            }
            return -1;
        }

        private bool HasAnyChamberWithState(ChamberState desired)
        {
            return FindNextChamberWithState(desired, 0) >= 0;
        }

        private static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
