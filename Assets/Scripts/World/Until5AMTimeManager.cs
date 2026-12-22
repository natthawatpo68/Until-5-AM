using static Until5AM.UI.HudInk;
using System;
using Until5AM.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Until5AM.World
{
    /// <summary>
    /// Core "Until 5 AM" survival clock and Night-to-Sunrise lighting controller.
    /// - Runs from 12:00 AM (Midnight) to 5:00 AM over `nightDurationSeconds` (default: 300s = 5 minutes).
    /// - Smoothly raises a golden morning sun &amp; glowing sun disc at 5:00 AM, brightening the entire map.
    /// - Broadcasts OnDawnReached / sets IsDawnReached = true so all Ghosts vanish and stop respawning.
    /// - Auto-bootstraps into playable scenes if not manually placed in the Hierarchy.
    /// </summary>
    public class Until5AMTimeManager : MonoBehaviour
    {
        [Header("Time Settings (12:00 AM -> 5:00 AM)")]
        [SerializeField, Min(5f)] private float nightDurationSeconds = 300f;
        [SerializeField] private float startHour = 0f;
        [SerializeField] private float dawnHour = 5f;
        [SerializeField, Range(0.5f, 15f)] private float sunriseClimbDuration = 6.5f;
        [SerializeField] private bool resetNightOnPlayerRespawn = true;

        [Header("Scene Light References (Auto-Detected If Empty)")]
        [SerializeField] private Light moonLight;
        [SerializeField] private Light sunLight;

        [Header("Sunrise Appearance")]
        [SerializeField] private float sunAzimuthYaw = -38f;
        [SerializeField] private float sunFinalElevation = 26f;
        [SerializeField] private float morningSunIntensity = 1.95f;
        [SerializeField] private bool showClockHUD = true;

        public static Until5AMTimeManager Instance { get; private set; }
        public static bool IsDawnReached => Instance != null && Instance._dawnReached;
        public static bool CanGhostsSpawn => !IsDawnReached;

        public static event Action OnDawnReached;
        public static event Action OnNightReset;

        private float _elapsedNightSeconds;
        private bool _dawnReached;
        private float _postDawnSeconds;
        private float _bannerTimer;
        private AudioSource _nightAmbience;
        private float _nightVolume;

        // Cached initial night lighting so we blend cleanly from whatever the scene starts with
        private bool _capturedNightLighting;
        private Color _nightMoonColor = new Color(0.55f, 0.68f, 0.95f);
        private float _nightMoonIntensity = 0.42f;
        private Color _nightAmbientSky = new Color(0.07f, 0.10f, 0.18f);
        private Color _nightAmbientEquator = new Color(0.05f, 0.07f, 0.11f);
        private Color _nightAmbientGround = new Color(0.02f, 0.03f, 0.03f);
        private Color _nightFogColor = new Color(0.03f, 0.05f, 0.09f);
        private float _nightFogDensity = 0.024f;
        private float _nightReflectionIntensity = 0.08f;
        private Color _nightCameraBg = new Color(0.02f, 0.04f, 0.08f);

        // Morning bright daylight targets
        private static readonly Color DawnSunHorizonColor = new Color(1.00f, 0.56f, 0.26f);
        private static readonly Color MorningSunColor = new Color(1.00f, 0.92f, 0.76f);
        private static readonly Color MorningAmbientSky = new Color(0.54f, 0.70f, 0.90f);
        private static readonly Color MorningAmbientEquator = new Color(0.48f, 0.48f, 0.42f);
        private static readonly Color MorningAmbientGround = new Color(0.22f, 0.20f, 0.15f);
        private static readonly Color TwilightFogColor = new Color(0.32f, 0.24f, 0.30f);
        private static readonly Color MorningFogColor = new Color(0.76f, 0.74f, 0.66f);
        private static readonly Color TwilightSkyBg = new Color(0.18f, 0.16f, 0.30f);
        private static readonly Color SunriseSkyBg = new Color(0.88f, 0.62f, 0.44f);
        private static readonly Color MorningSkyBg = new Color(0.52f, 0.74f, 0.94f);

        // Visual glowing 3D Sun Disc in the sky
        private GameObject _sunDiscObj;
        private Renderer _sunDiscRenderer;
        private Material _sunDiscMat;
        private PlayerHealth _playerHealth;

        private Texture2D _ink;

        public float NightProgress01 => Mathf.Clamp01(_elapsedNightSeconds / Mathf.Max(1f, nightDurationSeconds));
        public float CurrentHour => Mathf.Lerp(startHour, dawnHour, NightProgress01);
        public string FormattedTime => FormatClock(CurrentHour);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrapIfNeeded()
        {
            EnsureExistsInActiveScene();
        }

        public static void EnsureExistsInActiveScene()
        {
            if (Instance != null || FindAnyObjectByType<Until5AMTimeManager>() != null)
                return;

            // Only auto-create on playable game maps (has PlayerHealth or Moonlight_Directional)
            bool hasGameplayScene = FindAnyObjectByType<PlayerHealth>() != null || GameObject.Find("Moonlight_Directional") != null;
            if (!hasGameplayScene) return;

            GameObject go = new GameObject("Until5AM_TimeManager");
            go.AddComponent<Until5AMTimeManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            SetupLightsAndSunVisual();
            CaptureNightLightingBaseline();
            HookPlayerRespawn();
            ApplyLightingForProgress(0f, 0f);

            if (gameObject.scene.name == "ThaiHouseMap")
            {
                var prefab = Resources.Load<GameObject>("NightAmbience");
                if (prefab != null && prefab.TryGetComponent(out AudioSource source) && source.clip != null)
                {
                    _nightAmbience = Instantiate(source, transform);
                    _nightVolume = _nightAmbience.volume;
                    _nightAmbience.Play();
                }
                else Debug.LogWarning("NightAmbience prefab or audio clip is missing.", this);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_playerHealth != null) _playerHealth.OnRespawned -= HandlePlayerRespawned;
            if (_ink != null) Destroy(_ink);
            if (_sunDiscMat != null) Destroy(_sunDiscMat);
        }

        private void Update()
        {
            if (_playerHealth == null)
            {
                HookPlayerRespawn();
            }

            // Pause clock only while the player is dead (before dawn)
            bool playerDead = _playerHealth != null && _playerHealth.IsDead;

            if (!_dawnReached)
            {
                if (!playerDead)
                {
                    _elapsedNightSeconds += Time.deltaTime;
                    if (_elapsedNightSeconds >= nightDurationSeconds)
                    {
                        _elapsedNightSeconds = nightDurationSeconds;
                        TriggerDawn();
                    }
                }
            }
            else
            {
                _postDawnSeconds += Time.deltaTime;
                if (_bannerTimer > 0f)
                {
                    _bannerTimer = Mathf.Max(0f, _bannerTimer - Time.deltaTime);
                }
            }

            // Pre-dawn twilight gently starts at ~82% of the night (around 4:06 AM),
            // then rapidly brightens into full sunrise once 5:00 AM hits!
            float preDawn = Mathf.InverseLerp(0.80f, 1.0f, NightProgress01) * 0.25f;
            float postDawn = _dawnReached
                ? Mathf.Clamp01(_postDawnSeconds / Mathf.Max(0.5f, sunriseClimbDuration))
                : 0f;
            float smoothPostDawn = postDawn * postDawn * (3f - 2f * postDawn);
            float dawnBlend = Mathf.Clamp01(preDawn + smoothPostDawn * 0.75f);

            if (_nightAmbience != null && _dawnReached)
            {
                _nightAmbience.volume = _nightVolume * (1f - smoothPostDawn);
                if (postDawn >= 1f && _nightAmbience.isPlaying) _nightAmbience.Stop();
            }

            ApplyLightingForProgress(dawnBlend, smoothPostDawn);
            UpdateSunDiscPosition(dawnBlend, smoothPostDawn);
        }

        /// <summary>
        /// Resets the clock back to 12:00 AM and restores dark night lighting.
        /// </summary>
        public void ResetToMidnight()
        {
            _elapsedNightSeconds = 0f;
            _dawnReached = false;
            _postDawnSeconds = 0f;
            _bannerTimer = 0f;

            if (_nightAmbience != null)
            {
                _nightAmbience.volume = _nightVolume;
                if (!_nightAmbience.isPlaying) _nightAmbience.Play();
            }

            ApplyLightingForProgress(0f, 0f);
            UpdateSunDiscPosition(0f, 0f);
            OnNightReset?.Invoke();
        }

        private void TriggerDawn()
        {
            if (_dawnReached) return;
            _dawnReached = true;
            _postDawnSeconds = 0f;
            _bannerTimer = 7.5f;

            OnDawnReached?.Invoke();
            Debug.Log("[Until 5 AM] 05:00 AM reached! The sun is rising and ghosts can no longer spawn.");
        }

        private void HandlePlayerRespawned()
        {
            if (resetNightOnPlayerRespawn && !_dawnReached)
            {
                ResetToMidnight();
            }
        }

        private void HookPlayerRespawn()
        {
            if (_playerHealth != null) return;
            _playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (_playerHealth != null)
            {
                _playerHealth.OnRespawned -= HandlePlayerRespawned;
                _playerHealth.OnRespawned += HandlePlayerRespawned;
            }
        }

        private void SetupLightsAndSunVisual()
        {
            if (moonLight == null)
            {
                GameObject moonObj = GameObject.Find("Moonlight_Directional");
                if (moonObj != null) moonLight = moonObj.GetComponent<Light>();
            }
            if (moonLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional && lights[i] != sunLight)
                    {
                        moonLight = lights[i];
                        break;
                    }
                }
            }

            if (sunLight == null)
            {
                GameObject existingSun = GameObject.Find("Sunrise_Directional");
                if (existingSun != null) sunLight = existingSun.GetComponent<Light>();
            }
            if (sunLight == null)
            {
                GameObject sunObj = new GameObject("Sunrise_Directional");
                sunObj.transform.SetParent(transform, false);
                sunLight = sunObj.AddComponent<Light>();
                sunLight.type = LightType.Directional;
                sunLight.shadows = LightShadows.Soft;
                sunLight.color = DawnSunHorizonColor;
                sunLight.intensity = 0f;
                sunLight.enabled = false;
            }

            // Build a visible glowing 3D Sun Disc in the sky so the player actually sees the sun rise!
            if (_sunDiscObj == null)
            {
                _sunDiscObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _sunDiscObj.name = "RisingSun_Disc";
                _sunDiscObj.transform.SetParent(transform, false);
                Collider col = _sunDiscObj.GetComponent<Collider>();
                if (col != null) Destroy(col);

                _sunDiscObj.transform.localScale = Vector3.one * 18f;
                _sunDiscRenderer = _sunDiscObj.GetComponent<Renderer>();
                _sunDiscRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _sunDiscRenderer.receiveShadows = false;

                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                _sunDiscMat = new Material(unlit);
                _sunDiscMat.SetColor("_BaseColor", new Color(1.0f, 0.85f, 0.45f, 1f));
                _sunDiscMat.SetColor("_Color", new Color(1.0f, 0.85f, 0.45f, 1f));
                _sunDiscRenderer.sharedMaterial = _sunDiscMat;
                _sunDiscObj.SetActive(false);
            }
        }

        private void CaptureNightLightingBaseline()
        {
            if (_capturedNightLighting) return;

            if (moonLight != null)
            {
                _nightMoonColor = moonLight.color;
                _nightMoonIntensity = moonLight.intensity;
            }

            _nightAmbientSky = RenderSettings.ambientSkyColor;
            _nightAmbientEquator = RenderSettings.ambientEquatorColor;
            _nightAmbientGround = RenderSettings.ambientGroundColor;
            _nightFogColor = RenderSettings.fogColor;
            _nightFogDensity = RenderSettings.fogDensity > 0.0001f ? RenderSettings.fogDensity : 0.024f;
            _nightReflectionIntensity = RenderSettings.reflectionIntensity;

            Camera mainCam = Camera.main;
            if (mainCam != null && mainCam.clearFlags == CameraClearFlags.SolidColor && mainCam.backgroundColor.grayscale < 0.15f)
            {
                _nightCameraBg = mainCam.backgroundColor;
            }
            else
            {
                _nightCameraBg = new Color(0.02f, 0.04f, 0.08f);
            }

            _capturedNightLighting = true;
        }

        private void ApplyLightingForProgress(float dawnBlend, float postDawn)
        {
            // 1. Fade moonlight out as morning sun takes over
            if (moonLight != null)
            {
                float moonFade = 1f - Mathf.Clamp01(dawnBlend * 1.4f);
                moonLight.intensity = _nightMoonIntensity * moonFade;
                moonLight.color = _nightMoonColor;
                moonLight.enabled = moonFade > 0.01f;
            }

            // 2. Raise the Sun directional light from below the horizon up into golden daylight
            if (sunLight != null)
            {
                float sunPitch = Mathf.Lerp(-4f, sunFinalElevation, Mathf.Clamp01((dawnBlend - 0.10f) / 0.90f));
                sunLight.transform.rotation = Quaternion.Euler(sunPitch, sunAzimuthYaw, 0f);

                float sunIntensity = Mathf.Lerp(0f, morningSunIntensity, Mathf.Pow(Mathf.Clamp01((dawnBlend - 0.08f) / 0.92f), 0.85f));
                sunLight.intensity = sunIntensity;
                sunLight.color = Color.Lerp(DawnSunHorizonColor, MorningSunColor, postDawn);
                sunLight.enabled = sunIntensity > 0.01f;

                if (sunLight.enabled && dawnBlend > 0.3f)
                {
                    RenderSettings.sun = sunLight;
                }
                else if (moonLight != null)
                {
                    RenderSettings.sun = moonLight;
                }
            }

            // 3. Ambient trilight brightening across the whole map
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(_nightAmbientSky, MorningAmbientSky, dawnBlend);
            RenderSettings.ambientEquatorColor = Color.Lerp(_nightAmbientEquator, MorningAmbientEquator, dawnBlend);
            RenderSettings.ambientGroundColor = Color.Lerp(_nightAmbientGround, MorningAmbientGround, dawnBlend);
            RenderSettings.reflectionIntensity = Mathf.Lerp(_nightReflectionIntensity, 0.65f, dawnBlend);

            // 4. Fog shifts from dark night -> warm twilight -> clear bright morning mist
            Color fogCol = dawnBlend < 0.35f
                ? Color.Lerp(_nightFogColor, TwilightFogColor, dawnBlend / 0.35f)
                : Color.Lerp(TwilightFogColor, MorningFogColor, (dawnBlend - 0.35f) / 0.65f);
            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = Mathf.Lerp(_nightFogDensity, 0.0055f, dawnBlend);

            // 5. Sky / Camera background transitions Night -> Twilight -> Golden Sunrise -> Bright Morning Blue
            Color skyCol;
            if (dawnBlend < 0.30f)
            {
                skyCol = Color.Lerp(_nightCameraBg, TwilightSkyBg, dawnBlend / 0.30f);
            }
            else if (dawnBlend < 0.65f)
            {
                skyCol = Color.Lerp(TwilightSkyBg, SunriseSkyBg, (dawnBlend - 0.30f) / 0.35f);
            }
            else
            {
                skyCol = Color.Lerp(SunriseSkyBg, MorningSkyBg, (dawnBlend - 0.65f) / 0.35f);
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = skyCol;
            }
        }

        private void UpdateSunDiscPosition(float dawnBlend, float postDawn)
        {
            if (_sunDiscObj == null || sunLight == null) return;

            bool visible = dawnBlend > 0.14f;
            if (_sunDiscObj.activeSelf != visible)
            {
                _sunDiscObj.SetActive(visible);
            }
            if (!visible) return;

            // Place the glowing sun disc far out in the sky opposite the directional light ray
            Vector3 anchor = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            Vector3 dirToSun = -sunLight.transform.forward;
            _sunDiscObj.transform.position = anchor + dirToSun * 175f;

            if (_sunDiscMat != null)
            {
                Color sunCol = Color.Lerp(new Color(1.0f, 0.52f, 0.18f), new Color(1.0f, 0.96f, 0.78f), postDawn);
                _sunDiscMat.SetColor("_BaseColor", sunCol);
                _sunDiscMat.SetColor("_Color", sunCol);
            }
        }

        private static string FormatClock(float hourValue)
        {
            int totalMinutes = Mathf.Clamp(Mathf.FloorToInt(hourValue * 60f), 0, 5 * 60);
            int h = totalMinutes / 60;
            int m = totalMinutes % 60;
            int displayHour = h == 0 ? 12 : h;
            return $"{displayHour:00}:{m:00} AM";
        }

        private void OnGUI()
        {
            if (!showClockHUD || Event.current.type != EventType.Repaint) return;
            if (_playerHealth != null && _playerHealth.IsDead) return;
            if (_ink == null) _ink = MakeInk();

            using var frame = new Frame(810);
            float cx = frame.Width / 2;
            float y = frame.Width < 1050 ? 106 : 14;
            Color accent = _dawnReached ? Brass : Red;
            GUI.DrawTexture(new Rect(cx - 142, y, 284, 90), _ink);
            Text(cx - 108, y + 7, 216, 37, FormattedTime, 29, _dawnReached ? Brass : Bone);
            Text(cx - 110, y + 44, 220, 20, _dawnReached ? "DAWN   /   SAFE" : "SURVIVE UNTIL 5:00 AM", 13, Ash);
            for (int i = 0; i < 5; i++)
            {
                float x = cx - 98 + i * 40;
                Fill(x, y + 68, 36, 3, Track);
                Fill(x, y + 68, 36 * Mathf.Clamp01(NightProgress01 * 5 - i), 3, accent);
            }

            if (!_dawnReached || _bannerTimer <= .01f) return;
            Color old = GUI.color;
            GUI.color = new Color(1, 1, 1, Mathf.Clamp01(_bannerTimer / 1.2f));
            GUI.DrawTexture(new Rect(cx - 260, y + 100, 520, 98), _ink);
            Text(cx - 220, y + 110, 440, 44, "NIGHT SURVIVED", 34, Brass);
            Text(cx - 220, y + 155, 440, 26, "The sun has risen. The ghosts are gone.", 16, Bone);
            GUI.color = old;
        }
    }
}
