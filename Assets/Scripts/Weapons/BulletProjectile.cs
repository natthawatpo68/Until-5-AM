using System;
using Until5AM.Combat;
using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Physical 3D firearm projectile using the weapon model's own projectile mesh.
    /// Travels with swept raycast hit detection (zero tunneling), applies damage & impulse,
    /// then ricochets/bounces physically off the hit surface before despawning.
    /// </summary>
    public class BulletProjectile : MonoBehaviour
    {
        private Vector3 _velocity;
        private float _gravity;
        private float _damage;
        private float _hitImpulse;
        private LayerMask _hitMask;
        private Transform _ownerRoot;
        private Transform _weaponRoot;
        private Action<bool> _onHitCallback;
        private Action<Vector3, Vector3, bool> _onSpawnImpact;

        private bool _hasImpacted;
        private float _lifeTimer;
        private float _maxFlightLifetime = 4f;
        private float _postRicochetLifetime = 3.2f;

        private static readonly RaycastHit[] HitBuffer = new RaycastHit[12];

        public void Launch(
            Vector3 direction,
            float speed,
            float gravity,
            float damage,
            float hitImpulse,
            LayerMask hitMask,
            Transform ownerRoot,
            Transform weaponRoot,
            Action<bool> onHitCallback,
            Action<Vector3, Vector3, bool> onSpawnImpact)
        {
            Vector3 dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
            _velocity = dir * speed;
            _gravity = gravity;
            _damage = damage;
            _hitImpulse = hitImpulse;
            _hitMask = hitMask;
            _ownerRoot = ownerRoot;
            _weaponRoot = weaponRoot;
            _onHitCallback = onHitCallback;
            _onSpawnImpact = onSpawnImpact;
            _hasImpacted = false;
            _lifeTimer = 0f;

            transform.rotation = Quaternion.LookRotation(dir);
        }

        private void Update()
        {
            if (_hasImpacted) return;

            float dt = Time.deltaTime;
            _lifeTimer += dt;
            if (_lifeTimer >= _maxFlightLifetime)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 prevPos = transform.position;
            _velocity.y -= _gravity * dt;
            Vector3 step = _velocity * dt;
            float dist = step.magnitude;

            if (dist > 1e-5f)
            {
                Vector3 dir = step / dist;
                int count = Physics.RaycastNonAlloc(prevPos, dir, HitBuffer, dist, _hitMask, QueryTriggerInteraction.Ignore);

                bool found = false;
                RaycastHit closest = default;
                float bestDist = float.MaxValue;

                for (int i = 0; i < count; i++)
                {
                    RaycastHit h = HitBuffer[i];
                    if (h.collider == null) continue;
                    if (_ownerRoot != null && h.collider.transform.IsChildOf(_ownerRoot)) continue;
                    if (_weaponRoot != null && h.collider.transform.IsChildOf(_weaponRoot)) continue;

                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        closest = h;
                        found = true;
                    }
                }

                if (found)
                {
                    HandleImpact(closest, dir);
                    return;
                }

                transform.position = prevPos + step;
                transform.rotation = Quaternion.LookRotation(dir);
            }
        }

        private void HandleImpact(RaycastHit hit, Vector3 travelDir)
        {
            _hasImpacted = true;

            bool hitDamageable = false;
            IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
            if (damageable != null && damageable.IsAlive)
            {
                damageable.TakeDamage(_damage, hit.point, hit.normal, travelDir);
                hitDamageable = true;
            }

            Rigidbody hitRb = hit.rigidbody;
            if (hitRb != null && !hitRb.isKinematic)
            {
                hitRb.AddForceAtPosition(travelDir * _hitImpulse, hit.point, ForceMode.Impulse);
            }

            _onSpawnImpact?.Invoke(hit.point, hit.normal, hitDamageable);
            _onHitCallback?.Invoke(hitDamageable);

            // Switch to physical ricochet / bounce off the impacted surface
            transform.position = hit.point + hit.normal * 0.025f;

            TrailRenderer tr = GetComponent<TrailRenderer>();
            if (tr != null)
            {
                tr.emitting = false;
            }

            SphereCollider col = gameObject.AddComponent<SphereCollider>();
            col.radius = 0.008f;

            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.03f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            Vector3 reflected = Vector3.Reflect(travelDir, hit.normal).normalized;
            Vector3 randomSpread = new Vector3(
                UnityEngine.Random.Range(-0.35f, 0.35f),
                UnityEngine.Random.Range(0.15f, 0.55f),
                UnityEngine.Random.Range(-0.35f, 0.35f));
            Vector3 bounceVel = (reflected + randomSpread).normalized * UnityEngine.Random.Range(3.2f, 6.8f);

#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = bounceVel;
#else
            rb.velocity = bounceVel;
#endif
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 28f;

            Destroy(gameObject, _postRicochetLifetime);
        }
    }
}
