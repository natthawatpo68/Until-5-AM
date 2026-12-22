using UnityEngine;
using UnityEngine.Rendering;

namespace Until5AM.Weapons
{
    // One emitter per gun. World-space puffs stay behind as the gun recoils.
    internal sealed class ChamberSmoke : System.IDisposable
    {
        private readonly ParticleSystem particles;
        private readonly Texture2D texture;
        private readonly Material material;

        internal ChamberSmoke(Transform gun)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return;

            var emitter = new GameObject("Chamber Smoke") { layer = gun.gameObject.layer };
            emitter.transform.SetParent(gun, false);
            particles = emitter.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 32;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.38f, .62f);
            main.startSize = new ParticleSystem.MinMaxCurve(.065f, .105f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, .23f, 1, 1));
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.alphaKeys = new[] {
                new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f),
                new GradientAlphaKey(.48f, .52f), new GradientAlphaKey(0, 1)
            };
            fade.color = gradient;

            texture = MakeWisp();
            material = new Material(shader) { mainTexture = texture };
            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Emit(Vector3 origin, Vector3 right, float opacity)
        {
            if (particles == null) return;
            if (!particles.isPlaying) particles.Play(false);
            for (int i = 0; i < 4; i++)
            {
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = origin + right * (.005f * i),
                    velocity = Vector3.up * (.24f - i * .035f) + right * (.048f + .031f * i),
                    startColor = new Color(.79f, .81f, .82f, opacity)
                }, 1);
            }
        }

        private static Texture2D MakeWisp()
        {
            const int resolution = 64;
            var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < resolution; y++)
            for (int x = 0; x < resolution; x++)
            {
                float u = x / 31.5f - 1, v = y / 31.5f - 1;
                float edge = Mathf.Clamp01(1 - u * u - v * v);
                float noise = Mathf.PerlinNoise(u * 2.7f + 5, v * 2.7f + 3);
                tex.SetPixel(x, y, new Color(1, 1, 1, edge * edge * (.28f + noise)));
            }
            tex.Apply(false, true);
            return tex;
        }

        public void Dispose()
        {
            if (material != null) Object.Destroy(material);
            if (texture != null) Object.Destroy(texture);
        }
    }
}
