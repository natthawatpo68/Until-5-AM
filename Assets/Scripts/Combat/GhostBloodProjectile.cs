using Until5AM.Player;
using UnityEngine;

namespace Until5AM.Combat
{
    /// <summary>
    /// Arcing 3D blood spit projectile launched from the Ghost's mouth toward the player.
    /// Features a wet crimson orb, trailing blood ribbon, dripping particles, wall/tree impact splatter,
    /// and player damage + blood-on-screen splash on direct hit.
    /// </summary>
    public class GhostBloodProjectile : MonoBehaviour
    {
        private Vector3 _velocity;
        private float _gravity;
        private float _damage;
        private Transform _ownerRoot;
        private float _spawnTime;
        private float _maxLifetime = 4.0f;
        private bool _hasImpacted;

        private static Material _orbMaterial;
        private static Material _trailMaterial;
        private static Mesh _sphereMesh;

        /// <summary>
        /// Spawns and launches a blood spit projectile from mouthWorldPos toward targetWorldPos.
        /// </summary>
        public static GhostBloodProjectile Spawn(
            Vector3 mouthWorldPos,
            Vector3 targetWorldPos,
            float speed,
            float gravity,
            float damage,
            Transform ownerRoot)
        {
            EnsureAssets();

            GameObject go = new GameObject("GhostBloodSpit_Projectile");
            go.transform.position = mouthWorldPos;

            // Core glossy wet-blood orb
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _sphereMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _orbMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = new Vector3(0.16f, 0.14f, 0.24f);

            // Trailing crimson blood stream
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.28f;
            tr.startWidth = 0.15f;
            tr.endWidth = 0.015f;
            tr.minVertexDistance = 0.04f;
            tr.sharedMaterial = _trailMaterial;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.72f, 0.03f, 0.02f), 0f),
                    new GradientColorKey(new Color(0.32f, 0.01f, 0.01f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.92f, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            tr.colorGradient = grad;

            // Dripping blood droplets along flight path
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            main.startColor = new Color(0.68f, 0.03f, 0.02f, 0.92f);
            main.gravityModifier = 1.35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 55f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.06f;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _trailMaterial;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();

            // Compute ballistic launch velocity so the blood arcs cleanly onto targetWorldPos
            Vector3 toTarget = targetWorldPos - mouthWorldPos;
            float dist = toTarget.magnitude;
            float flightTime = Mathf.Clamp(dist / Mathf.Max(2f, speed), 0.08f, 1.6f);
            Vector3 launchVel = new Vector3(
                toTarget.x / flightTime,
                (toTarget.y + 0.5f * gravity * flightTime * flightTime) / flightTime,
                toTarget.z / flightTime);

            go.transform.rotation = launchVel.sqrMagnitude > 0.01f ? Quaternion.LookRotation(launchVel.normalized) : Quaternion.identity;

            GhostBloodProjectile proj = go.AddComponent<GhostBloodProjectile>();
            proj.Initialize(launchVel, gravity, damage, ownerRoot);
            return proj;
        }

        private void Initialize(Vector3 initialVelocity, float gravity, float damage, Transform ownerRoot)
        {
            _velocity = initialVelocity;
            _gravity = Mathf.Max(0f, gravity);
            _damage = Mathf.Max(0f, damage);
            _ownerRoot = ownerRoot;
            _spawnTime = Time.time;
            _hasImpacted = false;
        }

        private void Update()
        {
            if (_hasImpacted) return;

            if (Time.time - _spawnTime >= _maxLifetime)
            {
                Destroy(gameObject);
                return;
            }

            float dt = Time.deltaTime;
            Vector3 prevPos = transform.position;
            _velocity.y -= _gravity * dt;
            Vector3 step = _velocity * dt;
            float dist = step.magnitude;

            if (dist > 1e-5f)
            {
                Vector3 dir = step / dist;
                RaycastHit[] hits = Physics.SphereCastAll(prevPos, 0.16f, dir, dist, ~0, QueryTriggerInteraction.Ignore);

                bool found = false;
                RaycastHit closest = default;
                float bestDist = float.MaxValue;

                for (int i = 0; i < hits.Length; i++)
                {
                    RaycastHit h = hits[i];
                    if (h.collider == null) continue;
                    if (_ownerRoot != null && h.collider.transform.IsChildOf(_ownerRoot)) continue;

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

            Vector3 impactPoint = hit.distance > 0.001f ? hit.point : transform.position;
            Vector3 impactNormal = hit.normal.sqrMagnitude > 0.01f ? hit.normal : -travelDir;

            PlayerHealth playerHealth = hit.collider.GetComponentInParent<PlayerHealth>();
            if (playerHealth != null && playerHealth.IsAlive)
            {
                playerHealth.TakeDamage(_damage, impactPoint, impactNormal, travelDir);
                playerHealth.TriggerBloodScreenSplatter(3.0f);
                BloodSplatterVFX.SpawnHitBlood(impactPoint, impactNormal, travelDir, scale: 1.25f, spawnGroundDrop: true);
            }
            else
            {
                BloodSplatterVFX.SpawnHitBlood(impactPoint, impactNormal, travelDir, scale: 1.15f, spawnGroundDrop: true);
            }

            // Detach visual orb immediately while letting trailing droplets fade briefly
            MeshRenderer mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;
            ParticleSystem ps = GetComponent<ParticleSystem>();
            if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            TrailRenderer tr = GetComponent<TrailRenderer>();
            if (tr != null) tr.emitting = false;

            Destroy(gameObject, 0.45f);
        }

        private static void EnsureAssets()
        {
            if (_sphereMesh == null)
            {
                GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _sphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            if (_orbMaterial == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _orbMaterial = new Material(lit);
                _orbMaterial.SetColor("_BaseColor", new Color(0.56f, 0.02f, 0.02f, 1f));
                _orbMaterial.SetColor("_Color", new Color(0.56f, 0.02f, 0.02f, 1f));
                _orbMaterial.SetFloat("_Smoothness", 0.92f);
                _orbMaterial.SetFloat("_Metallic", 0.05f);
                if (_orbMaterial.HasProperty("_EmissionColor"))
                {
                    _orbMaterial.EnableKeyword("_EMISSION");
                    _orbMaterial.SetColor("_EmissionColor", new Color(0.28f, 0.01f, 0.01f));
                }
            }

            if (_trailMaterial == null)
            {
                Shader unlit =
                    Shader.Find("Universal Render Pipeline/Particles/Unlit") ??
                    Shader.Find("Particles/Standard Unlit") ??
                    Shader.Find("Sprites/Default");
                _trailMaterial = new Material(unlit);
                _trailMaterial.SetColor("_BaseColor", new Color(0.65f, 0.02f, 0.02f, 0.92f));
                _trailMaterial.SetColor("_Color", new Color(0.65f, 0.02f, 0.02f, 0.92f));
                if (_trailMaterial.HasProperty("_Surface")) _trailMaterial.SetFloat("_Surface", 1f);
                if (_trailMaterial.HasProperty("_Blend")) _trailMaterial.SetFloat("_Blend", 0f);
                if (_trailMaterial.HasProperty("_SrcBlend")) _trailMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_trailMaterial.HasProperty("_DstBlend")) _trailMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (_trailMaterial.HasProperty("_ZWrite")) _trailMaterial.SetInt("_ZWrite", 0);
                _trailMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _trailMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
        }
    }
}
