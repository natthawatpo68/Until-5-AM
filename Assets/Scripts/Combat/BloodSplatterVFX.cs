using System.Collections;
using Until5AM.Player;
using Until5AM.Enemy;
using UnityEngine;

namespace Until5AM.Combat
{
    /// <summary>
    /// Self-contained URP-compatible 3D blood splatter VFX spawner.
    /// Generates high-velocity stretched blood droplets, a crimson mist puff, and optional ground blood drops
    /// with zero external prefab or texture dependencies.
    /// </summary>
    public static class BloodSplatterVFX
    {
        private static Material _dropletMaterial;
        private static Material _mistMaterial;
        private static Texture2D _circleTexture;
        private static Mesh _quadMesh;

        /// <summary>
        /// Spawns a directional blood burst at hitPoint spraying along hitNormal / hitDirection.
        /// </summary>
        public static void SpawnHitBlood(Vector3 hitPoint, Vector3 hitNormal, Vector3 hitDirection, float scale = 1f, bool spawnGroundDrop = true)
        {
            EnsureAssets();

            Vector3 sprayDir = hitNormal.sqrMagnitude > 0.01f ? hitNormal.normalized : -hitDirection.normalized;
            if (sprayDir.sqrMagnitude < 0.01f) sprayDir = Vector3.up;

            // Blend slight forward exit spray + outward surface normal
            Vector3 exitDir = hitDirection.sqrMagnitude > 0.01f ? hitDirection.normalized : sprayDir;
            Vector3 mainDir = (sprayDir * 0.72f + exitDir * 0.28f + Vector3.up * 0.22f).normalized;

            // 1. Stretched flying blood droplets
            SpawnDropletBurst(hitPoint, mainDir, Mathf.RoundToInt(20 * scale), scale);

            // 2. Crimson blood mist puff at impact wound
            SpawnMistBurst(hitPoint, mainDir, Mathf.RoundToInt(7 * scale), scale);

            // 3. Optional small blood splatter puddle on the floor underneath
            if (spawnGroundDrop)
            {
                TrySpawnGroundSplatter(hitPoint, scale);
            }
        }

        /// <summary>
        /// Spawns a dramatic heavy blood explosion when an enemy dies.
        /// </summary>
        public static void SpawnDeathBloodBurst(Vector3 centerPoint)
        {
            EnsureAssets();
            SpawnDropletBurst(centerPoint, Vector3.up, 42, 1.45f, omnidirectional: true);
            SpawnMistBurst(centerPoint, Vector3.up, 16, 1.55f);
            TrySpawnGroundSplatter(centerPoint, 1.85f);
        }

