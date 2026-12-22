using System.Collections.Generic;
using UnityEngine;

namespace Until5AM.World
{
    /// <summary>
    /// Interactive consumable health drink (configured automatically on "40D (1)").
    /// Press [E] when looking at or standing near the bottle to play a full first-person
    /// uncapping and drinking animation that restores player health.
    /// </summary>
    [DisallowMultipleComponent]
    public class HealthDrinkItem : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string itemName = "40D";

        [Header("Healing Settings")]
        [SerializeField, Min(1f)] private float healAmount = 40f;
        [SerializeField] private bool allowDrinkAtFullHealth = true;
        [SerializeField] private bool destroyAfterDrink = true;

        [Header("First-Person Drink Animation")]
        [SerializeField, Range(1.2f, 4.5f)] private float drinkDuration = 2.35f;
        [SerializeField, Range(0.35f, 0.85f)] private float healTriggerNormalizedTime = 0.62f;
        [Tooltip("Target visual bottle height (in meters) while held in first-person view.")]
        [SerializeField, Range(0.14f, 0.34f)] private float targetHeldHeightMeters = 0.22f;
        [Tooltip("Extra local Y-axis spin (degrees) while held so the front label/handprint faces nicely.")]
        [SerializeField] private float heldBottleYawOffset = 20f;

        [Header("Audio (Optional Custom Clips — Procedural Fallback Used If Null)")]
        [SerializeField] private AudioClip uncapClip = null;
        [SerializeField] private AudioClip gulpClip = null;
        [SerializeField] private AudioClip healFinishClip = null;
        [SerializeField, Range(0f, 1.5f)] private float audioVolume = 0.85f;

        private bool _isBeingDrunk;
        private bool _isConsumed;
        private AudioSource _audioSource;
        private Rigidbody _rb;
        private Collider[] _colliders;

        // Cached rest transform in case destroyAfterDrink is false or drink is interrupted by death
        private Transform _originalParent;
        private Vector3 _originalLocalPos;
        private Quaternion _originalLocalRot;
        private Vector3 _originalLocalScale;

        // Cached procedural audio clips
        private static AudioClip _proceduralUncapClip;
        private static AudioClip _proceduralGulpClip;
        private static AudioClip _proceduralHealChimeClip;

        // Shared inactive template cloned from 40D (1) so ghosts can still drop 40D even after the original is consumed
        private static GameObject _sharedDropTemplate;
        private static bool _isCreatingTemplate;
        private static readonly List<HealthDrinkItem> ActiveDroppedDrinks = new List<HealthDrinkItem>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnPlay()
        {
            _sharedDropTemplate = null;
            _isCreatingTemplate = false;
            ActiveDroppedDrinks.Clear();
        }

        public string ItemName => string.IsNullOrWhiteSpace(itemName) ? gameObject.name : itemName;
        public float HealAmount => healAmount;
        public bool AllowDrinkAtFullHealth => allowDrinkAtFullHealth;
        public bool DestroyAfterDrink => destroyAfterDrink;
        public float DrinkDuration => drinkDuration;
        public float HealTriggerNormalizedTime => healTriggerNormalizedTime;
        public float TargetHeldHeightMeters => targetHeldHeightMeters;
        public float HeldBottleYawOffset => heldBottleYawOffset;
        public bool IsBeingDrunk => _isBeingDrunk;
        public bool IsConsumed => _isConsumed;
        public bool CanBeInteracted => !_isBeingDrunk && !_isConsumed && gameObject.activeInHierarchy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureDefault40DBottleConfiguredAtRuntime()
        {
            EnsureDefault40DInActiveScene();
        }

        public static void ResetForSceneReload()
        {
            _sharedDropTemplate = null;
            _isCreatingTemplate = false;
            ActiveDroppedDrinks.Clear();
        }

        public static void EnsureDefault40DInActiveScene()
        {
            GameObject bottle = GameObject.Find("40D (1)");
            if (bottle == null) return;

            HealthDrinkItem drink = bottle.GetComponent<HealthDrinkItem>();
            if (drink == null)
            {
                drink = bottle.AddComponent<HealthDrinkItem>();
            }
            drink.EnsureColliderFitted();
            drink.CaptureDropTemplateIfNeeded();
        }

        private void Awake()
        {
            if (_isCreatingTemplate) return;

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
            }
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;

            _rb = GetComponent<Rigidbody>();
            EnsureColliderFitted();
            _colliders = GetComponentsInChildren<Collider>(true);

