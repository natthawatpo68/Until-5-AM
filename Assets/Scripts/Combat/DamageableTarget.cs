using System.Collections;
using UnityEngine;

namespace Until5AM.Combat
{
    /// <summary>
    /// Simple damageable target or destructible prop that flashes on hit, reacts to impact force,
    /// and breaks/respawns when health reaches zero.
    /// </summary>
    public class DamageableTarget : MonoBehaviour, IDamageable
    {
        [Header("Health")]
        [SerializeField] private float maxHealth = 75f;
        [SerializeField] private bool destroyOnDeath = true;
        [SerializeField] private float respawnDelay = 0f;

        [Header("Hit Feedback")]
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.35f, 0.2f);
        [SerializeField] private float hitFlashDuration = 0.09f;
        [SerializeField] private float impactForce = 6.5f;

        private float _currentHealth;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _propBlock;
        private Rigidbody _rb;
        private Coroutine _flashRoutine;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool IsAlive => _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;

        private void Awake()
        {
            _currentHealth = maxHealth;
            _renderers = GetComponentsInChildren<Renderer>();
            _propBlock = new MaterialPropertyBlock();
            _rb = GetComponent<Rigidbody>();
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Vector3 hitDirection)
        {
            if (!IsAlive) return;

            _currentHealth = Mathf.Max(0f, _currentHealth - Mathf.Max(0f, amount));

            if (_rb != null && !_rb.isKinematic)
            {
                _rb.AddForceAtPosition(hitDirection.normalized * impactForce, hitPoint, ForceMode.Impulse);
            }

            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
            }
            _flashRoutine = StartCoroutine(HitFlashRoutine());

            if (_currentHealth <= 0f)
            {
                HandleDeath();
            }
        }

        private IEnumerator HitFlashRoutine()
        {
            ApplyColorOverride(hitFlashColor);
            yield return new WaitForSeconds(hitFlashDuration);
            ClearColorOverride();
            _flashRoutine = null;
        }

        private void ApplyColorOverride(Color color)
        {
            if (_renderers == null) return;
            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorId, color);
                _propBlock.SetColor(ColorId, color);
                r.SetPropertyBlock(_propBlock);
            }
        }

        private void ClearColorOverride()
        {
            if (_renderers == null) return;
            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.SetPropertyBlock(null);
            }
        }

        private void HandleDeath()
        {
            ClearColorOverride();
            if (respawnDelay > 0f)
            {
                StartCoroutine(RespawnRoutine());
            }
            else if (destroyOnDeath)
            {
                Destroy(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private IEnumerator RespawnRoutine()
        {
            SetTargetActive(false);
            yield return new WaitForSeconds(respawnDelay);
            _currentHealth = maxHealth;
            SetTargetActive(true);
        }

        private void SetTargetActive(bool active)
        {
            if (_renderers != null)
            {
                foreach (Renderer r in _renderers)
                {
                    if (r != null) r.enabled = active;
                }
            }

            Collider[] cols = GetComponentsInChildren<Collider>();
            foreach (Collider c in cols)
            {
                if (c != null) c.enabled = active;
            }
        }
    }
}
