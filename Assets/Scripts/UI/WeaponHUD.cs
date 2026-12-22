using static Until5AM.UI.HudInk;
using Until5AM.Player;
using Until5AM.Weapons;
using Until5AM.World;
using UnityEngine;

namespace Until5AM.UI
{
    /// <summary>
    /// Self-contained FPS HUD showing crosshair, hitmarker, pickup prompt ([E]),
    /// bottom-left player health bar & crouch stance indicator, screen-edge damage/low-HP vignette,
    /// death & respawn overlay, bottom-right ammo panel, and compact control hints.
    /// Requires no external Canvas or Font setup.
    /// </summary>
    public class WeaponHUD : MonoBehaviour
    {
        [SerializeField] private PlayerWeaponInteractor interactor;
        [SerializeField] private FirstPersonController playerController;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private bool showControlHints = true;

        private Texture2D _ink;
        private Texture2D _vignetteTex;
        private Texture2D _bloodSplatTex;
        private float _displayedHealthTrail = 1f;

        private void Awake()
        {
            if (interactor == null) interactor = GetComponent<PlayerWeaponInteractor>();
            if (playerController == null) playerController = GetComponent<FirstPersonController>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();
        }

        private void Update()
        {
            if (playerHealth != null)
            {
                float hp01 = playerHealth.HealthNormalized;
                if (hp01 > _displayedHealthTrail)
                {
                    _displayedHealthTrail = hp01;
                }
                else
                {
                    _displayedHealthTrail = Mathf.MoveTowards(_displayedHealthTrail, hp01, Time.deltaTime * 0.45f);
                }
            }
        }

        private void OnDestroy()
        {
            if (_ink != null) Destroy(_ink);
            if (_vignetteTex != null) Destroy(_vignetteTex);
            if (_bloodSplatTex != null) Destroy(_bloodSplatTex);
        }

        private void OnGUI()
        {
            if (interactor == null && playerHealth == null) return;
            bool dead = playerHealth != null && playerHealth.IsDead;
            if (!dead && Event.current.type != EventType.Repaint) return;
            if (_ink == null) _ink = MakeInk();
            if (_vignetteTex == null) _vignetteTex = BuildRadialVignetteTexture(128);
            if (_bloodSplatTex == null) _bloodSplatTex = BuildBloodSplatTexture(64);

            DrawHealthVignette();
            DrawBloodSpitScreenSplatter();

            using var frame = new Frame(810);
            float cx = frame.Width / 2, cy = frame.Height / 2;
            if (dead)
            {
                DrawDeathOverlay(cx, cy);
                return;
            }

            bool crouching = playerController != null && playerController.IsCrouching;
            GunWeapon gun = interactor != null ? interactor.EquippedGun : null;
            if (interactor != null)
            {
                DrawReticle(cx, cy, gun, crouching);
                DrawInteraction(cx, cy + 55);
                DrawToast(cx, cy + 111, interactor.AmmoToastText, interactor.AmmoToastAlpha);
                DrawToast(cx, cy + 148, interactor.DropToastText, interactor.DropToastAlpha);
            }

            if (playerHealth != null) DrawVitals(40, frame.Height - 102, crouching);
            if (gun != null) DrawAmmo(frame.Width - 40, frame.Height - 102, gun);
            if (showControlHints) DrawHints(gun != null);
        }

        private void DrawReticle(float x, float y, GunWeapon gun, bool crouching)
        {
            if (!interactor.IsDrinking && (gun == null || !gun.IsAiming))
            {
                Fill(x - 2, y - 2, 4, 4, Color.black);
                Fill(x - 1, y - 1, 2, 2, Bone);
                if (gun != null)
                {
                    float gap = (crouching ? 4 : 6) + interactor.CrosshairBloom;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float offset = side * (gap + 4);
                        Fill(x + offset - 5, y - 2, 10, 4, new Color(0, 0, 0, .65f));
                        Fill(x + offset - 4, y - 1, 8, 2, Bone);
                    }
                    Fill(x - 2, y + gap - 1, 4, 9, Color.black);
                    Fill(x - 1, y + gap, 2, 7, Bone);
                }
            }

