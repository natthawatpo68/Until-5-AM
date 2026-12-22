using System.Collections;
using Until5AM.Combat;
using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// 12-gauge shotgun with a sliding pump or a top-loading lever action.
    /// - Fires an 8-pellet buckshot spread with individual tracers, impact markers, and heavy impulse.
    /// - Animates trigger pull + full hand-driven pump-action cycle after every shot, sliding `pump`
    ///   backward and ejecting a physical 3D spinning shotgun `shell` from the right ejection port.
    /// - Performs a hand-driven shell-by-shell reload: tilts the receiver to expose `inserter`,
    ///   reaches down-left with the FPS arm to pinch each 3D `shell` and push it up through the
    ///   hinging loading gate (interruptible by firing), and racks the pump if reloaded from empty.
    /// </summary>
    public class ShotgunWeapon : GunWeapon
    {
        [Header("Shotgun Parts (Auto-wired from shotgun.fbx)")]
        [SerializeField] private Transform pumpTransform = null;
        [SerializeField] private Transform triggerTransform = null;
        [SerializeField] private Transform inserterTransform = null;
        [SerializeField] private GameObject shellTemplateObject = null;
        [SerializeField] private Transform shellEjectPoint = null;
        [SerializeField] private ShotgunFpsArmsAnimator fpsArmsAnimator = null;

        [Header("Optional Winchester action (pivots aligned with ModelRoot)")]
        [SerializeField] private Transform leverTransform;
        [SerializeField] private Transform breechTransform;

        [Header("Buckshot Ballistics")]
        [SerializeField] private int pelletCount = 8;
        [SerializeField] private float spreadAngleDeg = 4.2f;
        [SerializeField] private float shellEjectSpeed = 2.6f;
        [SerializeField] private float shellLifetime = 7f;

        [Header("Pump & Reload Timing")]
        [SerializeField] private float pumpStrokeMeters = 0.082f;
        [SerializeField] private float postShotPumpDelay = 0.13f;
        [SerializeField] private float pumpBackDuration = 0.17f;
        [SerializeField] private float pumpForwardDuration = 0.16f;
        [SerializeField] private float tiltOpenDuration = 0.24f;
        [SerializeField] private float shellLoadDuration = 0.44f;
        [SerializeField] private float returnDuration = 0.24f;

        [Header("Shotgun Custom Reload & Pump Audio (Procedural Fallback If Null)")]
        [Tooltip("Sound played repeatedly each time a single shotgun shell is inserted into the loading port.")]
        [SerializeField] private AudioClip shellInsertClip = null;
        [SerializeField] [Range(0f, 1.5f)] private float shellInsertVolume = 0.95f;
        [SerializeField] private float shellInsertPitchMin = 0.95f;
        [SerializeField] private float shellInsertPitchMax = 1.05f;
        [Tooltip("Optional combined pump rack sound (CHICK-CHACK) played when pumping the forend.")]
        [SerializeField] private AudioClip pumpRackClip = null;
        [SerializeField] private AudioClip pumpBackClip = null;
        [SerializeField] private AudioClip pumpForwardClip = null;
        [SerializeField] private AudioClip casingDropClip = null;

        // Rest transforms captured in Awake
        private Vector3 _pumpRestLocalPos;
        private Quaternion _triggerRestRot;
        private Quaternion _inserterRestRot;

        // Cached 12-gauge shell mesh/material from shotgun.fbx
        private Mesh _shellMesh;
        private Material _shellMaterial;
        private Vector3 _shellWorldScale = Vector3.one;
        private float _shellLengthMeters = 0.064f;

        // Animation runtime state
        private float _currentPumpMeters;
        private float _targetPumpMeters;
        private float _currentInserterAngle;
        private float _targetInserterAngle;
        private float _triggerPullTimer;
        private float _reloadPoseWeight;
        private float _targetReloadPoseWeight;
        private Vector3 _microPos;
        private Vector3 _microEuler;
        private bool _cancelReloadRequested;
        private bool _needsChamberRack;

        private Coroutine _pumpRoutine;
        public bool IsPumping => _pumpRoutine != null;
        private GameObject _activeReloadShellVisual;

        private static readonly RaycastHit[] PelletRaycastBuffer = new RaycastHit[16];

        protected override void Awake()
        {
            base.Awake();

            if (pumpTransform != null) _pumpRestLocalPos = pumpTransform.localPosition;
            if (triggerTransform != null) _triggerRestRot = triggerTransform.localRotation;
            if (inserterTransform != null) _inserterRestRot = inserterTransform.localRotation;

            CacheShellTemplate();
        }

        protected override void AutoWireChildReferences()
        {
            base.AutoWireChildReferences();

            if (pumpTransform == null) pumpTransform = FindDeepChild(transform, "pump");
            if (triggerTransform == null) triggerTransform = FindDeepChild(transform, "trigger");
            if (inserterTransform == null) inserterTransform = FindDeepChild(transform, "inserter");
            if (shellEjectPoint == null) shellEjectPoint = FindDeepChild(transform, "ShellEjectPoint");
            if (shellTemplateObject == null)
            {
                Transform st = FindDeepChild(transform, "shell");
                if (st != null) shellTemplateObject = st.gameObject;
            }
            if (fpsArmsAnimator == null) fpsArmsAnimator = GetComponentInChildren<ShotgunFpsArmsAnimator>(true);
            if (fpsArmsAnimator != null)
            {
                Transform modelRoot = FindDeepChild(transform, "ModelRoot") ?? transform;
                fpsArmsAnimator.SetWeaponReferences(modelRoot, pumpTransform, inserterTransform, triggerTransform, leverTransform);
            }
        }

        private void CacheShellTemplate()
        {
            if (shellTemplateObject == null) return;

            MeshFilter mf = shellTemplateObject.GetComponent<MeshFilter>();
            MeshRenderer mr = shellTemplateObject.GetComponent<MeshRenderer>();
            if (mf != null) _shellMesh = mf.sharedMesh;
            if (mr != null) _shellMaterial = mr.sharedMaterial;
            _shellWorldScale = shellTemplateObject.transform.lossyScale;

            if (_shellMesh != null)
            {
                float len = _shellMesh.bounds.size.z * _shellWorldScale.z;
                if (len > 0.02f && len < 0.14f) _shellLengthMeters = len;
            }

            // Hide the static template shell sitting underneath the model
            shellTemplateObject.SetActive(false);
        }

        protected override AudioClip GetShootSound()
        {
            return shootClip != null || assignedClipsOnly ? shootClip : ProceduralGunAudio.ShotgunBlast;
        }

        public override bool RequestInterruptReload()
        {
            if (!_isReloading || _currentAmmo <= 0) return false;
            _cancelReloadRequested = true;
            return true;
        }

        protected override void OnDryFire()
        {
            _triggerPullTimer = 0.16f;
        }

        protected override Vector3 ChamberVent => shellEjectPoint != null
            ? shellEjectPoint.position : base.ChamberVent;

        protected override void FireShot()
        {
            StopReloadAudio();
            _triggerPullTimer = 0.18f;

            Vector3 rayOrigin = _aimCamera != null
                ? _aimCamera.transform.position
                : (muzzlePoint != null ? muzzlePoint.position : transform.position);
            Vector3 forward = _aimCamera != null ? _aimCamera.transform.forward : transform.forward;
            Vector3 right = _aimCamera != null ? _aimCamera.transform.right : transform.right;
            Vector3 up = _aimCamera != null ? _aimCamera.transform.up : transform.up;
            Vector3 tracerStart = muzzlePoint != null ? muzzlePoint.position : rayOrigin + forward * 0.55f;

            float spreadRad = spreadAngleDeg * Mathf.Deg2Rad;
            float perPelletDamage = damage / Mathf.Max(1, pelletCount);
            float perPelletImpulse = hitImpulse / Mathf.Max(1, pelletCount);

            bool anyHit = false;
            bool anyDamageable = false;

            for (int p = 0; p < pelletCount; p++)
            {
                // Uniform disk spread inside cone
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float radius = Mathf.Sqrt(UnityEngine.Random.value) * Mathf.Tan(spreadRad);
                Vector3 pelletDir = (forward + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius).normalized;

                Ray ray = new Ray(rayOrigin, pelletDir);
                int hitCount = Physics.RaycastNonAlloc(ray, PelletRaycastBuffer, maxRange, shootMask, QueryTriggerInteraction.Ignore);

                bool foundHit = false;
                RaycastHit closestHit = default;
                float closestDist = float.MaxValue;

                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit h = PelletRaycastBuffer[i];
                    if (h.collider == null) continue;
                    if (_ownerRoot != null && h.collider.transform.IsChildOf(_ownerRoot)) continue;
                    if (h.collider.transform.IsChildOf(transform)) continue;

                    if (h.distance < closestDist)
                    {
                        closestDist = h.distance;
                        closestHit = h;
                        foundHit = true;
                    }
                }

                Vector3 tracerEnd = foundHit ? closestHit.point : rayOrigin + pelletDir * maxRange;
                SpawnPelletTracer(tracerStart, tracerEnd);

                if (foundHit)
                {
                    anyHit = true;
                    bool hitDmg = false;
                    IDamageable damageable = closestHit.collider.GetComponentInParent<IDamageable>();
                    if (damageable != null && damageable.IsAlive)
                    {
                        damageable.TakeDamage(perPelletDamage, closestHit.point, closestHit.normal, pelletDir);
                        hitDmg = true;
                        anyDamageable = true;
                    }

                    Rigidbody hitRb = closestHit.rigidbody;
                    if (hitRb != null && !hitRb.isKinematic)
                    {
                        hitRb.AddForceAtPosition(pelletDir * perPelletImpulse, closestHit.point, ForceMode.Impulse);
                    }

                    SpawnImpactMarker(closestHit.point, closestHit.normal, hitDmg);
                }
            }

            if (anyHit)
            {
                InvokeHitSomething(anyDamageable);
            }

            // Trigger hand-driven pump-action rack & spent shell ejection after blast!
            _needsChamberRack = (_currentAmmo <= 0);
            if (_pumpRoutine != null) StopCoroutine(_pumpRoutine);
            _pumpRoutine = StartCoroutine(PostShotPumpRoutine());
        }

        private IEnumerator PostShotPumpRoutine()
        {
            _nextFireTime = Mathf.Max(_nextFireTime, Time.time + postShotPumpDelay + pumpBackDuration + pumpForwardDuration + 0.05f);

            yield return new WaitForSeconds(postShotPumpDelay);

            if ((_isReloading && leverTransform == null) || !_isEquipped)
            {
                _pumpRoutine = null;
                yield break;
            }

            yield return StartCoroutine(PerformPumpCycle(ejectSpentShell: true));

            _pumpRoutine = null;
        }

        private IEnumerator PerformPumpCycle(bool ejectSpentShell)
        {
            // Pull pump forend backward ("CHICK!")
            if (pumpRackClip != null)
            {
                PlayClip(pumpRackClip, 0.92f, UnityEngine.Random.Range(0.96f, 1.04f));
            }
            else
            {
                PlayClip(pumpBackClip != null || assignedClipsOnly ? pumpBackClip : ProceduralGunAudio.ShotgunPumpBack, 0.85f, UnityEngine.Random.Range(0.95f, 1.05f));
            }
            _currentRecoilPos += new Vector3(0f, -0.008f, -0.018f);
            _currentRecoilPitch = Mathf.Min(_currentRecoilPitch + 3.2f, 24f);
            _microPos += new Vector3(0f, -0.006f, -0.012f);
            _microEuler += new Vector3(-3.0f, 2.0f, 3.5f);

            bool ejected = false;
            float t = 0f;
            while (t < pumpBackDuration)
            {
                t += Time.deltaTime;
                float p = SmoothStep01(t / pumpBackDuration);
                _targetPumpMeters = -pumpStrokeMeters * p;

                if (ejectSpentShell && !ejected && p >= 0.72f)
                {
                    ejected = true;
                    SpawnEjectedShell();
                }

                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(ShotgunFpsArmsAnimator.ReloadStage.PumpRack, p * 0.5f, _isReloading);
                }
                yield return null;
            }
            _targetPumpMeters = -pumpStrokeMeters;

            yield return new WaitForSeconds(0.03f);

            // Slam pump forend forward ("CHACK!")
            if (pumpRackClip == null)
            {
                PlayClip(pumpForwardClip != null || assignedClipsOnly ? pumpForwardClip : ProceduralGunAudio.ShotgunPumpForward, 0.90f, UnityEngine.Random.Range(0.96f, 1.04f));
            }
            _currentRecoilPos += new Vector3(0f, 0.006f, 0.014f);
            _microPos += new Vector3(0f, 0.006f, 0.012f);
            _microEuler += new Vector3(2.8f, -1.5f, -3.0f);

            t = 0f;
            while (t < pumpForwardDuration)
            {
                t += Time.deltaTime;
                float p = SmoothStep01(t / pumpForwardDuration);
                _targetPumpMeters = -pumpStrokeMeters * (1f - p);

                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(ShotgunFpsArmsAnimator.ReloadStage.PumpRack, 0.5f + p * 0.5f, _isReloading);
                }
                yield return null;
            }

            _targetPumpMeters = 0f;
            if (!_isReloading && fpsArmsAnimator != null)
            {
                fpsArmsAnimator.SetReloadState(ShotgunFpsArmsAnimator.ReloadStage.Idle, 0f, false);
            }
        }

        protected override IEnumerator ReloadRoutine()
        {
            _isReloading = true;
            _cancelReloadRequested = false;
            _reloadProgress = 0f;

            if (_pumpRoutine != null && leverTransform != null)
            {
                // Let the spent shell clear the top port before feeding another one.
                yield return _pumpRoutine;
            }
            else if (_pumpRoutine != null)
            {
                StopCoroutine(_pumpRoutine);
                _pumpRoutine = null;
                _targetPumpMeters = 0f;
            }

            bool startedEmpty = (_currentAmmo <= 0) || _needsChamberRack;

            // Open the Winchester as the gun rolls, keeping it open between shells.
            _targetReloadPoseWeight = 1f;
            float t = 0f;
            while (t < tiltOpenDuration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / tiltOpenDuration);
                _reloadProgress = p * 0.14f;
                if (leverTransform != null) _targetPumpMeters = -pumpStrokeMeters * SmoothStep01(p);
                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(ShotgunFpsArmsAnimator.ReloadStage.TiltForReload, p, true);
                }
                yield return null;
            }

            // --- PHASE 2: Left hand grabs & pushes live 12-gauge shells ONE BY ONE through `inserter` ---
            int shellsToLoad = magazineSize - _currentAmmo;
            if (!infiniteReserveAmmo)
            {
                shellsToLoad = Mathf.Min(shellsToLoad, _currentReserve);
            }

            // Shotgun Reload.mp3 contains six insertions followed by the closing rack.
            bool fullReloadAudio = leverTransform != null && reloadClip != null && shellsToLoad == 6;
            const float pullDur = 0.075f;
            int loadedCount = 0;
            while (loadedCount < shellsToLoad && !_cancelReloadRequested)
            {
                yield return StartCoroutine(AnimateSingleShellInsert(fullReloadAudio && loadedCount == 0, pullDur));

                _currentAmmo++;
                if (!infiniteReserveAmmo)
                {
                    _currentReserve = Mathf.Max(0, _currentReserve - 1);
                }

                loadedCount++;
                _reloadProgress = 0.14f + 0.66f * (loadedCount / (float)Mathf.Max(1, shellsToLoad));
                if (!fullReloadAudio)
                {
                    AudioClip insertClip = shellInsertClip != null || assignedClipsOnly ? shellInsertClip : ProceduralGunAudio.ShellInsert;
                    float pMin = Mathf.Min(shellInsertPitchMin, shellInsertPitchMax);
                    float pMax = Mathf.Max(shellInsertPitchMin, shellInsertPitchMax);
                    PlayClip(insertClip, shellInsertVolume, UnityEngine.Random.Range(pMin, pMax));
                }

                // Tactile upward receiver bump as shell clicks past the magazine latch
                _microPos += new Vector3(0.004f, 0.010f, 0.006f);
                _microEuler += new Vector3(-2.5f, 1.2f, -3.5f);

                // Clean brief pull-back off loading gate
                if (fpsArmsAnimator != null)
                {
                    float pt = 0f;
                    while (pt < pullDur)
                    {
                        pt += Time.deltaTime;
                        fpsArmsAnimator.SetReloadState(
                            ShotgunFpsArmsAnimator.ReloadStage.PullHandBack,
                            Mathf.Clamp01(pt / pullDur),
                            true,
                            null,
                            _shellLengthMeters);
                        yield return null;
                    }
                }
                else
                {
                    yield return new WaitForSeconds(0.07f);
                }
            }

            CleanupReloadShellVisual();
            _targetInserterAngle = 0f;

            if (fullReloadAudio && loadedCount < shellsToLoad) StopReloadAudio();

            // --- PHASE 3: Return left hand to pump forend ---
            _targetReloadPoseWeight = 0f;
            t = 0f;
            while (t < returnDuration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / returnDuration);
                _reloadProgress = 0.80f + 0.12f * p;
                if (leverTransform != null) _targetPumpMeters = -pumpStrokeMeters * (1f - SmoothStep01(p));
                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(ShotgunFpsArmsAnimator.ReloadStage.ReturnToPump, p, p < 0.7f);
                }
                yield return null;
            }

            // --- PHASE 4: If reloaded from empty, rack the pump ("CHICK-CHACK!") to chamber a shell ---
            if (leverTransform != null)
            {
                // Closing the lever already chambers the first round.
                _targetPumpMeters = 0f;
                _needsChamberRack = false;
            }
            else if (startedEmpty && loadedCount > 0)
            {
                yield return StartCoroutine(PerformPumpCycle(ejectSpentShell: false));
                _needsChamberRack = false;
            }

            if (fpsArmsAnimator != null)
            {
                fpsArmsAnimator.SetReloadState(ShotgunFpsArmsAnimator.ReloadStage.Idle, 0f, false);
            }

            _isReloading = false;
            _cancelReloadRequested = false;
            _reloadProgress = 0f;
            _reloadRoutine = null;
        }

        private IEnumerator AnimateSingleShellInsert(bool startFullReloadAudio, float pullDuration)
        {
            CleanupReloadShellVisual();

            float grabDur = shellLoadDuration * 0.28f;
            float bringDur = shellLoadDuration * 0.36f;
            float pushDur = shellLoadDuration * 0.36f;

            // Sub-phase A: Left hand reaches down-left & pinches fresh red 12-gauge shell
            float elapsed = 0f;
            while (elapsed < grabDur)
            {
                elapsed += Time.deltaTime;
                float p = Mathf.Clamp01(elapsed / grabDur);
                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(
                        ShotgunFpsArmsAnimator.ReloadStage.GrabShell,
                        p,
                        true,
                        null,
                        _shellLengthMeters);
                }
                yield return null;
            }

            // Spawn the 3D red 12-gauge shell visual inside the left hand's pinch grip
            GameObject reloadShell = CreateReloadShellVisual();
            _activeReloadShellVisual = reloadShell;

            // Sub-phase B: Bring pinched shell up cleanly underneath the loading port
            elapsed = 0f;
            while (elapsed < bringDur)
            {
                elapsed += Time.deltaTime;
                float p = Mathf.Clamp01(elapsed / bringDur);
                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(
                        ShotgunFpsArmsAnimator.ReloadStage.BringShellToPort,
                        p,
                        true,
                        reloadShell != null ? reloadShell.transform : null,
                        _shellLengthMeters);
                }
                yield return null;
            }

            // Sub-phase C: Push shell straight up-forward through the hinging `inserter` flap!
            if (startFullReloadAudio)
            {
                // Match the recorded interval between clicks to the hand cycle.
                _audioSource.clip = reloadClip;
                _audioSource.pitch = 0.515f / (shellLoadDuration + pullDuration);
                _audioSource.Play();
            }
            elapsed = 0f;
            while (elapsed < pushDur)
            {
                elapsed += Time.deltaTime;
                float p = Mathf.Clamp01(elapsed / pushDur);
                // Hinge the loading gate (`inserter`) inward as the shell passes through, then snap closed
                _targetInserterAngle = -34f * Mathf.Sin(p * Mathf.PI);

                if (fpsArmsAnimator != null)
                {
                    fpsArmsAnimator.SetReloadState(
                        ShotgunFpsArmsAnimator.ReloadStage.PushShellIn,
                        p,
                        true,
                        reloadShell != null ? reloadShell.transform : null,
                        _shellLengthMeters);
                }
                yield return null;
            }

            _targetInserterAngle = 0f;
            CleanupReloadShellVisual();
        }

        private GameObject CreateReloadShellVisual()
        {
            if (_shellMesh == null) return null;

            GameObject shellObj = new GameObject("Reloading_ShotgunShell");
            shellObj.transform.SetParent(transform, false);
            shellObj.transform.localScale = _shellWorldScale;

            MeshFilter mf = shellObj.AddComponent<MeshFilter>();
            mf.sharedMesh = _shellMesh;
            MeshRenderer mr = shellObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _shellMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return shellObj;
        }

        private void SpawnEjectedShell()
        {
            if (_shellMesh == null) return;

            Transform src = shellEjectPoint != null ? shellEjectPoint : transform;
            Vector3 spawnPos = shellEjectPoint != null
                ? shellEjectPoint.position
                : transform.TransformPoint(new Vector3(0.022f, 0.032f, 0.095f));
            Quaternion spawnRot = src.rotation;

            GameObject casing = new GameObject("Ejected_ShotgunShell");
            casing.transform.position = spawnPos;
            casing.transform.rotation = spawnRot;
            casing.transform.localScale = _shellWorldScale;

            MeshFilter mf = casing.AddComponent<MeshFilter>();
            mf.sharedMesh = _shellMesh;
            MeshRenderer mr = casing.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _shellMaterial;

            CapsuleCollider col = casing.AddComponent<CapsuleCollider>();
            col.direction = 2;
            col.radius = Mathf.Max(0.006f, _shellMesh.bounds.extents.x);
            col.height = Mathf.Max(0.03f, _shellMesh.bounds.size.z);

            Rigidbody rb = casing.AddComponent<Rigidbody>();
            rb.mass = 0.055f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            Vector3 ejectDir = src.right * UnityEngine.Random.Range(0.85f, 1.15f)
                             + src.up * UnityEngine.Random.Range(0.45f, 0.72f)
                             - src.forward * UnityEngine.Random.Range(0.10f, 0.30f);
            Vector3 vel = ejectDir.normalized * (shellEjectSpeed * UnityEngine.Random.Range(0.88f, 1.18f));

#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = vel;
#else
            rb.velocity = vel;
#endif
            rb.angularVelocity = new Vector3(
                UnityEngine.Random.Range(-16f, 16f),
                UnityEngine.Random.Range(-22f, 22f),
                UnityEngine.Random.Range(-18f, 18f));

            PlayClip(casingDropClip != null || assignedClipsOnly ? casingDropClip : ProceduralGunAudio.CasingDrop, 0.55f, UnityEngine.Random.Range(0.75f, 0.88f));
            Destroy(casing, shellLifetime);
        }

        private void SpawnPelletTracer(Vector3 start, Vector3 end)
        {
            GameObject tracerObj = new GameObject("ShotgunPelletTracer");
            LineRenderer lr = tracerObj.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = 0.008f;
            lr.endWidth = 0.002f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = GetSharedTracerMaterial();
            lr.startColor = new Color(1f, 0.86f, 0.42f, 0.78f);
            lr.endColor = new Color(1f, 0.48f, 0.10f, 0.0f);
            Destroy(tracerObj, 0.048f);
        }

        protected override void GetReloadPoseOffset(out Vector3 posOffset, out Vector3 eulerOffset)
        {
            // Lift & roll shotgun cleanly into hero view so bottom loading gate (`inserter`) & left hand pushing each shell are crystal clear
            posOffset = new Vector3(-0.080f, 0.068f, -0.015f) * _reloadPoseWeight + _microPos;
            eulerOffset = new Vector3(12f, -24f, 56f) * _reloadPoseWeight + _microEuler;
        }

        protected override void UpdateCustomWeaponParts()
        {
            float dt = Time.deltaTime;

            _reloadPoseWeight = Mathf.Lerp(_reloadPoseWeight, _targetReloadPoseWeight, dt * 10f);
            _microPos = Vector3.Lerp(_microPos, Vector3.zero, dt * 13f);
            _microEuler = Vector3.Lerp(_microEuler, Vector3.zero, dt * 13f);
            _currentPumpMeters = Mathf.Lerp(_currentPumpMeters, _targetPumpMeters, dt * 26f);
            _currentInserterAngle = Mathf.Lerp(_currentInserterAngle, _targetInserterAngle, dt * 22f);

            if (leverTransform != null)
            {
                float open = Mathf.Clamp01(-_currentPumpMeters / Mathf.Max(0.001f, pumpStrokeMeters));
                leverTransform.localRotation = Quaternion.Euler(-48f * open, 0f, 0f);
                if (breechTransform != null) breechTransform.localRotation = Quaternion.Euler(-55f * open, 0f, 0f);
            }
            else if (pumpTransform != null)
            {
                // Convert desired world-meter stroke into pump's parent local scale cleanly
                float parentScaleZ = pumpTransform.parent != null ? Mathf.Max(0.001f, pumpTransform.parent.lossyScale.z) : 1f;
                pumpTransform.localPosition = _pumpRestLocalPos + new Vector3(0f, 0f, _currentPumpMeters / parentScaleZ);
            }

            if (inserterTransform != null && leverTransform == null)
            {
                inserterTransform.localRotation = _inserterRestRot * Quaternion.Euler(_currentInserterAngle, 0f, 0f);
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
                fpsArmsAnimator.SetCombatState(trigPull01, _currentPumpMeters, _isAiming);
            }
        }

        private void StopReloadAudio()
        {
            if (leverTransform == null || reloadClip == null || _audioSource.clip != reloadClip) return;
            _audioSource.Stop();
            _audioSource.clip = null;
            _audioSource.pitch = 1f;
        }

        public override void OnDropped(Vector3 dropPosition, Vector3 throwVelocity)
        {
            StopReloadAudio();
            if (_pumpRoutine != null)
            {
                StopCoroutine(_pumpRoutine);
                _pumpRoutine = null;
            }
            CleanupReloadShellVisual();

            _cancelReloadRequested = false;
            _targetReloadPoseWeight = 0f;
            _reloadPoseWeight = 0f;
            _targetPumpMeters = 0f;
            _currentPumpMeters = 0f;
            _targetInserterAngle = 0f;
            _currentInserterAngle = 0f;
            _triggerPullTimer = 0f;
            _microPos = Vector3.zero;
            _microEuler = Vector3.zero;

            if (pumpTransform != null) pumpTransform.localPosition = _pumpRestLocalPos;
            if (leverTransform != null) leverTransform.localRotation = Quaternion.identity;
            if (breechTransform != null) breechTransform.localRotation = Quaternion.identity;
            if (inserterTransform != null) inserterTransform.localRotation = _inserterRestRot;
            if (triggerTransform != null) triggerTransform.localRotation = _triggerRestRot;
            if (fpsArmsAnimator != null) fpsArmsAnimator.ResetToIdleImmediate();

            base.OnDropped(dropPosition, throwVelocity);
        }

        private void CleanupReloadShellVisual()
        {
            if (_activeReloadShellVisual != null)
            {
                Destroy(_activeReloadShellVisual);
                _activeReloadShellVisual = null;
            }
        }

        private static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
