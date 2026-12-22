using System;
using System.Collections;
using Until5AM.Combat;
using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Complete firearm component supporting both world pickup mode and equipped first-person shooting mode.
    /// Features hitscan ballistics, slide blowback, procedural recoil, ADS aiming, tracers, muzzle flash,
    /// impact markers, reload animation, and procedural fallback audio.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class GunWeapon : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string weaponName = "Pistol 9mm";

        [Header("Combat Stats")]
        [SerializeField] protected float damage = 25f;
        [SerializeField] protected float fireRate = 0.18f;
        [SerializeField] protected float maxRange = 120f;
        [SerializeField] protected bool automatic = false;
        [SerializeField] protected float hitImpulse = 8f;
        [SerializeField] protected LayerMask shootMask = ~0;

        [Header("Ammo & Reload")]
        [SerializeField] protected int magazineSize = 12;
        [SerializeField] protected int reserveAmmo = 60;
        [SerializeField] protected bool infiniteReserveAmmo = false;
        [SerializeField] protected float reloadDuration = 1.25f;

        [Header("Model References")]
        [SerializeField] protected Transform muzzlePoint;
        [SerializeField] protected Transform slideTransform;
        [SerializeField] protected GameObject muzzleFlashObject;
        [SerializeField] protected Light muzzleFlashLight;
        [SerializeField] protected GameObject pickupHighlightObject;
        [SerializeField] protected GameObject equippedVisualsObject = null;

        [Header("Chamber Smoke")]
        [SerializeField, Range(0f, 0.5f)] private float chamberSmokeOpacity = 0.15f;
        [SerializeField] private Transform chamberSmokePoint;
        private ChamberSmoke _smoke;

        [Header("Equipped Pose (Local to WeaponHolder)")]
        [SerializeField] private Vector3 hipLocalPosition = new Vector3(0.24f, -0.21f, 0.44f);
        [SerializeField] private Vector3 hipLocalEuler = new Vector3(0f, 0f, 0f);
        [SerializeField] private Vector3 adsLocalPosition = new Vector3(0f, -0.0925f, 0.33f);
        [SerializeField] private Vector3 adsLocalEuler = new Vector3(0f, 0f, 0f);
        [SerializeField] private float adsTransitionSpeed = 12f;

        [Header("Recoil & Animation")]
        [SerializeField] private float recoilKickBack = 0.045f;
        [SerializeField] private float recoilKickUpAngle = 9.5f;
        [SerializeField] private float cameraRecoilPitch = 1.6f;
        [SerializeField] private float slideBlowbackDistance = 0.036f;
        [SerializeField] private float recoilReturnSpeed = 16f;
        [SerializeField] private float swayAmount = 0.014f;
        [SerializeField] private float swaySmooth = 10f;

        [Header("World Pickup Presentation")]
        [SerializeField] private bool hoverWhenPickup = true;
        [SerializeField] private float pickupHoverAmplitude = 0.04f;
        [SerializeField] private float pickupHoverSpeed = 2.2f;
        [SerializeField] private float pickupSpinSpeed = 38f;

        [Header("Optional Custom Audio (Procedural Fallback Used If Null)")]
        [SerializeField] protected bool assignedClipsOnly;
        [SerializeField] protected AudioClip shootClip = null;
        [SerializeField] protected AudioClip dryFireClip = null;
        [SerializeField] protected AudioClip reloadClip = null;
        [SerializeField] protected AudioClip pickupClip = null;

        // Runtime state
        protected int _currentAmmo;
        protected int _currentReserve;
        protected float _nextFireTime;
        protected bool _isEquipped;
        protected bool _isReloading;
        protected bool _isAiming;
        protected float _reloadProgress;

        protected Transform _ownerRoot;
        protected Camera _aimCamera;
        protected AudioSource _audioSource;
        protected Rigidbody _rb;
        protected Collider[] _colliders;

        // Procedural animation offsets
        protected Vector3 _slideRestLocalPos;
        protected Vector3 _currentRecoilPos;
        protected float _currentRecoilPitch;
        protected float _slideOffsetZ;
        protected Vector3 _swayOffset;
        protected Vector3 _pickupAnchorPos;
        protected float _bobTimer;
        protected Coroutine _muzzleFlashRoutine;
        protected Coroutine _reloadRoutine;

        private static Material _sharedTracerMat;
        private static Material _sharedImpactMat;
        private static readonly RaycastHit[] RaycastBuffer = new RaycastHit[16];

        public string WeaponName => weaponName;
        public bool IsEquipped => _isEquipped;
        public bool IsReloading => _isReloading;
        public bool IsAiming => _isAiming;
        public bool IsAutomatic => automatic;
        public int CurrentAmmo => _currentAmmo;
        public int MagazineSize => magazineSize;
        public int ReserveAmmo => _currentReserve;
        public bool InfiniteReserveAmmo => infiniteReserveAmmo;
        public float CameraRecoilPitch => cameraRecoilPitch;

        public event Action<float> OnFired;
        public event Action<bool> OnHitSomething;

        protected virtual void Awake()
        {
            _currentAmmo = magazineSize;
            _currentReserve = reserveAmmo;
            _audioSource = GetComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0.7f;

            _rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);

            AutoWireChildReferences();

            if (slideTransform != null)
            {
                _slideRestLocalPos = slideTransform.localPosition;
            }

            if (muzzleFlashObject != null) muzzleFlashObject.SetActive(false);
            if (muzzleFlashLight != null) muzzleFlashLight.enabled = false;
            if (equippedVisualsObject != null && !_isEquipped) equippedVisualsObject.SetActive(false);

            _pickupAnchorPos = transform.position;
        }

        protected virtual void AutoWireChildReferences()
        {
            if (muzzlePoint == null) muzzlePoint = FindDeepChild(transform, "MuzzlePoint");
            if (slideTransform == null) slideTransform = FindDeepChild(transform, "Slide");
            if (chamberSmokePoint == null) chamberSmokePoint = FindDeepChild(transform, "EjectionPort");
            if (muzzleFlashObject == null)
            {
                Transform mf = FindDeepChild(transform, "MuzzleFlash");
                if (mf != null) muzzleFlashObject = mf.gameObject;
            }
            if (muzzleFlashLight == null)
            {
                Transform ml = FindDeepChild(transform, "MuzzleLight");
                if (ml != null) muzzleFlashLight = ml.GetComponent<Light>();
            }
            if (pickupHighlightObject == null)
            {
                Transform hl = FindDeepChild(transform, "PickupGlow");
                if (hl != null) pickupHighlightObject = hl.gameObject;
            }
            if (equippedVisualsObject == null)
            {
                Transform hands = FindDeepChild(transform, "FPSHands");
                if (hands != null) equippedVisualsObject = hands.gameObject;
            }
        }

        protected static Transform FindDeepChild(Transform parent, string targetName)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name == targetName) return c;
                Transform found = FindDeepChild(c, targetName);
                if (found != null) return found;
            }
            return null;
        }

        private void Update()
        {
            if (!_isEquipped)
            {
                UpdatePickupPresentation();
                return;
            }

            UpdateEquippedAnimation();
        }

        private void UpdatePickupPresentation()
        {
            if (!hoverWhenPickup) return;
            if (_rb != null && !_rb.isKinematic) return;

            float yOffset = Mathf.Sin(Time.time * pickupHoverSpeed) * pickupHoverAmplitude;
            transform.position = _pickupAnchorPos + Vector3.up * yOffset;
            transform.Rotate(Vector3.up, pickupSpinSpeed * Time.deltaTime, Space.World);
        }

        public void SetAiming(bool aiming)
        {
            _isAiming = aiming && _isEquipped && !_isReloading;
        }

        public void UpdateWeaponSwayAndBob(Vector2 lookDelta, float moveSpeedNormalized, bool isGrounded)
        {
            if (!_isEquipped) return;

            float mult = _isAiming ? 0.25f : 1f;
            Vector3 targetSway = new Vector3(
                Mathf.Clamp(-lookDelta.x * 0.0018f, -swayAmount, swayAmount) * mult,
                Mathf.Clamp(-lookDelta.y * 0.0018f, -swayAmount, swayAmount) * mult,
                0f);

            if (isGrounded && moveSpeedNormalized > 0.05f)
            {
                _bobTimer += Time.deltaTime * (7.5f + moveSpeedNormalized * 3.5f);
                float bobAmp = (_isAiming ? 0.002f : 0.0075f) * Mathf.Clamp01(moveSpeedNormalized);
                targetSway.x += Mathf.Cos(_bobTimer * 0.5f) * bobAmp;
                targetSway.y += Mathf.Abs(Mathf.Sin(_bobTimer)) * -bobAmp;
            }
            else
            {
                _bobTimer = 0f;
            }

            _swayOffset = Vector3.Lerp(_swayOffset, targetSway, Time.deltaTime * swaySmooth);
        }

        private void UpdateEquippedAnimation()
        {
            // Recover recoil smoothly
            _currentRecoilPos = Vector3.Lerp(_currentRecoilPos, Vector3.zero, Time.deltaTime * recoilReturnSpeed);
            _currentRecoilPitch = Mathf.Lerp(_currentRecoilPitch, 0f, Time.deltaTime * recoilReturnSpeed);
            _slideOffsetZ = Mathf.Lerp(_slideOffsetZ, 0f, Time.deltaTime * (recoilReturnSpeed * 1.6f));

            if (slideTransform != null)
            {
                slideTransform.localPosition = _slideRestLocalPos + new Vector3(0f, 0f, -_slideOffsetZ);
            }

            Vector3 targetPos = _isAiming ? adsLocalPosition : hipLocalPosition;
            Vector3 targetEuler = _isAiming ? adsLocalEuler : hipLocalEuler;

            // Reload dip & roll pose
            if (_isReloading)
            {
                GetReloadPoseOffset(out Vector3 reloadPosOff, out Vector3 reloadEulerOff);
                targetPos += reloadPosOff;
                targetEuler += reloadEulerOff;
            }

            UpdateCustomWeaponParts();

            Vector3 finalPos = targetPos + _swayOffset + _currentRecoilPos;
            Quaternion finalRot = Quaternion.Euler(targetEuler + new Vector3(-_currentRecoilPitch, 0f, 0f));

            transform.localPosition = Vector3.Lerp(transform.localPosition, finalPos, Time.deltaTime * adsTransitionSpeed);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, finalRot, Time.deltaTime * adsTransitionSpeed);
        }

        protected virtual void GetReloadPoseOffset(out Vector3 posOffset, out Vector3 eulerOffset)
        {
            float dip = Mathf.Sin(_reloadProgress * Mathf.PI);
            posOffset = new Vector3(-0.04f, -0.14f, -0.05f) * dip;
            eulerOffset = new Vector3(28f, -14f, 32f) * dip;
        }

        protected virtual void UpdateCustomWeaponParts() { }

        public virtual bool RequestInterruptReload() => false;

        /// <summary>
        /// Equips this gun into the player's WeaponHolder.
        /// </summary>
        public void OnPickedUp(Transform weaponHolder, Camera aimCamera, Transform ownerRoot, bool silent = false)
        {
            _isEquipped = true;
            _isAiming = false;
            _ownerRoot = ownerRoot;
            _aimCamera = aimCamera;

            if (_rb != null)
            {
                _rb.isKinematic = true;
                _rb.detectCollisions = false;
            }

            if (_colliders != null)
            {
                foreach (Collider col in _colliders)
                {
                    if (col != null) col.enabled = false;
                }
            }

            if (pickupHighlightObject != null)
            {
                pickupHighlightObject.SetActive(false);
            }
            if (equippedVisualsObject != null)
            {
                equippedVisualsObject.SetActive(true);
            }

            transform.SetParent(weaponHolder, false);
            if (silent)
            {
                transform.localPosition = hipLocalPosition;
                transform.localRotation = Quaternion.Euler(hipLocalEuler);
            }
            else
            {
                transform.localPosition = hipLocalPosition + new Vector3(0f, -0.18f, -0.08f);
                transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            }
            transform.localScale = Vector3.one;

            if (_audioSource != null)
            {
                _audioSource.spatialBlend = 0f;
            }
            if (!silent)
            {
                PlayClip(pickupClip != null || assignedClipsOnly ? pickupClip : ProceduralGunAudio.Pickup, 0.75f, 1.0f);
            }
        }

        /// <summary>
        /// Drops this gun back into the world so it can be picked up again.
        /// </summary>
        public virtual void OnDropped(Vector3 dropPosition, Vector3 throwVelocity)
        {
            // Stop all coroutines including nested reload/pump sub-coroutines so destroyed
            // temporary reload bullet/shell visuals are never accessed on subsequent frames.
            StopAllCoroutines();
            _reloadRoutine = null;
            _muzzleFlashRoutine = null;

            _isEquipped = false;
            _isReloading = false;
            _isAiming = false;
            _ownerRoot = null;
            _aimCamera = null;

            if (muzzleFlashObject != null) muzzleFlashObject.SetActive(false);
            if (muzzleFlashLight != null) muzzleFlashLight.enabled = false;
            if (equippedVisualsObject != null) equippedVisualsObject.SetActive(false);

            transform.SetParent(null, true);
            transform.position = dropPosition;
            transform.localScale = Vector3.one;

            foreach (Collider col in _colliders)
            {
                if (col != null) col.enabled = true;
            }

            if (_rb != null)
            {
                _rb.detectCollisions = true;
                _rb.isKinematic = false;
#if UNITY_6000_0_OR_NEWER
                _rb.linearVelocity = throwVelocity;
#else
                _rb.velocity = throwVelocity;
#endif
                _rb.angularVelocity = new Vector3(1.5f, 2.2f, 0.8f);
            }

            if (pickupHighlightObject != null)
            {
                pickupHighlightObject.SetActive(true);
            }

            _pickupAnchorPos = dropPosition;
            _audioSource.spatialBlend = 0.75f;
        }

        /// <summary>
        /// Attempts to fire a round. Returns true if a shot was fired.
        /// </summary>
        public bool TryShoot()
        {
            if (!_isEquipped || _isReloading) return false;
            if (Time.time < _nextFireTime) return false;

            if (_currentAmmo <= 0)
            {
                _nextFireTime = Time.time + 0.28f;
                PlayClip(dryFireClip, 0.90f, 1.0f);
                OnDryFire();
                return false;
            }

            _nextFireTime = Time.time + fireRate;
            _currentAmmo--;

            FireShot();
            TriggerShootEffects();

            OnFired?.Invoke(_isAiming ? cameraRecoilPitch * 0.65f : cameraRecoilPitch);
            return true;
        }

        protected virtual void FireShot()
        {
            FireHitscanShot();
        }

        protected virtual void OnDryFire() { }

        protected virtual AudioClip GetShootSound()
        {
            return shootClip != null || assignedClipsOnly ? shootClip : ProceduralGunAudio.Gunshot;
        }

        protected void InvokeHitSomething(bool hitDamageable)
        {
            OnHitSomething?.Invoke(hitDamageable);
        }

        public bool CanReload()
        {
            if (!_isEquipped || _isReloading) return false;
            if (_currentAmmo >= magazineSize) return false;
            return infiniteReserveAmmo || _currentReserve > 0;
        }

        /// <summary>
        /// Adds bonus reserve ammo (e.g. from defeating a Ghost) and plays a subtle pickup cue.
        /// </summary>
        public int AddReserveAmmo(int amount)
        {
            if (amount <= 0) return 0;
            _currentReserve += amount;
            PlayClip(pickupClip != null || assignedClipsOnly ? pickupClip : ProceduralGunAudio.Pickup, 0.72f, 1.08f);
            return amount;
        }

        public void StartReload()
        {
            if (!CanReload()) return;
            _isAiming = false;
            _reloadRoutine = StartCoroutine(ReloadRoutine());
        }

        protected virtual IEnumerator ReloadRoutine()
        {
            _isReloading = true;
            _reloadProgress = 0f;
            PlayClip(reloadClip != null || assignedClipsOnly ? reloadClip : ProceduralGunAudio.Reload, 0.8f, 1.0f);

            float elapsed = 0f;
            while (elapsed < reloadDuration)
            {
                elapsed += Time.deltaTime;
                _reloadProgress = Mathf.Clamp01(elapsed / reloadDuration);
                yield return null;
            }

            int needed = magazineSize - _currentAmmo;
            if (infiniteReserveAmmo)
            {
                _currentAmmo = magazineSize;
            }
            else
            {
                int loaded = Mathf.Min(needed, _currentReserve);
                _currentAmmo += loaded;
                _currentReserve -= loaded;
            }

            _isReloading = false;
            _reloadProgress = 0f;
            _reloadRoutine = null;
        }

        private void FireHitscanShot()
        {
            Vector3 rayOrigin = _aimCamera != null ? _aimCamera.transform.position : (muzzlePoint != null ? muzzlePoint.position : transform.position);
            Vector3 rayDir = _aimCamera != null ? _aimCamera.transform.forward : transform.forward;
            Vector3 tracerStart = muzzlePoint != null ? muzzlePoint.position : rayOrigin + rayDir * 0.35f;

            Ray ray = new Ray(rayOrigin, rayDir);
            int hitCount = Physics.RaycastNonAlloc(ray, RaycastBuffer, maxRange, shootMask, QueryTriggerInteraction.Ignore);

            bool foundHit = false;
            RaycastHit closestHit = default;
            float closestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = RaycastBuffer[i];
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

            Vector3 tracerEnd = foundHit ? closestHit.point : rayOrigin + rayDir * maxRange;
            SpawnBulletTracer(tracerStart, tracerEnd);

            if (foundHit)
            {
                bool hitDamageable = false;
                IDamageable damageable = closestHit.collider.GetComponentInParent<IDamageable>();
                if (damageable != null && damageable.IsAlive)
                {
                    damageable.TakeDamage(damage, closestHit.point, closestHit.normal, rayDir);
                    hitDamageable = true;
                }

                Rigidbody hitRb = closestHit.rigidbody;
                if (hitRb != null && !hitRb.isKinematic)
                {
                    hitRb.AddForceAtPosition(rayDir * hitImpulse, closestHit.point, ForceMode.Impulse);
                }

                SpawnImpactMarker(closestHit.point, closestHit.normal, hitDamageable);
                OnHitSomething?.Invoke(hitDamageable);
            }
        }

        protected virtual Vector3 ChamberVent => transform.TransformPoint(.016f, .067f, .015f);

        private void OnDestroy() => _smoke?.Dispose();

        private void TriggerShootEffects()
        {
            // Recoil & slide blowback
            float adsScale = _isAiming ? 0.55f : 1.0f;
            _currentRecoilPos += new Vector3(
                UnityEngine.Random.Range(-0.004f, 0.004f) * adsScale,
                0.006f * adsScale,
                -recoilKickBack * adsScale);
            _currentRecoilPitch = Mathf.Min(_currentRecoilPitch + recoilKickUpAngle * adsScale, 24f);
            _slideOffsetZ = slideBlowbackDistance;

            // Sound
            PlayClip(GetShootSound(), 0.92f, UnityEngine.Random.Range(0.95f, 1.06f));

            // Muzzle flash
            if (_muzzleFlashRoutine != null) StopCoroutine(_muzzleFlashRoutine);
            _muzzleFlashRoutine = StartCoroutine(MuzzleFlashRoutine());

            if (chamberSmokeOpacity > 0f)
            {
                _smoke ??= new ChamberSmoke(transform);
                Vector3 vent = chamberSmokePoint != null ? chamberSmokePoint.position : ChamberVent;
                _smoke.Emit(vent, transform.right, chamberSmokeOpacity * (_isAiming ? .55f : 1f));
            }
        }

        private IEnumerator MuzzleFlashRoutine()
        {
            if (muzzleFlashObject != null)
            {
                muzzleFlashObject.SetActive(true);
                muzzleFlashObject.transform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                float s = UnityEngine.Random.Range(0.85f, 1.25f);
                muzzleFlashObject.transform.localScale = Vector3.one * s;
            }
            if (muzzleFlashLight != null)
            {
                muzzleFlashLight.enabled = true;
            }

            yield return new WaitForSeconds(0.045f);

            if (muzzleFlashObject != null) muzzleFlashObject.SetActive(false);
            if (muzzleFlashLight != null) muzzleFlashLight.enabled = false;
            _muzzleFlashRoutine = null;
        }

        protected void PlayClip(AudioClip clip, float volume, float pitch)
        {
            if (_audioSource == null || _audioSource.mute || clip == null) return;
            _audioSource.pitch = pitch;
            _audioSource.PlayOneShot(clip, volume);
        }

        private void SpawnBulletTracer(Vector3 start, Vector3 end)
        {
            GameObject tracerObj = new GameObject("BulletTracer");
            LineRenderer lr = tracerObj.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = 0.012f;
            lr.endWidth = 0.004f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = GetSharedTracerMaterial();
            lr.startColor = new Color(1f, 0.92f, 0.55f, 0.95f);
            lr.endColor = new Color(1f, 0.55f, 0.15f, 0.0f);

            Destroy(tracerObj, 0.055f);
        }

        protected void SpawnImpactMarker(Vector3 point, Vector3 normal, bool isTargetHit)
        {
            GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mark.name = "BulletImpact";
            Collider col = mark.GetComponent<Collider>();
            if (col != null) Destroy(col);

            mark.transform.position = point + normal * 0.008f;
            mark.transform.localScale = isTargetHit ? Vector3.one * 0.065f : Vector3.one * 0.045f;

            Renderer r = mark.GetComponent<Renderer>();
            r.sharedMaterial = GetSharedImpactMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var prop = new MaterialPropertyBlock();
            Color c = isTargetHit ? new Color(1f, 0.35f, 0.12f) : new Color(1f, 0.82f, 0.35f);
            prop.SetColor("_BaseColor", c);
            prop.SetColor("_Color", c);
            r.SetPropertyBlock(prop);

            Destroy(mark, 0.22f);
        }

        protected static Material GetSharedTracerMaterial()
        {
            if (_sharedTracerMat != null) return _sharedTracerMat;
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            _sharedTracerMat = new Material(s);
            _sharedTracerMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.45f, 1f));
            _sharedTracerMat.color = new Color(1f, 0.88f, 0.45f, 1f);
            return _sharedTracerMat;
        }

        private static Material GetSharedImpactMaterial()
        {
            if (_sharedImpactMat != null) return _sharedImpactMat;
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            _sharedImpactMat = new Material(s);
            _sharedImpactMat.SetColor("_BaseColor", new Color(1f, 0.8f, 0.3f, 1f));
            return _sharedImpactMat;
        }
    }
}