            if (interactor.HitmarkerAlpha <= .01f) return;
            Color hit = Red;
            hit.a = interactor.HitmarkerAlpha;
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                    Line(x + i * 6, y + j * 6, i * 7, j * 7, 3, hit);
        }

        private void DrawInteraction(float x, float y)
        {
            var drink = interactor.HoveredHealthDrink;
            var gun = interactor.HoveredPickupGun;
            var door = interactor.HoveredDoor;
            string action;
            if (interactor.IsDrinking)
            {
                var item = interactor.ActiveDrinkItem;
                action = item != null ? $"Drinking {item.ItemName}..." : "Drinking...";
                GUI.DrawTexture(new Rect(x - 174, y, 348, 52), _ink);
                Text(x - 145, y + 3, 290, 30, action, 17, Bone);
                Fill(x - 130, y + 35, 260, 3, Track);
                Fill(x - 130, y + 35, 260 * interactor.DrinkProgress01, 3, Brass);
                return;
            }
            if (drink != null)
            {
                bool full = playerHealth != null && playerHealth.CurrentHealth >= playerHealth.MaxHealth - .01f;
                string effect = full ? "HP FULL" : $"+{Mathf.RoundToInt(drink.HealAmount)} HP";
                action = $"Drink {drink.ItemName}   /   {effect}";
            }
            else if (gun != null) action = $"Pick up {gun.WeaponName}";
            else if (door != null) action = (door.IsOpen ? "Close " : "Open ") + door.DoorDisplayName;
            else return;

            GUI.DrawTexture(new Rect(x - 190, y, 380, 46), _ink);
            Fill(x - 152, y + 10, 26, 26, new Color32(152, 26, 26, 255));
            Text(x - 152, y + 10, 26, 26, "E", 17, Bone);
            Text(x - 114, y, 267, 46, action, 17, Bone, TextAnchor.MiddleLeft);
        }

        private void DrawToast(float x, float y, string message, float alpha)
        {
            if (alpha <= .01f || string.IsNullOrEmpty(message)) return;
            Color old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(new Rect(x - 190, y, 380, 36), _ink);
            Text(x - 158, y, 316, 36, message, 15, Brass);
            GUI.color = old;
        }

        private void DrawVitals(float x, float y, bool crouching)
        {
            float hp = playerHealth.HealthNormalized;
            bool critical = playerHealth.IsLowHealth;
            Color pulse = Red;
            if (critical) pulse.a = .78f + .22f * Mathf.Sin(Time.time * 8);
            GUI.DrawTexture(new Rect(x - 40, y - 12, 320, 98), _ink);
            // ECG trace
            Line(x, y + 29, 12, 0, 3, pulse);
            Line(x + 12, y + 29, 5, -9, 3, pulse);
            Line(x + 17, y + 20, 6, 20, 3, pulse);
            Line(x + 23, y + 40, 7, -34, 3, pulse);
            Line(x + 30, y + 6, 7, 23, 3, pulse);
            Line(x + 37, y + 29, 13, 0, 3, pulse);
            Text(x + 58, y, 78, 48, Mathf.CeilToInt(playerHealth.CurrentHealth).ToString(), 39,
                critical ? Red : Bone, TextAnchor.MiddleLeft);
            Text(x + 138, y + 15, 99, 26, $"/ {Mathf.RoundToInt(playerHealth.MaxHealth)} HP", 16, Ash, TextAnchor.MiddleRight);
            for (int i = 0; i < 10; i++)
            {
                float left = x + i * 24;
                Fill(left, y + 52, 21, 9, Track);
                Fill(left, y + 52, 21 * Mathf.Clamp01(_displayedHealthTrail * 10 - i), 9, Bone);
                Fill(left, y + 52, 21 * Mathf.Clamp01(hp * 10 - i), 9, pulse);
            }
            if (critical || crouching)
            {
                string status = critical && crouching ? "CRITICAL   /   CROUCHING" : critical ? "CRITICAL" : "CROUCHING";
                Text(x, y - 34, 240, 24, status, 15, critical ? Red : Bone, TextAnchor.MiddleLeft);
            }
        }

