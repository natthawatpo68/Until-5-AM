using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Synthesizes lightweight procedural sound effects (gunshot, dry-fire, reload, pickup)
    /// so weapons sound punchy out of the box even before custom AudioClips are assigned.
    /// </summary>
    public static class ProceduralGunAudio
    {
        private static AudioClip _gunshotClip;
        private static AudioClip _revolverShotClip;
        private static AudioClip _reloadClip;
        private static AudioClip _pickupClip;
        private static AudioClip _shellInsertClip;
        private static AudioClip _cylinderOpenClip;
        private static AudioClip _cylinderCloseClip;
        private static AudioClip _casingDropClip;
        private static AudioClip _shotgunBlastClip;
        private static AudioClip _shotgunPumpBackClip;
        private static AudioClip _shotgunPumpForwardClip;

        public static AudioClip Gunshot => _gunshotClip != null ? _gunshotClip : (_gunshotClip = CreateGunshotClip());
        public static AudioClip RevolverShot => _revolverShotClip != null ? _revolverShotClip : (_revolverShotClip = CreateRevolverShotClip());
        public static AudioClip ShotgunBlast => _shotgunBlastClip != null ? _shotgunBlastClip : (_shotgunBlastClip = CreateShotgunBlastClip());
        public static AudioClip ShotgunPumpBack => _shotgunPumpBackClip != null ? _shotgunPumpBackClip : (_shotgunPumpBackClip = CreateShotgunPumpClip(true));
        public static AudioClip ShotgunPumpForward => _shotgunPumpForwardClip != null ? _shotgunPumpForwardClip : (_shotgunPumpForwardClip = CreateShotgunPumpClip(false));
        public static AudioClip Reload => _reloadClip != null ? _reloadClip : (_reloadClip = CreateReloadClip());
        public static AudioClip Pickup => _pickupClip != null ? _pickupClip : (_pickupClip = CreatePickupClip());
        public static AudioClip ShellInsert => _shellInsertClip != null ? _shellInsertClip : (_shellInsertClip = CreateShellInsertClip());
        public static AudioClip CylinderOpen => _cylinderOpenClip != null ? _cylinderOpenClip : (_cylinderOpenClip = CreateCylinderOpenClip());
        public static AudioClip CylinderClose => _cylinderCloseClip != null ? _cylinderCloseClip : (_cylinderCloseClip = CreateCylinderCloseClip());
        public static AudioClip CasingDrop => _casingDropClip != null ? _casingDropClip : (_casingDropClip = CreateCasingDropClip());

        private static AudioClip CreateGunshotClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.38f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(1337);

            float lowPass = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;

                // White noise burst for crack & powder blast
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowPass = Mathf.Lerp(lowPass, noise, 0.24f);

                // Sharp initial crack (0 - 30ms)
                float crackEnv = Mathf.Exp(-t * 58f);
                // Punchy sub/mid thump (rapid pitch drop from 190Hz to 48Hz)
                float punchFreq = Mathf.Lerp(190f, 48f, Mathf.Clamp01(t * 18f));
                float punch = Mathf.Sin(2f * Mathf.PI * punchFreq * t) * Mathf.Exp(-t * 26f);
                // Airy tail / outdoor forest echo
                float tailEnv = Mathf.Exp(-t * 10.5f) * 0.42f;

                float sample = (noise * crackEnv * 0.95f) + (punch * 0.85f) + (lowPass * tailEnv);
                // Soft saturation clip for punch
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.45f), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Pistol_Shot", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateReloadClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.45f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(99);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float s = 0f;

                // Two crisp metallic clicks (mag seat at 0.05s, slide rack at 0.25s)
                if (t >= 0.04f && t < 0.14f)
                {
                    float lt = t - 0.04f;
                    float env = Mathf.Exp(-lt * 65f);
                    s += (Mathf.Sin(2f * Mathf.PI * 1100f * lt) * 0.4f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f) * env;
                }
                if (t >= 0.24f && t < 0.42f)
                {
                    float lt = t - 0.24f;
                    float env = Mathf.Exp(-lt * 32f);
                    s += (Mathf.Sin(2f * Mathf.PI * 1650f * lt) * 0.35f
                        + Mathf.Sin(2f * Mathf.PI * 720f * lt) * 0.3f
                        + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.4f) * env;
                }

                data[i] = Mathf.Clamp(s, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Reload", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreatePickupClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.16f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(777);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 36f);
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(520f, 1280f, t / duration) * t) * 0.35f
                           + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.28f;
                data[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Pickup", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateRevolverShotClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.56f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(2044);

            float lowPass = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowPass = Mathf.Lerp(lowPass, noise, 0.16f);

                float crack = noise * Mathf.Exp(-t * 42f) * 1.05f;
                float boomFreq = Mathf.Lerp(155f, 36f, Mathf.Clamp01(t * 14f));
                float boom = Mathf.Sin(2f * Mathf.PI * boomFreq * t) * Mathf.Exp(-t * 16f) * 1.15f;
                float tail = lowPass * Mathf.Exp(-t * 6.8f) * 0.55f;

                float sample = crack + boom + tail;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.65f), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Revolver_Shot", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateShellInsertClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.14f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(311);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                // Brass slide-in followed by crisp metallic seat click
                float slide = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 28f) * 0.18f;
                float click = 0f;
                if (t >= 0.045f)
                {
                    float lt = t - 0.045f;
                    float env = Mathf.Exp(-lt * 75f);
                    click = (Mathf.Sin(2f * Mathf.PI * 2450f * lt) * 0.45f
                          + Mathf.Sin(2f * Mathf.PI * 4120f * lt) * 0.25f
                          + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.25f) * env;
                }
                data[i] = Mathf.Clamp(slide + click, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Shell_Insert", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCylinderOpenClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.22f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(512);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float s = 0f;
                // Latch click
                if (t < 0.08f)
                {
                    float env = Mathf.Exp(-t * 80f);
                    s += (Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.4f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.3f) * env;
                }
                // Hinge clack
                if (t >= 0.07f)
                {
                    float lt = t - 0.07f;
                    float env = Mathf.Exp(-lt * 34f);
                    s += (Mathf.Sin(2f * Mathf.PI * 680f * lt) * 0.45f
                       + Mathf.Sin(2f * Mathf.PI * 1340f * lt) * 0.28f
                       + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.32f) * env;
                }
                data[i] = Mathf.Clamp(s, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Cylinder_Open", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCylinderCloseClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.18f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(619);

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 42f);
                float snap = Mathf.Sin(2f * Mathf.PI * 920f * t) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 2250f * t) * 0.35f
                           + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.4f;
                data[i] = Mathf.Clamp(snap * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Cylinder_Close", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCasingDropClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.15f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 36f);
                float ring = Mathf.Sin(2f * Mathf.PI * 3750f * t) * 0.38f
                           + Mathf.Sin(2f * Mathf.PI * 5210f * t) * 0.28f
                           + Mathf.Sin(2f * Mathf.PI * 7120f * t) * 0.15f;
                data[i] = Mathf.Clamp(ring * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Casing_Drop", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateShotgunBlastClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.72f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(12870);

            float lowPass = 0f;
            float subPass = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowPass = Mathf.Lerp(lowPass, noise, 0.14f);
                subPass = Mathf.Lerp(subPass, lowPass, 0.08f);

                // Massive 12-gauge blast crack + chest-thumping low boom + wide booming tail
                float crack = noise * Mathf.Exp(-t * 28f) * 1.15f;
                float boomFreq = Mathf.Lerp(135f, 30f, Mathf.Clamp01(t * 11f));
                float boom = Mathf.Sin(2f * Mathf.PI * boomFreq * t) * Mathf.Exp(-t * 12.5f) * 1.35f;
                float rumble = subPass * Mathf.Exp(-t * 5.2f) * 1.10f;
                float tail = lowPass * Mathf.Exp(-t * 5.8f) * 0.65f;

                float sample = crack + boom + rumble + tail;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.8f), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Procedural_Shotgun_Blast", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateShotgunPumpClip(bool isBackStroke)
        {
            const int sampleRate = 44100;
            const float duration = 0.17f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            var rng = new System.Random(isBackStroke ? 8701 : 8702);

            float baseFreq = isBackStroke ? 880f : 640f;
            float highFreq = isBackStroke ? 2350f : 1780f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Action-bar rail slide friction followed by crisp receiver lock clack
                float slide = noise * Mathf.Exp(-t * 18f) * 0.28f;
                float clack = 0f;
                float clackStart = isBackStroke ? 0.055f : 0.045f;
                if (t >= clackStart)
                {
                    float lt = t - clackStart;
                    float env = Mathf.Exp(-lt * 48f);
                    clack = (Mathf.Sin(2f * Mathf.PI * baseFreq * lt) * 0.48f
                           + Mathf.Sin(2f * Mathf.PI * highFreq * lt) * 0.30f
                           + noise * 0.42f) * env;
                }

                data[i] = Mathf.Clamp(slide + clack, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(isBackStroke ? "Procedural_Shotgun_PumpBack" : "Procedural_Shotgun_PumpForward", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