        private static void SpawnDropletBurst(Vector3 pos, Vector3 direction, int count, float scale, bool omnidirectional = false)
        {
            GameObject go = new GameObject("BloodDroplets_VFX");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(direction);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.15f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f * scale, 6.4f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f * scale, 0.095f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.58f, 0.02f, 0.02f, 0.96f),
                new Color(0.86f, 0.05f, 0.04f, 0.98f));
            main.gravityModifier = 1.65f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(32, count + 8);

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 4, 80)) });

            var shape = ps.shape;
            shape.enabled = true;
            if (omnidirectional)
            {
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.22f * scale;
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 34f;
                shape.radius = 0.05f;
            }

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 1.0f),
                new Keyframe(0.7f, 0.72f),
                new Keyframe(1f, 0.12f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.78f, 0.04f, 0.03f), 0f),
                    new GradientColorKey(new Color(0.32f, 0.01f, 0.01f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.98f, 0f),
                    new GradientAlphaKey(0.90f, 0.65f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.085f;
            psr.lengthScale = 1.6f;
            psr.sharedMaterial = _dropletMaterial;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;

            ps.Play();
            Object.Destroy(go, 1.2f);
        }

        private static void SpawnMistBurst(Vector3 pos, Vector3 direction, int count, float scale)
        {
            GameObject go = new GameObject("BloodMist_VFX");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(direction);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.12f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.44f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * scale, 2.2f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f * scale, 0.40f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.42f, 0.01f, 0.01f, 0.58f),
                new Color(0.66f, 0.03f, 0.02f, 0.72f));
            main.gravityModifier = 0.35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 2, 32)) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 45f;
            shape.radius = 0.08f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.35f, 1.15f),
                new Keyframe(1f, 1.55f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.55f, 0.02f, 0.02f), 0f),
                    new GradientColorKey(new Color(0.22f, 0.01f, 0.01f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.65f, 0f),
                    new GradientAlphaKey(0.35f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = _mistMaterial;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;

            ps.Play();
            Object.Destroy(go, 0.9f);
        }

        public static IEnumerator DripPlayerBlood(PlayerHealth player, Camera view)
        {
            EnsureAssets();
            // Sample the current pose for every drop so moving leaves a short trail.
            for (int i = 0; i < 5 && view != null; i++)
            {
                float side = i % 2 == 0 ? -.16f : .12f;
                Vector3 origin = view.ViewportToWorldPoint(new Vector3(
                    .5f + side + Random.Range(-.05f, .05f), Random.Range(.27f, .39f), .32f));
                if (FindSurface(view.transform.position, origin - view.transform.position, out RaycastHit obstacle))
                    origin = obstacle.point + obstacle.normal * .02f;

                player.StartCoroutine(FallToFloor(origin, view));
                if (!player.IsAlive) yield break;
                yield return new WaitForSeconds(Random.Range(.13f, .23f));
                if (!player.IsAlive) yield break;
            }
        }

        private static bool FindSurface(Vector3 start, Vector3 travel, out RaycastHit closest)
        {
            closest = default;
            float distance = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(start, travel.normalized, travel.magnitude,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= distance || hit.collider.GetComponentInParent<PlayerHealth>() != null ||
                    hit.collider.GetComponentInParent<GhostEnemyAI>() != null ||
                    (hit.rigidbody != null && !hit.rigidbody.isKinematic)) continue;
                closest = hit;
                distance = hit.distance;
            }
            return closest.collider != null;
        }

        private static IEnumerator FallToFloor(Vector3 origin, Camera view)
        {
            bool landed = FindSurface(origin, Vector3.down * 6f, out RaycastHit floor);
            float distance = landed ? floor.distance : 6f;
            float diameter = Random.Range(.012f, .021f);
            Transform drop = BloodQuad("Player_BloodDrop", new Color(.78f, .015f, .012f, 1f));
            Object.Destroy(drop.gameObject, 2f);
            for (float t = 0; ; t += Time.deltaTime)
            {
                float fall = .2f * t + 4.905f * t * t;
                if (fall >= distance) break;
                drop.position = origin + Vector3.down * fall;
                if (view != null) drop.rotation = view.transform.rotation;
                drop.localScale = new Vector3(diameter, diameter * Mathf.Lerp(1.45f, 3f, t * 3), 1);
                yield return null;
            }

            Object.Destroy(drop.gameObject);
            if (!landed || floor.normal.y < .7f) yield break;
            Transform stain = BloodQuad("Player_BloodStain", new Color(.49f, .008f, .006f, .98f));
            stain.position = floor.point + floor.normal * .004f;
            stain.rotation = Quaternion.FromToRotation(Vector3.back, floor.normal) *
                             Quaternion.Euler(0, 0, Random.Range(0f, 360f));
            Object.Destroy(stain.gameObject, 14f);
            Vector3 spread = new Vector3(diameter * 6f, diameter * 4.6f, 1);
            for (float t = 0; t < .1f; t += Time.deltaTime)
            {
                stain.localScale = spread * Mathf.SmoothStep(.2f, 1, t / .1f);
                yield return null;
            }
            stain.localScale = spread;
        }

        private static void TrySpawnGroundSplatter(Vector3 hitPoint, float scale)
        {
            Vector3 offset = new Vector3(Random.Range(-0.35f, 0.35f), 0.25f, Random.Range(-0.35f, 0.35f));
            if (!Physics.Raycast(hitPoint + offset, Vector3.down, out RaycastHit groundHit, 4.5f, ~0, QueryTriggerInteraction.Ignore))
                return;

            // Only stick decals onto roughly horizontal surfaces (ground / floors)
            if (groundHit.normal.y < 0.7f) return;

            Transform stain = BloodQuad("BloodSplatter_Decal", new Color(0.32f, 0.01f, 0.01f, 0.78f));
            stain.position = groundHit.point + groundHit.normal * 0.018f;
            stain.rotation = Quaternion.LookRotation(-groundHit.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float size = Random.Range(0.28f, 0.56f) * scale;
            stain.localScale = new Vector3(size, size * Random.Range(0.75f, 1.25f), 1f);
            Object.Destroy(stain.gameObject, 14f);
        }

        private static Transform BloodQuad(string name, Color col)
        {
            GameObject decal = new GameObject(name);
            MeshFilter mf = decal.AddComponent<MeshFilter>();
            mf.sharedMesh = _quadMesh;

            MeshRenderer mr = decal.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mistMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", col);
            mpb.SetColor("_Color", col);
            mr.SetPropertyBlock(mpb);

            return decal.transform;
        }

        private static void EnsureAssets()
        {
            if (_circleTexture == null)
            {
                const int res = 64;
                _circleTexture = new Texture2D(res, res, TextureFormat.RGBA32, false);
                _circleTexture.wrapMode = TextureWrapMode.Clamp;
                float half = (res - 1) * 0.5f;
                for (int y = 0; y < res; y++)
                {
                    for (int x = 0; x < res; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float alpha = Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 1.0f, r));
                        _circleTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                _circleTexture.Apply(false, true);
            }

            if (_dropletMaterial == null)
            {
                _dropletMaterial = CreateParticleMaterial(softMist: false);
            }

            if (_mistMaterial == null)
            {
                _mistMaterial = CreateParticleMaterial(softMist: true);
            }

            if (_quadMesh == null)
            {
                GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _quadMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
        }

        private static Material CreateParticleMaterial(bool softMist)
        {
            Shader shader =
                Shader.Find("Universal Render Pipeline/Particles/Unlit") ??
                Shader.Find("Particles/Standard Unlit") ??
                Shader.Find("Sprites/Default") ??
                Shader.Find("Universal Render Pipeline/Unlit");

            Material mat = new Material(shader);
            mat.SetTexture("_BaseMap", _circleTexture);
            mat.SetTexture("_MainTex", _circleTexture);
            mat.SetColor("_BaseColor", softMist ? new Color(0.55f, 0.02f, 0.02f, 0.75f) : Color.white);
            mat.SetColor("_Color", softMist ? new Color(0.55f, 0.02f, 0.02f, 0.75f) : Color.white);

            // Configure URP Transparent surface mode properly
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);          // Double-sided
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }
    }
}