            CaptureDropTemplateIfNeeded();
        }

        private void CaptureDropTemplateIfNeeded()
        {
            if (_sharedDropTemplate != null || _isCreatingTemplate) return;

            _isCreatingTemplate = true;
            try
            {
                Vector3 worldScale = transform.lossyScale;
                Quaternion worldRot = transform.rotation;

                GameObject clone = Instantiate(gameObject);
                clone.name = "40D_DropTemplate";
                clone.transform.SetParent(null, false);
                clone.transform.position = Vector3.zero;
                clone.transform.rotation = worldRot;
                clone.transform.localScale = worldScale;
                clone.hideFlags = HideFlags.HideInHierarchy;
                clone.SetActive(false);

                _sharedDropTemplate = clone;
            }
            finally
            {
                _isCreatingTemplate = false;
            }
        }

        /// <summary>
        /// Spawns a silent, ready-to-drink 40D (1) bottle cleanly on the ground/floor at dropOrigin.
        /// Works even if the original scene 40D (1) bottle has already been consumed.
        /// </summary>
        public static HealthDrinkItem SpawnSilentDrop(
            Vector3 dropOrigin,
            Transform ignoreRoot = null,
            GameObject customPrefab = null,
            int maxWorldDrops = 6)
        {
            // Clean up any consumed/destroyed entries from tracking list
            for (int i = ActiveDroppedDrinks.Count - 1; i >= 0; i--)
            {
                if (ActiveDroppedDrinks[i] == null || ActiveDroppedDrinks[i].IsConsumed)
                {
                    ActiveDroppedDrinks.RemoveAt(i);
                }
            }

            if (maxWorldDrops > 0 && ActiveDroppedDrinks.Count >= maxWorldDrops)
            {
                return null;
            }

            GameObject sourceTemplate = customPrefab != null ? customPrefab : _sharedDropTemplate;
            if (sourceTemplate == null)
            {
                // Fallback: capture from any existing scene bottle if not yet cached
                HealthDrinkItem existing = FindAnyObjectByType<HealthDrinkItem>();
                if (existing != null)
                {
                    existing.CaptureDropTemplateIfNeeded();
                    sourceTemplate = _sharedDropTemplate;
                }
                else
                {
                    GameObject bottleObj = GameObject.Find("40D (1)");
                    if (bottleObj != null)
                    {
                        HealthDrinkItem added = bottleObj.GetComponent<HealthDrinkItem>() ?? bottleObj.AddComponent<HealthDrinkItem>();
                        added.CaptureDropTemplateIfNeeded();
                        sourceTemplate = _sharedDropTemplate;
                    }
                }
            }

            if (sourceTemplate == null) return null;

            GameObject spawned = Instantiate(sourceTemplate);
            spawned.name = "40D (1)";
            spawned.hideFlags = HideFlags.None;
            spawned.transform.SetParent(null, false);

            // Preserve upright orientation with slight random Y spin
            Quaternion baseRot = sourceTemplate.transform.rotation;
            spawned.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * baseRot;
            spawned.transform.position = dropOrigin + Vector3.up * 0.25f;
            spawned.SetActive(true);

            HealthDrinkItem drink = spawned.GetComponent<HealthDrinkItem>();
            if (drink == null)
            {
                drink = spawned.AddComponent<HealthDrinkItem>();
            }
            drink.ResetAsFreshWorldDrop();
            drink.SnapBottomToSurface(dropOrigin, ignoreRoot);

            ActiveDroppedDrinks.Add(drink);
            return drink;
        }

        private void ResetAsFreshWorldDrop()
        {
            _isBeingDrunk = false;
            _isConsumed = false;

            if (_rb != null)
            {
                _rb.isKinematic = true;
                _rb.detectCollisions = true;
            }

            EnsureColliderFitted();
            _colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null) _colliders[i].enabled = true;
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].enabled = true;
                    renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }
        }

        private void SnapBottomToSurface(Vector3 originPos, Transform ignoreRoot)
        {
            float surfaceY = originPos.y;
            Vector3 rayStart = originPos + Vector3.up * 1.15f;
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 6.0f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (h.normal.y < 0.55f) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    surfaceY = h.point.y;
                }
            }

            // Compute exact bottom of visual bottle so it rests cleanly on the ground/floor
            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            float bottomOffset = 0f;
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++)
                {
                    if (rends[i] != null) b.Encapsulate(rends[i].bounds);
                }
                bottomOffset = transform.position.y - b.min.y;
            }

            transform.position = new Vector3(originPos.x, surfaceY + bottomOffset + 0.005f, originPos.z);
        }

        /// <summary>
        /// Ensures the bottle has a properly fitted BoxCollider so crosshair raycast and
        /// proximity pickup checks always hit it reliably.
        /// </summary>
        public void EnsureColliderFitted()
        {
            Collider existing = GetComponentInChildren<Collider>(true);
            if (existing != null) return;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                BoxCollider fallback = gameObject.AddComponent<BoxCollider>();
                fallback.size = Vector3.one * 0.25f;
                return;
            }

            // Compute tight local-space bounds across all child MeshFilters/Renderers
            bool hasBounds = false;
            Vector3 min = Vector3.zero;
            Vector3 max = Vector3.zero;

            Matrix4x4 rootWorldToLocal = transform.worldToLocalMatrix;
            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;

                Bounds meshBounds = mf.sharedMesh.bounds;
                Matrix4x4 toRoot = rootWorldToLocal * mf.transform.localToWorldMatrix;
                EncapsulateTransformedBounds(meshBounds, toRoot, ref hasBounds, ref min, ref max);
            }

            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            if (hasBounds)
            {
                Vector3 size = max - min;
                // Ensure a reasonable minimum thickness for easy raycast targeting
                size.x = Mathf.Max(size.x, 0.05f);
                size.y = Mathf.Max(size.y, 0.08f);
                size.z = Mathf.Max(size.z, 0.05f);
                box.center = (min + max) * 0.5f;
                box.size = size;
            }
            else
            {
                box.size = Vector3.one * 0.25f;
            }
        }

        /// <summary>
        /// Computes the bottle's unscaled bounds in this GameObject's local space (bottom, top, height, radius).
        /// Works regardless of the FBX import scale or scene transform scale.
        /// </summary>
        public void GetLocalMeshBounds(out Vector3 localCenter, out Vector3 localSize)
        {
            bool hasBounds = false;
            Vector3 min = Vector3.zero;
            Vector3 max = Vector3.zero;

            Matrix4x4 rootWorldToLocal = transform.worldToLocalMatrix;
            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;

                Bounds b = mf.sharedMesh.bounds;
                Matrix4x4 toRoot = rootWorldToLocal * mf.transform.localToWorldMatrix;
                EncapsulateTransformedBounds(b, toRoot, ref hasBounds, ref min, ref max);
            }

            if (!hasBounds)
            {
                localCenter = new Vector3(0f, 0.11f, 0f);
                localSize = new Vector3(0.07f, 0.22f, 0.07f);
                return;
            }

            localCenter = (min + max) * 0.5f;
            localSize = max - min;
        }

        public void BeginDrinkCapture()
        {
            _isBeingDrunk = true;

            _originalParent = transform.parent;
            _originalLocalPos = transform.localPosition;
            _originalLocalRot = transform.localRotation;
            _originalLocalScale = transform.localScale;

            if (_rb != null)
            {
                _rb.isKinematic = true;
                _rb.detectCollisions = false;
            }

            _colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null) _colliders[i].enabled = false;
            }

            // Disable shadows while right next to the FPS camera so it never casts artifacts onto the face
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        public void PlayUncapSound()
        {
            AudioClip clip = uncapClip != null ? uncapClip : GetProceduralUncapClip();
            Play2DClip(clip, audioVolume * 0.90f, Random.Range(0.96f, 1.05f));
        }

        public void PlayGulpSound(int gulpIndex)
        {
            AudioClip clip = gulpClip != null ? gulpClip : GetProceduralGulpClip();
            float pitch = 0.94f + gulpIndex * 0.055f + Random.Range(-0.02f, 0.02f);
            Play2DClip(clip, audioVolume, pitch);
        }

        public void PlayHealFinishSound()
        {
            AudioClip clip = healFinishClip != null ? healFinishClip : GetProceduralHealChimeClip();
            Play2DClip(clip, audioVolume * 0.72f, 1.0f);
        }

        public void CompleteDrink()
        {
            _isBeingDrunk = false;

            if (destroyAfterDrink)
            {
                _isConsumed = true;
                transform.SetParent(null, true);
                gameObject.SetActive(false);
                Destroy(gameObject, 0.5f);
            }
            else
            {
                RestoreToWorld();
            }
        }

        public void CancelDrinkAndRestore()
        {
            _isBeingDrunk = false;
            RestoreToWorld();
        }

        private void RestoreToWorld()
        {
            transform.SetParent(_originalParent, false);
            transform.localPosition = _originalLocalPos;
            transform.localRotation = _originalLocalRot;
            transform.localScale = _originalLocalScale;

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null) _colliders[i].enabled = true;
                }
            }

            if (_rb != null)
            {
                _rb.detectCollisions = true;
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }
        }

        private void Play2DClip(AudioClip clip, float volume, float pitch)
        {
            if (clip == null) return;

            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.spatialBlend = 0f;
            }

            _audioSource.spatialBlend = 0f;
            _audioSource.pitch = pitch;
            _audioSource.PlayOneShot(clip, volume);
        }

        private static void EncapsulateTransformedBounds(
            Bounds localBounds,
            Matrix4x4 matrix,
            ref bool hasBounds,
            ref Vector3 min,
            ref Vector3 max)
        {
            Vector3 c = localBounds.center;
            Vector3 e = localBounds.extents;

            for (int ix = -1; ix <= 1; ix += 2)
            {
                for (int iy = -1; iy <= 1; iy += 2)
                {
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        Vector3 corner = new Vector3(c.x + e.x * ix, c.y + e.y * iy, c.z + e.z * iz);
                        Vector3 p = matrix.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            min = p;
                            max = p;
                            hasBounds = true;
                        }
                        else
                        {
                            min = Vector3.Min(min, p);
                            max = Vector3.Max(max, p);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Crisp twist-off cap + subtle glass bottle clink & cork pop.
        /// </summary>
        private static AudioClip GetProceduralUncapClip()
        {
            if (_proceduralUncapClip != null) return _proceduralUncapClip;

            const int sampleRate = 44100;
            const float duration = 0.30f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(4040);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float s = 0f;

                // Brief metallic/plastic cap twist friction (0.00 - 0.14s)
                if (t < 0.15f)
                {
                    float twistEnv = Mathf.Sin(Mathf.Clamp01(t / 0.15f) * Mathf.PI) * 0.25f;
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    float creak = Mathf.Sin(2f * Mathf.PI * (680f + t * 900f) * t) * 0.18f;
                    s += (noise * 0.35f + creak) * twistEnv;
                }

                // Hollow cork/cap pop at 0.16s (upward pitch sweep 240Hz -> 780Hz)
                if (t >= 0.15f)
                {
                    float lt = t - 0.15f;
                    float popEnv = Mathf.Exp(-lt * 42f);
                    float popFreq = Mathf.Lerp(260f, 820f, Mathf.Clamp01(lt / 0.045f));
                    float pop = Mathf.Sin(2f * Mathf.PI * popFreq * lt) * popEnv * 0.85f;
                    // Delicate glass bottle resonance ring
                    float glass = (Mathf.Sin(2f * Mathf.PI * 1920f * lt) * 0.14f
                                 + Mathf.Sin(2f * Mathf.PI * 2840f * lt) * 0.08f) * Mathf.Exp(-lt * 22f);
                    s += pop + glass;
                }

                data[i] = Mathf.Clamp(s, -1f, 1f);
            }

            _proceduralUncapClip = AudioClip.Create("Procedural_40D_Uncap", count, 1, sampleRate, false);
            _proceduralUncapClip.SetData(data, 0);
            return _proceduralUncapClip;
        }

        /// <summary>
        /// Organic single liquid gulp / swallow bubble tone.
        /// </summary>
        private static AudioClip GetProceduralGulpClip()
        {
            if (_proceduralGulpClip != null) return _proceduralGulpClip;

            const int sampleRate = 44100;
            const float duration = 0.28f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(4099);

            float lowPass = 0f;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;

                // Soft liquid bubble frequency glide (dip then upward bubble bloop)
                float freq = u < 0.45f
                    ? Mathf.Lerp(210f, 135f, u / 0.45f)
                    : Mathf.Lerp(135f, 340f, (u - 0.45f) / 0.55f);

                phase += (2f * Mathf.PI * freq) / sampleRate;
                float env = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI) * Mathf.Exp(-t * 4.5f);
                float glug = Mathf.Sin(phase) * 0.65f + Mathf.Sin(phase * 2.02f) * 0.22f;

                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowPass = Mathf.Lerp(lowPass, noise, 0.08f);
                float liquid = lowPass * 0.45f * Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);

                data[i] = Mathf.Clamp((glug + liquid) * env * 1.15f, -1f, 1f);
            }

            _proceduralGulpClip = AudioClip.Create("Procedural_40D_Gulp", count, 1, sampleRate, false);
            _proceduralGulpClip.SetData(data, 0);
            return _proceduralGulpClip;
        }

        /// <summary>
        /// Warm subtle exhale + soft restorative chime when health is restored.
        /// </summary>
        private static AudioClip GetProceduralHealChimeClip()
        {
            if (_proceduralHealChimeClip != null) return _proceduralHealChimeClip;

            const int sampleRate = 44100;
            const float duration = 0.55f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float attack = Mathf.Clamp01(t / 0.04f);
                float env = attack * Mathf.Exp(-t * 5.2f);
                float chord = Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.34f  // C5
                            + Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.28f  // E5
                            + Mathf.Sin(2f * Mathf.PI * 783.99f * t) * 0.22f; // G5
                data[i] = Mathf.Clamp(chord * env, -1f, 1f);
            }

            _proceduralHealChimeClip = AudioClip.Create("Procedural_40D_HealChime", count, 1, sampleRate, false);
            _proceduralHealChimeClip.SetData(data, 0);
            return _proceduralHealChimeClip;
        }
    }
}
