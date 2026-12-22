using UnityEngine;

namespace Until5AM.UI
{
    internal static class HudInk
    {
        internal static readonly Color Bone = new Color32(243, 235, 215, 255);
        internal static readonly Color Ash = new Color32(197, 190, 177, 255);
        internal static readonly Color Red = new Color32(233, 56, 49, 255);
        internal static readonly Color Brass = new Color32(246, 184, 103, 255);
        internal static readonly Color Track = new Color32(91, 83, 78, 200);
        private static GUIStyle label;
        private static readonly GUIContent content = new GUIContent();

        // Keep the reticle aligned with the camera even on ultrawide displays.
        internal readonly struct Frame : System.IDisposable
        {
            private readonly Matrix4x4 previous;
            internal readonly float Width, Height;

            internal Frame(float referenceHeight)
            {
                previous = GUI.matrix;
                float scale = Mathf.Min(Screen.width / 960f, Screen.height / referenceHeight);
                Width = Screen.width / scale;
                Height = Screen.height / scale;
                GUI.matrix = previous * Matrix4x4.Scale(new Vector3(scale, scale, 1));
            }

            public void Dispose() => GUI.matrix = previous;
        }

        internal static void Fill(float x, float y, float w, float h, Color color)
        {
            if (w <= 0 || h <= 0) return;
            Color old = GUI.color;
            GUI.color *= color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = old;
        }

        internal static void Line(float x, float y, float dx, float dy, float thickness, Color color)
        {
            Matrix4x4 old = GUI.matrix;
            // Rotate in HUD coordinates before applying the frame's screen scale.
            var rotation = Quaternion.AngleAxis(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, Vector3.forward);
            GUI.matrix = old * Matrix4x4.TRS(new Vector3(x, y, 0), rotation, Vector3.one);
            Fill(-.5f, -thickness / 2, Mathf.Sqrt(dx * dx + dy * dy) + 1, thickness, color);
            GUI.matrix = old;
        }

        internal static void Text(float x, float y, float width, float height, string value,
            int size, Color color, TextAnchor align = TextAnchor.MiddleCenter)
        {
            label ??= new GUIStyle { fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };
            label.alignment = align;
            label.fontSize = size;
            content.text = value;
            float needed = label.CalcSize(content).x;
            if (needed > width) label.fontSize = Mathf.Max(10, Mathf.FloorToInt(size * width / needed));
            label.normal.textColor = Color.black;
            GUI.Label(new Rect(x + 1, y + 2, width, height), content, label);
            label.normal.textColor = color;
            GUI.Label(new Rect(x, y, width, height), content, label);
        }

        // A dry, torn ink edge shared by the clock, equipment and interaction strips.
        internal static Texture2D MakeInk()
        {
            const int w = 256, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var random = new System.Random(501);
            for (int y = 0; y < h; y++)
            {
                float inset = (float)random.NextDouble() * 9;
                for (int x = 0; x < w; x++)
                {
                    float edge = Mathf.Clamp01((Mathf.Min(x, w - 1 - x) - inset) / 15f);
                    float grain = (float)random.NextDouble();
                    float opacity = edge * Mathf.Clamp01(Mathf.Min(y, h - 1 - y) / 5f - grain * .3f);
                    tex.SetPixel(x, y, new Color(.045f, .036f, .032f, opacity * (.76f + grain * .18f)));
                }
            }
            tex.Apply(false, true);
            return tex;
        }
    }
}
