using UnityEngine;

namespace WhosWatching
{
    // Procedural, cached HUD textures (white, tinted with GUI.color). Built once, never per frame.
    public static class HudTextures
    {
        static Texture2D vignette, ring, eye, arrow, dot;

        public static Texture2D Vignette => vignette ? vignette : vignette = Build(128, 128, 1, (u, v) =>
        {
            // Elliptical when stretched to the screen; the centre ~60% stays fully clear.
            float d = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.InverseLerp(0.62f, 1.3f, d);
            return Mathf.Pow(Mathf.Clamp01(a), 1.35f);
        });

        public static Texture2D Ring => ring ? ring : ring = Build(64, 64, 4, (u, v) =>
        {
            float d = Mathf.Sqrt(u * u + v * v);
            return Mathf.Abs(d - 0.82f) < 0.13f ? 1f : 0f;
        });

        public static Texture2D Dot => dot ? dot : dot = Build(32, 32, 4, (u, v) => u * u + v * v < 0.9f ? 1f : 0f);

        // An open eye: almond outline plus a pupil.
        public static Texture2D Eye => eye ? eye : eye = Build(64, 40, 4, (u, v) =>
        {
            float lid = 0.95f * (1f - u * u);              // almond half-height at x
            float ay = Mathf.Abs(v);
            bool outline = ay < lid && ay > lid - 0.22f && Mathf.Abs(u) < 0.97f;
            bool pupil = u * u * 2.6f + v * v < 0.30f;
            return outline || pupil ? 1f : 0f;
        });

        // Arrowhead pointing up. Texture row 0 is drawn at the bottom, so +v is up on screen.
        public static Texture2D Arrow => arrow ? arrow : arrow = Build(64, 64, 4, (u, v) =>
        {
            Vector2 p = new(u, v), apex = new(0, 0.9f), right = new(0.72f, -0.6f), left = new(-0.72f, -0.6f), notch = new(0, -0.18f);
            return InTri(p, apex, right, notch) || InTri(p, apex, notch, left) ? 1f : 0f;
        });

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
        static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);

        // u,v in [-1,1]; `samples` per axis for antialiasing.
        static Texture2D Build(int w, int h, int samples, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float sum = 0;
                    for (int sy = 0; sy < samples; sy++)
                        for (int sx = 0; sx < samples; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / samples) / w) * 2f - 1f;
                            float v = ((y + (sy + 0.5f) / samples) / h) * 2f - 1f;
                            sum += alpha(u, v);
                        }
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(sum / (samples * samples)) * 255);
                    px[y * w + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return tex;
        }

        public static void DrawTinted(Rect r, Texture2D tex, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        public static void DrawRotated(Rect r, Texture2D tex, Color c, float degrees)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(degrees, r.center);
            DrawTinted(r, tex, c);
            GUI.matrix = m;
        }
    }

    public static class HudMath
    {
        // Screen position in GUI space (y down) → whether it's off-screen, where to draw an edge marker,
        // and the marker's clockwise angle from "up" (0 = up, 90 = right, 180 = down).
        // `behind` = the point is behind the camera (WorldToScreenPoint z < 0), which mirrors x/y.
        public static bool EdgeClamp(Vector2 screen, bool behind, Vector2 size, float margin, out Vector2 position, out float angle)
        {
            Vector2 c = size * 0.5f;
            Vector2 d = screen - c;
            if (behind) d = -d;
            if (d.sqrMagnitude < 0.0001f) d = new Vector2(0, 1); // dead behind: point down/back
            angle = Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg;
            bool off = behind || screen.x < margin || screen.x > size.x - margin || screen.y < margin || screen.y > size.y - margin;
            if (!off) { position = screen; return false; }
            float hx = Mathf.Max(1, c.x - margin), hy = Mathf.Max(1, c.y - margin);
            float k = Mathf.Min(hx / Mathf.Max(0.0001f, Mathf.Abs(d.x)), hy / Mathf.Max(0.0001f, Mathf.Abs(d.y)));
            position = c + d * k;
            return true;
        }

        // GUI-space projection of a world point for the given camera.
        public static Vector2 ToGui(Camera cam, Vector3 world, out bool behind)
        {
            Vector3 s = cam.WorldToScreenPoint(world);
            behind = s.z < 0;
            return new Vector2(s.x / GameUI.Scale, (Screen.height - s.y) / GameUI.Scale);
        }
    }
}