        private void DrawAmmo(float right, float y, GunWeapon gun)
        {
            int count = gun.CurrentAmmo;
            bool reserve = gun.InfiniteReserveAmmo || gun.ReserveAmmo > 0;
            Color tint = gun.IsReloading ? Brass : count == 0 ? Red : count <= 2 ? Brass : Bone;
            GUI.DrawTexture(new Rect(right - 302, y - 12, 342, 98), _ink);
            string weapon = gun.WeaponName.ToUpperInvariant();
            Text(right - 260, y, 260, 21, weapon, 15, Ash, TextAnchor.MiddleRight);
            string stock = gun.InfiniteReserveAmmo ? "INF" : gun.ReserveAmmo.ToString("00");
            Text(right - 130, y + 18, 68, 52, count.ToString("00"), 43, tint, TextAnchor.MiddleRight);
            Text(right - 54, y + 32, 54, 31, "/ " + stock, 18, Ash, TextAnchor.MiddleRight);

            int slots = Mathf.Clamp(gun.MagazineSize, 1, 12);
            int loaded = Mathf.CeilToInt(count * slots / (float)Mathf.Max(1, gun.MagazineSize));
            for (int i = 0; i < slots; i++)
            {
                float x = right - 146 - (slots - i) * 10;
                Color c = i < loaded ? tint : Track;
                Fill(x + 1, y + 34, 4, 4, c);
                Fill(x, y + 38, 6, 14, c);
                Fill(x, y + 54, 6, 2, c);
            }
            if (gun.IsReloading || count == 0)
            {
                string state = gun.IsReloading ? "RELOADING..." : reserve ? "[R]  RELOAD" : "OUT OF AMMO";
                Text(right - 240, y - 34, 240, 24, state, 16, tint, TextAnchor.MiddleRight);
            }
        }

        private void DrawHints(bool armed)
        {
            bool debug = playerHealth != null && playerHealth.DebugTestKeysEnabled;
            GUI.DrawTexture(new Rect(0, 14, 396, debug ? 86 : 66), _ink);
            Fill(33, 29, 3, debug ? 56 : 36, Red);
            Text(46, 27, 315, 20, "WASD Move   Shift Sprint   C / Ctrl Crouch   Space Jump", 13, Bone, TextAnchor.MiddleLeft);
            Text(46, 47, 315, 20, armed ? "LMB Fire   RMB Aim   R Reload   G Drop   Esc Unlock" : "E   Pick up weapon / interact", 13, Ash, TextAnchor.MiddleLeft);
            if (debug) Text(46, 67, 315, 20, "F8 Damage (-20 HP)   F9 Heal (+25 HP)", 12, Ash, TextAnchor.MiddleLeft);
        }

        private void DrawHealthVignette()
        {
            if (playerHealth == null || _vignetteTex == null) return;

            float dmgAlpha = playerHealth.DamageFlashAlpha;
            float lowHpAlpha = 0f;
            if (playerHealth.IsLowHealth)
            {
                float severity = 1f - Mathf.Clamp01(playerHealth.HealthNormalized / Mathf.Max(0.01f, playerHealth.LowHealthThreshold));
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(4.0f, 8.5f, severity));
                lowHpAlpha = Mathf.Lerp(0.18f, 0.58f, severity) * (0.65f + 0.35f * pulse);
            }

            float redAlpha = Mathf.Clamp01(Mathf.Max(dmgAlpha * 0.78f, lowHpAlpha));
            if (redAlpha > 0.005f)
            {
                Color prev = GUI.color;
                GUI.color = new Color(0.75f, 0.04f, 0.05f, redAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignetteTex);
                GUI.color = prev;
            }

