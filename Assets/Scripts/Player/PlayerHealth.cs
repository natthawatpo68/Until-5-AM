using System;
using Until5AM.Combat;
using Until5AM.World;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace Until5AM.Player
{
    /// <summary>
    /// Complete player health component for Until 5 AM.
    /// - Implements IDamageable so enemies, hazards, and projectiles can damage the player directly.
    /// - Drives HUD damage flash, low-health crimson vignette pulse, optional regeneration,
    ///   procedural/custom hurt & low-HP heartbeat audio, and clean death/respawn flow.
    /// </summary>
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        [Header("Health Settings")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float startingHealth = 100f;
        [SerializeField] private float invulnerabilityDuration = 0.25f;
        [SerializeField] [Range(0.05f, 0.5f)] private float lowHealthThreshold = 0.30f;

        [Header("Optional Health Regeneration")]
        [SerializeField] private bool enableRegen = false;
        [SerializeField] private float regenDelay = 6f;
        [SerializeField] private float regenRate = 8f;

        [Header("Audio (Optional Custom Clips)")]
        [SerializeField] private AudioClip hurtClip = null;
        [SerializeField] private AudioClip healClip = null;
        [SerializeField] private AudioClip deathClip = null;
        [SerializeField] private AudioClip heartbeatClip = null;
        [SerializeField] [Range(0f, 1f)] private float hurtVolume = 0.85f;
        [SerializeField] [Range(0f, 1f)] private float heartbeatVolume = 0.45f;

        [Header("Debug / Quick Test Keys (F8 = -20 HP, F9 = +25 HP)")]
        [SerializeField] private bool enableDebugTestKeys = true;

        [Header("Death & Game Restart")]
        [Tooltip("When enabled, dying reloads the entire scene from the beginning instead of only teleporting the player.")]
        [SerializeField] private bool restartSceneOnDeath = true;
        [Tooltip("Automatically restart the game after Auto Restart Delay seconds when the player dies.")]
        [SerializeField] private bool autoRestartOnDeath = true;
        [SerializeField, Range(0.5f, 15f)] private float autoRestartDelay = 3.5f;
        [SerializeField, Range(0.1f, 2f)] private float restartFadeOutDuration = 0.45f;
        [SerializeField, Range(0.1f, 2f)] private float restartFadeInDuration = 0.55f;

        [Header("Unity Events")]
        [SerializeField] private UnityEvent<float, float> onHealthChangedUnity = null;
        [SerializeField] private UnityEvent onDiedUnity = null;
        [SerializeField] private UnityEvent onRespawnedUnity = null;

        private FirstPersonController _playerController;
        private CharacterController _characterController;
        private AudioSource _audioSource;

        private float _currentHealth;
        private float _lastDamageTime = -999f;
        private float _damageFlashAlpha;
        private float _healFlashAlpha;
        private float _bloodSplatterTimer;
        private float _bloodSplatterDuration = 3f;
        private int _bloodSplatterSeed;
        private float _heartbeatTimer;
        private bool _isDead;
        private float _deathElapsed;
        private float _autoRestartRemaining;
        private bool _isRestartTriggered;
        private string _deathSurvivedTimeText;

        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;

        private static AudioClip _proceduralHurtClip;
        private static AudioClip _proceduralHeartbeatClip;

        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;
        public bool IsAlive => !_isDead && _currentHealth > 0f;
        public bool IsDead => _isDead;
        public bool IsLowHealth => IsAlive && HealthNormalized <= lowHealthThreshold;
        public float LowHealthThreshold => lowHealthThreshold;
        public float DamageFlashAlpha => _damageFlashAlpha;
        public float HealFlashAlpha => _healFlashAlpha;
        public float BloodSplatterAlpha => _bloodSplatterDuration > 0.01f ? Mathf.Clamp01(_bloodSplatterTimer / Mathf.Min(1.2f, _bloodSplatterDuration)) : 0f;
        public float BloodSplatterProgress01 => _bloodSplatterDuration > 0.01f ? 1f - Mathf.Clamp01(_bloodSplatterTimer / _bloodSplatterDuration) : 1f;
        public int BloodSplatterSeed => _bloodSplatterSeed;
        public bool DebugTestKeysEnabled => enableDebugTestKeys;
        public bool RestartSceneOnDeath => restartSceneOnDeath;
        public bool AutoRestartOnDeath => autoRestartOnDeath;
        public float AutoRestartRemaining => _autoRestartRemaining;
        public float DeathElapsed => _deathElapsed;
        public bool IsRestarting => _isRestartTriggered || GameRestartManager.IsRestarting;
        public string DeathSurvivedTimeText => _deathSurvivedTimeText;

        public event Action<float, float> OnHealthChanged;
        public event Action<float> OnDamaged;
        public event Action<float> OnHealed;
        public event Action OnDied;
        public event Action OnRespawned;

        private void Awake()
        {
            _playerController = GetComponent<FirstPersonController>();
            _characterController = GetComponent<CharacterController>();

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.spatialBlend = 0f; // 2D first-person player audio
            }

            maxHealth = Mathf.Max(1f, maxHealth);
            _currentHealth = Mathf.Clamp(startingHealth <= 0f ? maxHealth : startingHealth, 1f, maxHealth);
            _isDead = false;
        }

        private void Start()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            NotifyHealthChanged();
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (_damageFlashAlpha > 0f)
            {
                _damageFlashAlpha = Mathf.MoveTowards(_damageFlashAlpha, 0f, dt * 1.9f);
            }
            if (_healFlashAlpha > 0f)
            {
                _healFlashAlpha = Mathf.MoveTowards(_healFlashAlpha, 0f, dt * 1.6f);
            }
            if (_bloodSplatterTimer > 0f)
            {
                _bloodSplatterTimer = Mathf.Max(0f, _bloodSplatterTimer - dt);
            }

            if (_isDead)
            {
                _deathElapsed += Time.unscaledDeltaTime;
                if (restartSceneOnDeath && autoRestartOnDeath && !_isRestartTriggered)
                {
                    _autoRestartRemaining = Mathf.Max(0f, _autoRestartRemaining - Time.unscaledDeltaTime);
                    if (_autoRestartRemaining <= 0f)
                    {
                        RestartGame();
                    }
                }
            }

            HandleDebugKeys();
            UpdateRegeneration(dt);
            UpdateLowHealthHeartbeat(dt);
        }

        public void SetSpawnPoint(Vector3 position, Quaternion rotation)
        {
            _spawnPosition = position;
            _spawnRotation = rotation;
        }

        /// <summary>
        /// Triggers a dripping blood-on-screen splatter overlay (e.g. when hit by the Ghost's blood spit).
        /// </summary>
        public void TriggerBloodScreenSplatter(float duration = 3.0f)
        {
            if (_isDead) return;
            _bloodSplatterDuration = Mathf.Max(0.5f, duration);
            _bloodSplatterTimer = _bloodSplatterDuration;
            _bloodSplatterSeed = UnityEngine.Random.Range(1, 100000);
        }

        /// <summary>
        /// IDamageable entry point for enemy attacks, hazards, or projectiles.
        /// </summary>
        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Vector3 hitDirection)
        {
            TakeDamage(amount);
        }

        public void TakeGhostMeleeDamage(float amount)
        {
            float before = _currentHealth;
            TakeDamage(amount);
            if (_currentHealth >= before) return;

            Camera view = _playerController != null ? _playerController.PlayerCamera : GetComponentInChildren<Camera>();
            if (view != null) StartCoroutine(BloodSplatterVFX.DripPlayerBlood(this, view));
        }

        public void TakeDamage(float amount)
        {
            if (_isDead || amount <= 0f) return;
            if (Time.time - _lastDamageTime < invulnerabilityDuration) return;

            _lastDamageTime = Time.time;
            float applied = Mathf.Min(_currentHealth, amount);
            _currentHealth = Mathf.Max(0f, _currentHealth - amount);

            float intensity = Mathf.Clamp01(0.35f + (amount / Mathf.Max(1f, maxHealth)) * 1.6f);
            _damageFlashAlpha = Mathf.Max(_damageFlashAlpha, intensity);

            if (_playerController != null)
            {
                _playerController.AddDamagePunch(Mathf.Lerp(2.5f, 8.5f, intensity));
            }

            AudioClip clip = hurtClip != null ? hurtClip : GetProceduralHurtClip();
            if (clip != null && _audioSource != null)
            {
                _audioSource.pitch = UnityEngine.Random.Range(0.92f, 1.06f);
                _audioSource.PlayOneShot(clip, hurtVolume);
            }

            OnDamaged?.Invoke(applied);
            NotifyHealthChanged();

            if (_currentHealth <= 0f)
            {
                Die();
            }
        }

        public void Heal(float amount)
        {
            if (_isDead || amount <= 0f) return;
            if (_currentHealth >= maxHealth) return;

            float prev = _currentHealth;
            _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
            float healed = _currentHealth - prev;

            if (healed > 0f)
            {
                _healFlashAlpha = Mathf.Max(_healFlashAlpha, 0.45f);
                if (healClip != null && _audioSource != null)
                {
                    _audioSource.pitch = 1f;
                    _audioSource.PlayOneShot(healClip, 0.8f);
                }
                OnHealed?.Invoke(healed);
                NotifyHealthChanged();
            }
        }

        public void SetMaxHealth(float newMaxHealth, bool healDifference = false)
        {
            float clampedMax = Mathf.Max(1f, newMaxHealth);
            float delta = clampedMax - maxHealth;
            maxHealth = clampedMax;
            if (healDifference && delta > 0f && !_isDead)
            {
                _currentHealth = Mathf.Min(maxHealth, _currentHealth + delta);
            }
            else
            {
                _currentHealth = Mathf.Min(maxHealth, _currentHealth);
            }
            NotifyHealthChanged();
        }

        public void Kill()
        {
            if (_isDead) return;
            _currentHealth = 0f;
            _damageFlashAlpha = 1f;
            NotifyHealthChanged();
            Die();
        }

        public void Respawn(Vector3? customPosition = null, Quaternion? customRotation = null)
        {
            Vector3 targetPos = customPosition ?? _spawnPosition;
            Quaternion targetRot = customRotation ?? _spawnRotation;

            if (_characterController != null)
            {
                _characterController.enabled = false;
                transform.SetPositionAndRotation(targetPos, targetRot);
                _characterController.enabled = true;
            }
            else
            {
                transform.SetPositionAndRotation(targetPos, targetRot);
            }

            _isDead = false;
            _deathElapsed = 0f;
            _autoRestartRemaining = 0f;
            _isRestartTriggered = false;
            _deathSurvivedTimeText = string.Empty;
            _currentHealth = maxHealth;
            _damageFlashAlpha = 0f;
            _healFlashAlpha = 0f;
            _bloodSplatterTimer = 0f;
            _heartbeatTimer = 0f;
            _lastDamageTime = -999f;

            if (_playerController != null)
            {
                _playerController.OnPlayerRespawned();
            }

            NotifyHealthChanged();
            OnRespawned?.Invoke();
            onRespawnedUnity?.Invoke();
        }

        /// <summary>
        /// Restarts the entire game cleanly by fading out and reloading the active scene.
        /// </summary>
        public void RestartGame()
        {
            if (_isRestartTriggered || GameRestartManager.IsRestarting) return;
            _isRestartTriggered = true;
            GameRestartManager.RestartCurrentGame(restartFadeOutDuration, restartFadeInDuration);
        }

        private void Die()
        {
            if (_isDead) return;
            _isDead = true;
            _deathElapsed = 0f;
            _autoRestartRemaining = Mathf.Max(0.5f, autoRestartDelay);
            _isRestartTriggered = false;
            _deathSurvivedTimeText = Until5AMTimeManager.Instance != null
                ? Until5AMTimeManager.Instance.FormattedTime
                : string.Empty;

            if (deathClip != null && _audioSource != null)
            {
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(deathClip, 0.95f);
            }

            if (_playerController != null)
            {
                _playerController.OnPlayerDied();
            }

            OnDied?.Invoke();
            onDiedUnity?.Invoke();
        }

        private void UpdateRegeneration(float dt)
        {
            if (!enableRegen || _isDead || _currentHealth >= maxHealth) return;
            if (Time.time - _lastDamageTime < regenDelay) return;

            _currentHealth = Mathf.Min(maxHealth, _currentHealth + regenRate * dt);
            NotifyHealthChanged();
        }

        private void UpdateLowHealthHeartbeat(float dt)
        {
            if (!IsLowHealth)
            {
                _heartbeatTimer = 0f;
                return;
            }

            float severity = 1f - Mathf.Clamp01(HealthNormalized / Mathf.Max(0.01f, lowHealthThreshold));
            float interval = Mathf.Lerp(1.05f, 0.52f, severity);

            _heartbeatTimer -= dt;
            if (_heartbeatTimer <= 0f)
            {
                _heartbeatTimer = interval;
                AudioClip beat = heartbeatClip != null ? heartbeatClip : GetProceduralHeartbeatClip();
                if (beat != null && _audioSource != null)
                {
                    _audioSource.pitch = Mathf.Lerp(0.95f, 1.12f, severity);
                    _audioSource.PlayOneShot(beat, heartbeatVolume * Mathf.Lerp(0.45f, 1.0f, severity));
                }
            }
        }

        private void HandleDebugKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (_isDead)
            {
                // Brief grace period so a key held at the instant of death doesn't skip the death screen
                if (_deathElapsed >= 0.35f && (kb.enterKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                {
                    if (restartSceneOnDeath)
                    {
                        RestartGame();
                    }
                    else
                    {
                        Respawn();
                    }
                }
                return;
            }

            if (!enableDebugTestKeys) return;

            if (kb.f8Key.wasPressedThisFrame)
            {
                TakeDamage(20f);
            }
            else if (kb.f9Key.wasPressedThisFrame)
            {
                Heal(25f);
            }
        }

        private void NotifyHealthChanged()
        {
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
            onHealthChangedUnity?.Invoke(_currentHealth, maxHealth);
        }

        [ContextMenu("Test Damage (-20 HP)")]
        private void ContextTestDamage() => TakeDamage(20f);

        [ContextMenu("Test Heal (+25 HP)")]
        private void ContextTestHeal() => Heal(25f);

        [ContextMenu("Test Kill Player")]
        private void ContextTestKill() => Kill();

        [ContextMenu("Respawn / Full Heal")]
        private void ContextRespawn() => Respawn();

        [ContextMenu("Restart Game (Reload Scene)")]
        private void ContextRestartGame() => RestartGame();

        private static AudioClip GetProceduralHurtClip()
        {
            if (_proceduralHurtClip != null) return _proceduralHurtClip;

            const int sampleRate = 44100;
            const float duration = 0.20f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(1337);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 18f);
                float thumpFreq = Mathf.Lerp(135f, 52f, Mathf.Clamp01(t / 0.14f));
                float thump = Mathf.Sin(2f * Mathf.PI * thumpFreq * t) * 0.72f;
                float grit = ((float)(rng.NextDouble() * 2.0 - 1.0)) * Mathf.Exp(-t * 32f) * 0.32f;
                data[i] = Mathf.Clamp((thump + grit) * env, -1f, 1f);
            }

            _proceduralHurtClip = AudioClip.Create("Procedural_Player_Hurt", count, 1, sampleRate, false);
            _proceduralHurtClip.SetData(data, 0);
            return _proceduralHurtClip;
        }

        private static AudioClip GetProceduralHeartbeatClip()
        {
            if (_proceduralHeartbeatClip != null) return _proceduralHeartbeatClip;

            const int sampleRate = 44100;
            const float duration = 0.34f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float lub = 0f;
                if (t < 0.14f)
                {
                    float e = Mathf.Exp(-t * 28f) * Mathf.Sin(Mathf.Clamp01(t / 0.02f) * Mathf.PI * 0.5f);
                    lub = Mathf.Sin(2f * Mathf.PI * 58f * t) * e * 0.85f;
                }
                float dub = 0f;
                if (t >= 0.15f)
                {
                    float lt = t - 0.15f;
                    float e = Mathf.Exp(-lt * 32f) * Mathf.Sin(Mathf.Clamp01(lt / 0.018f) * Mathf.PI * 0.5f);
                    dub = Mathf.Sin(2f * Mathf.PI * 48f * lt) * e * 0.65f;
                }
                data[i] = Mathf.Clamp(lub + dub, -1f, 1f);
            }

            _proceduralHeartbeatClip = AudioClip.Create("Procedural_Player_Heartbeat", count, 1, sampleRate, false);
            _proceduralHeartbeatClip.SetData(data, 0);
            return _proceduralHeartbeatClip;
        }
    }
}