            float healAlpha = playerHealth.HealFlashAlpha * 0.35f;
            if (healAlpha > 0.005f)
            {
                Color prev = GUI.color;
                GUI.color = new Color(0.15f, 0.85f, 0.45f, healAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignetteTex);
                GUI.color = prev;
            }
        }

        private void DrawBloodSpitScreenSplatter()
        {
            if (playerHealth == null || _bloodSplatTex == null) return;
            float alpha = playerHealth.BloodSplatterAlpha;
            if (alpha <= 0.01f) return;

            float dripProgress = playerHealth.BloodSplatterProgress01;
            var rng = new System.Random(playerHealth.BloodSplatterSeed == 0 ? 777 : playerHealth.BloodSplatterSeed);

            Color prev = GUI.color;
            // Draw 11 organic dark-crimson blood droplets/splotches slowly dripping down the screen
            for (int i = 0; i < 11; i++)
            {
                float nx = (float)rng.NextDouble();
                float ny = (float)rng.NextDouble() * 0.82f;
                float size = Mathf.Lerp(54f, 175f, (float)rng.NextDouble()) * (Screen.height / 720f);
                float dripSpeed = Mathf.Lerp(26f, 88f, (float)rng.NextDouble());
                float shade = Mathf.Lerp(0.32f, 0.62f, (float)rng.NextDouble());

                float px = nx * Screen.width - size * 0.5f;
                float py = ny * Screen.height - size * 0.5f + dripProgress * dripSpeed;

                GUI.color = new Color(shade, 0.01f, 0.01f, alpha * 0.78f);
                GUI.DrawTexture(new Rect(px, py, size, size * (1.0f + dripProgress * 0.25f)), _bloodSplatTex);
            }
            GUI.color = prev;
        }

        private static Texture2D BuildBloodSplatTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float angle = Mathf.Atan2(dy, dx);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // Organic ragged splatter edge using harmonic lobes
                    float lobe = 0.74f + 0.14f * Mathf.Sin(angle * 5f) + 0.09f * Mathf.Cos(angle * 9f + 1.2f);
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(lobe * 0.65f, lobe, r));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, true);
            return tex;
        }

        private void DrawDeathOverlay(float cx, float cy)
        {
            float fade = Mathf.Clamp01(playerHealth.DeathElapsed / .55f);
            Fill(0, 0, cx * 2, cy * 2, new Color(.035f, .006f, .006f, .88f * fade));
            Color old = GUI.color;
            GUI.color = new Color(1, 1, 1, fade);
            Fill(cx - 176, cy - 27, 352, 2, new Color(.55f, .08f, .07f));
            Text(cx - 300, cy - 131, 600, 100, "YOU DIED", 78, Red);
            if (!string.IsNullOrEmpty(playerHealth.DeathSurvivedTimeText))
                Text(cx - 260, cy - 20, 520, 38, "SURVIVED UNTIL   " + playerHealth.DeathSurvivedTimeText, 19, Bone);

            bool restart = playerHealth.RestartSceneOnDeath;
            bool busy = restart && playerHealth.IsRestarting;
            string hint = busy ? "Restarting..." : "Press R or Enter to " + (restart ? "restart" : "respawn");
            if (!busy && restart && playerHealth.AutoRestartOnDeath)
                hint = $"Restarting in {Mathf.CeilToInt(playerHealth.AutoRestartRemaining)}s   /   R or Enter to restart now";
            Text(cx - 300, cy + 18, 600, 28, hint, 16, Ash);
            if (!busy)
            {
                Rect button = new Rect(cx - 121, cy + 66, 242, 50);
                bool hover = button.Contains(Event.current.mousePosition);
                Fill(button.x, button.y, button.width, button.height, hover ? Red : new Color32(119, 21, 20, 255));
                Text(button.x, button.y, button.width, button.height, restart ? "RESTART GAME" : "RESPAWN", 18, Bone);
                if (GUI.Button(button, GUIContent.none, GUIStyle.none))
                {
                    if (restart) playerHealth.RestartGame();
                    else playerHealth.Respawn();
                }
            }
            GUI.color = old;
        }

        private static Texture2D BuildRadialVignetteTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float edge = Mathf.Clamp01((dist - 0.52f) / 0.82f);
                    float alpha = edge * edge;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

    }
}
