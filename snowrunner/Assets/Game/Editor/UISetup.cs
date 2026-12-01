using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Offroad.EditorTools
{
    /// <summary>Fonts, panel settings, procedural icons and grunge textures for the UI.</summary>
    public static class UISetup
    {
        const string Res = "Assets/Game/Resources/UI";
        const string Icons = Res + "/Icons";

        [MenuItem("Offroad/4. Setup UI")]
        public static void Run()
        {
            Directory.CreateDirectory(Icons);
            Fonts();
            Panel();
            MakeIcons();
            Grunge();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Offroad] UI assets ready.");
        }

        static void Fonts()
        {
            foreach (var n in new[] { "PTSansNarrow-Bold", "PTSansNarrow-Regular", "PTSans-Regular", "PTSans-Bold" })
            {
                string dst = $"{Res}/{n}.asset";
                if (File.Exists(dst)) continue;
                var font = AssetDatabase.LoadAssetAtPath<Font>($"Assets/Game/UI/Fonts/{n}.ttf");
                if (!font) { Debug.LogWarning("font missing " + n); continue; }
                var fa = FontAsset.CreateFontAsset(font, 64, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                fa.name = n;
                AssetDatabase.CreateAsset(fa, dst);
                if (fa.material) { fa.material.name = n + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa); }
                foreach (var tex in fa.atlasTextures) { if (tex) { tex.name = n + " Atlas"; AssetDatabase.AddObjectToAsset(tex, fa); } }
                // pre-warm Cyrillic and Latin so the first frame doesn't hitch
                fa.TryAddCharacters("АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюяABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?-+%$/()«»—–№×·'\"[]<>|", out _);
                EditorUtility.SetDirty(fa);
            }
        }

        static void Panel()
        {
            string p = $"{Res}/PanelSettings.asset";
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(p);
            if (!ps)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(ps, p);
            }
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            ps.sortingOrder = 10;
            string tss = $"{Res}/OffroadTheme.tss";
            if (!File.Exists(tss))
            {
                File.WriteAllText(tss, "VisualElement {}\n");
                AssetDatabase.ImportAsset(tss);
            }
            ps.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(tss);
            var ts = AssetDatabase.LoadAssetAtPath<PanelTextSettings>($"{Res}/TextSettings.asset");
            if (!ts)
            {
                ts = ScriptableObject.CreateInstance<PanelTextSettings>();
                AssetDatabase.CreateAsset(ts, $"{Res}/TextSettings.asset");
            }
            var main = AssetDatabase.LoadAssetAtPath<FontAsset>($"{Res}/PTSans-Regular.asset");
            if (main)
            {
                ts.defaultFontAsset = main;
                ts.fallbackFontAssets = new List<FontAsset> { AssetDatabase.LoadAssetAtPath<FontAsset>($"{Res}/PTSansNarrow-Bold.asset") };
            }
            ps.textSettings = ts;
            EditorUtility.SetDirty(ts);
            EditorUtility.SetDirty(ps);
        }

        // ---------------------------------------------------------------- SDF icon painter

        delegate float Sdf(Vector2 p);

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float Ring(Vector2 p, Vector2 c, float r, float w) => Mathf.Abs((p - c).magnitude - r) - w;

        static float Box(Vector2 p, Vector2 min, Vector2 max, float round = 0f)
        {
            Vector2 c = (min + max) * 0.5f, h = (max - min) * 0.5f - Vector2.one * round;
            Vector2 d = new Vector2(Mathf.Abs(p.x - c.x) - h.x, Mathf.Abs(p.y - c.y) - h.y);
            return new Vector2(Mathf.Max(d.x, 0), Mathf.Max(d.y, 0)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0) - round;
        }

        static float Seg(Vector2 p, Vector2 a, Vector2 b, float w)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / ba.sqrMagnitude);
            return (pa - ba * h).magnitude - w;
        }

        static float Poly(Vector2 p, params Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i], w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s *= -1f;
            }
            return s * Mathf.Sqrt(d);
        }

        static Vector2 V(float x, float y) => new Vector2(x, y);
        static float U(params float[] d) { float m = float.MaxValue; foreach (var x in d) m = Mathf.Min(m, x); return m; }
        static float Sub(float a, float b) => Mathf.Max(a, -b);

        static void Paint(string name, Sdf f, int size = 128)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color[size * size];
            float pix = 2f / size;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                float d = f(p);
                float a = Mathf.Clamp01(0.5f - d / pix);
                px[y * size + x] = new Color(1, 1, 1, a);
            }
            t.SetPixels(px);
            t.Apply();
            string path = $"{Icons}/{name}.png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }

        static float Gear(Vector2 p, float r, int teeth, float hole)
        {
            float a = Mathf.Atan2(p.y, p.x);
            float seg = Mathf.PI * 2f / teeth;
            float ang = Mathf.Repeat(a + seg * 0.5f, seg) - seg * 0.5f;
            Vector2 q = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * p.magnitude;
            float tooth = Box(q, V(r * 0.7f, -r * 0.17f), V(r * 1.25f, r * 0.17f), 0.02f);
            return Sub(U(Circle(p, Vector2.zero, r), tooth), Circle(p, Vector2.zero, hole));
        }

        static float TruckShape(Vector2 p) => U(
            Box(p, V(-0.85f, -0.3f), V(0.25f, 0.35f), 0.05f),
            Box(p, V(0.3f, -0.3f), V(0.85f, 0.15f), 0.06f),
            Poly(p, V(0.3f, 0.15f), V(0.65f, 0.15f), V(0.5f, 0.45f), V(0.3f, 0.45f)),
            Circle(p, V(-0.5f, -0.42f), 0.2f), Circle(p, V(0.55f, -0.42f), 0.2f));

        static void MakeIcons()
        {
            Paint("garage", p => Sub(U(Box(p, V(-0.72f, -0.75f), V(0.72f, 0.15f)), Poly(p, V(-0.9f, 0.1f), V(0f, 0.8f), V(0.9f, 0.1f))),
                U(Box(p, V(-0.42f, -0.75f), V(0.42f, -0.05f)))) );
            Paint("fuel", p => U(Sub(Box(p, V(-0.55f, -0.8f), V(0.25f, 0.65f), 0.08f), Box(p, V(-0.4f, 0.2f), V(0.1f, 0.5f), 0.03f)),
                Seg(p, V(0.25f, 0.45f), V(0.55f, 0.25f), 0.07f), Seg(p, V(0.55f, 0.25f), V(0.55f, -0.45f), 0.07f), Seg(p, V(0.55f, -0.45f), V(0.35f, -0.6f), 0.07f)));
            Paint("repair", p => U(Seg(p, V(-0.62f, -0.62f), V(0.2f, 0.2f), 0.13f),
                Sub(Circle(p, V(0.38f, 0.38f), 0.36f), U(Circle(p, V(0.38f, 0.38f), 0.16f), Box(p, V(0.38f, 0.28f), V(0.9f, 0.48f))))));
            Paint("loading", p => U(Sub(Box(p, V(-0.7f, -0.8f), V(0.7f, 0.05f), 0.05f), Box(p, V(-0.55f, -0.38f), V(0.55f, -0.32f))),
                Poly(p, V(-0.35f, 0.5f), V(0.35f, 0.5f), V(0.35f, 0.5f), V(0f, 0.15f)), Box(p, V(-0.12f, 0.45f), V(0.12f, 0.9f))));
            Paint("delivery", p => U(Seg(p, V(-0.55f, -0.85f), V(-0.55f, 0.8f), 0.07f),
                Poly(p, V(-0.5f, 0.8f), V(0.75f, 0.52f), V(-0.5f, 0.2f))));
            Paint("tower", p => U(Seg(p, V(-0.55f, -0.85f), V(-0.25f, 0.4f), 0.07f), Seg(p, V(0.55f, -0.85f), V(0.25f, 0.4f), 0.07f),
                Seg(p, V(-0.48f, -0.55f), V(0.38f, -0.1f), 0.05f), Seg(p, V(0.48f, -0.55f), V(-0.38f, -0.1f), 0.05f),
                Box(p, V(-0.42f, 0.35f), V(0.42f, 0.62f)), Poly(p, V(-0.55f, 0.62f), V(0f, 0.92f), V(0.55f, 0.62f))));
            Paint("upgrade", p => Gear(p, 0.6f, 8, 0.22f));
            Paint("truck", TruckShape);
            Paint("visit", p => U(Ring(p, V(-0.38f, -0.1f), 0.28f, 0.1f), Ring(p, V(0.38f, -0.1f), 0.28f, 0.1f), Box(p, V(-0.2f, 0.0f), V(0.2f, 0.2f)),
                Box(p, V(-0.55f, 0.1f), V(-0.2f, 0.55f), 0.05f), Box(p, V(0.2f, 0.1f), V(0.55f, 0.55f), 0.05f)));
            Paint("player", p => Poly(p, V(0f, 0.92f), V(0.62f, -0.75f), V(0f, -0.38f), V(-0.62f, -0.75f)));
            Paint("trailer", p => U(Box(p, V(-0.75f, -0.25f), V(0.6f, 0.3f), 0.05f), Seg(p, V(0.6f, -0.1f), V(0.9f, -0.1f), 0.06f),
                Circle(p, V(-0.35f, -0.42f), 0.2f), Circle(p, V(0.15f, -0.42f), 0.2f)));
            Paint("wheel", p => U(Ring(p, Vector2.zero, 0.68f, 0.17f), Circle(p, Vector2.zero, 0.2f),
                Seg(p, V(0, 0.2f), V(0, 0.5f), 0.07f), Seg(p, V(0, -0.2f), V(0, -0.5f), 0.07f), Seg(p, V(0.2f, 0), V(0.5f, 0), 0.07f), Seg(p, V(-0.2f, 0), V(-0.5f, 0), 0.07f)));
            Paint("engine", p => U(Box(p, V(-0.55f, -0.55f), V(0.5f, 0.35f), 0.05f), Box(p, V(-0.3f, 0.35f), V(0.2f, 0.55f)), Box(p, V(-0.45f, 0.55f), V(0.35f, 0.65f)),
                Box(p, V(0.5f, -0.25f), V(0.8f, 0.05f)), Box(p, V(-0.85f, -0.35f), V(-0.55f, 0.15f))));
            Paint("gearbox", p => U(Seg(p, V(-0.6f, 0.55f), V(-0.6f, -0.55f), 0.08f), Seg(p, V(0f, 0.55f), V(0f, -0.55f), 0.08f), Seg(p, V(0.6f, 0.55f), V(0.6f, 0f), 0.08f),
                Seg(p, V(-0.6f, 0f), V(0.6f, 0f), 0.08f), Circle(p, V(-0.6f, 0.62f), 0.14f), Circle(p, V(0f, 0.62f), 0.14f), Circle(p, V(0.6f, 0.62f), 0.14f),
                Circle(p, V(-0.6f, -0.62f), 0.14f), Circle(p, V(0f, -0.62f), 0.14f)));
            Paint("suspension", p => U(Box(p, V(-0.5f, 0.7f), V(0.5f, 0.85f)), Box(p, V(-0.5f, -0.85f), V(0.5f, -0.7f)),
                Seg(p, V(-0.4f, 0.6f), V(0.4f, 0.35f), 0.08f), Seg(p, V(0.4f, 0.35f), V(-0.4f, 0.1f), 0.08f), Seg(p, V(-0.4f, 0.1f), V(0.4f, -0.15f), 0.08f),
                Seg(p, V(0.4f, -0.15f), V(-0.4f, -0.4f), 0.08f), Seg(p, V(-0.4f, -0.4f), V(0.4f, -0.62f), 0.08f)));
            Paint("tank", p => U(Sub(Box(p, V(-0.72f, -0.55f), V(0.72f, 0.45f), 0.25f), Box(p, V(-0.5f, -0.33f), V(0.5f, 0.23f), 0.15f)),
                Box(p, V(-0.22f, 0.45f), V(0.22f, 0.65f)), Box(p, V(-0.3f, -0.15f), V(0.3f, 0.05f))));
            Paint("awd", p => U(Box(p, V(-0.75f, 0.35f), V(-0.45f, 0.85f), 0.05f), Box(p, V(0.45f, 0.35f), V(0.75f, 0.85f), 0.05f),
                Box(p, V(-0.75f, -0.85f), V(-0.45f, -0.35f), 0.05f), Box(p, V(0.45f, -0.85f), V(0.75f, -0.35f), 0.05f),
                Seg(p, V(-0.45f, 0.6f), V(0.45f, 0.6f), 0.06f), Seg(p, V(-0.45f, -0.6f), V(0.45f, -0.6f), 0.06f), Seg(p, V(0, 0.6f), V(0, -0.6f), 0.08f)));
            Paint("diff", p => U(Box(p, V(-0.85f, -0.4f), V(-0.55f, 0.4f), 0.05f), Box(p, V(0.55f, -0.4f), V(0.85f, 0.4f), 0.05f),
                Seg(p, V(-0.55f, 0f), V(0.55f, 0f), 0.08f), Seg(p, V(-0.3f, -0.4f), V(0.3f, 0.4f), 0.08f), Seg(p, V(-0.3f, 0.4f), V(0.3f, -0.4f), 0.08f)));
            Paint("handbrake", p => U(Ring(p, Vector2.zero, 0.7f, 0.09f), Seg(p, V(-0.18f, -0.42f), V(-0.18f, 0.42f), 0.09f),
                Sub(Ring(p, V(0.02f, 0.18f), 0.22f, 0.09f), Box(p, V(-0.6f, -0.2f), V(0.0f, 0.6f)))));
            Paint("winch", p => U(Sub(Circle(p, V(-0.25f, 0.1f), 0.45f), Circle(p, V(-0.25f, 0.1f), 0.15f)), Seg(p, V(-0.25f, 0.55f), V(0.55f, 0.55f), 0.06f),
                Seg(p, V(0.55f, 0.55f), V(0.55f, -0.35f), 0.06f), Sub(Ring(p, V(0.4f, -0.5f), 0.18f, 0.06f), Box(p, V(0.1f, -0.5f), V(0.4f, -0.2f)))));
            Paint("cargo", p => U(Sub(Box(p, V(-0.7f, -0.65f), V(0.7f, 0.55f), 0.05f), Box(p, V(-0.55f, -0.5f), V(0.55f, 0.4f))),
                Seg(p, V(-0.55f, -0.5f), V(0.55f, 0.4f), 0.07f), Seg(p, V(-0.55f, 0.4f), V(0.55f, -0.5f), 0.07f)));
            Paint("lock", p => U(Box(p, V(-0.55f, -0.7f), V(0.55f, 0.15f), 0.08f), Sub(Ring(p, V(0, 0.2f), 0.33f, 0.09f), Box(p, V(-0.6f, -0.5f), V(0.6f, 0.2f)))));
            Paint("check", p => U(Seg(p, V(-0.6f, 0f), V(-0.15f, -0.48f), 0.12f), Seg(p, V(-0.15f, -0.48f), V(0.65f, 0.5f), 0.12f)));
            Paint("star", p => Poly(p, V(0f, 0.9f), V(0.22f, 0.3f), V(0.86f, 0.28f), V(0.36f, -0.12f), V(0.54f, -0.76f), V(0f, -0.38f),
                V(-0.54f, -0.76f), V(-0.36f, -0.12f), V(-0.86f, 0.28f), V(-0.22f, 0.3f)));
            Paint("dot", p => Circle(p, Vector2.zero, 0.55f));
            Paint("waypoint", p => U(Ring(p, Vector2.zero, 0.6f, 0.1f), Circle(p, Vector2.zero, 0.22f)));
            Paint("water", p => U(Poly(p, V(0f, 0.85f), V(0.45f, 0.05f), V(-0.45f, 0.05f)), Circle(p, V(0, -0.2f), 0.47f)));
            Paint("arrow_left", p => Poly(p, V(0.35f, 0.7f), V(-0.4f, 0f), V(0.35f, -0.7f)));
            Paint("arrow_right", p => Poly(p, V(-0.35f, 0.7f), V(0.4f, 0f), V(-0.35f, -0.7f)));
        }

        // ---------------------------------------------------------------- grunge

        static void Grunge()
        {
            const int s = 512;
            var t = new Texture2D(s, s, TextureFormat.RGBA32, true);
            var r = new System.Random(5);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.012f, y * 0.012f) * 0.6f + Mathf.PerlinNoise(x * 0.05f + 7, y * 0.05f) * 0.3f + (float)r.NextDouble() * 0.1f;
                float scratch = Mathf.Abs(Mathf.Sin(x * 0.9f + Mathf.PerlinNoise(y * 0.02f, 0) * 30f)) > 0.995f ? 0.4f : 0f;
                float a = Mathf.Clamp01(Mathf.Pow(n, 2.2f) * 0.9f + scratch);
                t.SetPixel(x, y, new Color(1, 1, 1, a * 0.35f));
            }
            t.Apply();
            File.WriteAllBytes($"{Res}/grunge.png", t.EncodeToPNG());

            // ragged brush-stroke header strip
            const int w = 1024, h = 128;
            var b = new Texture2D(w, h, TextureFormat.RGBA32, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = (y + 0.5f) / h;
                float edgeTop = 0.86f + (Mathf.PerlinNoise(x * 0.03f, 1.5f) - 0.5f) * 0.18f;
                float edgeBot = 0.14f + (Mathf.PerlinNoise(x * 0.035f, 9.1f) - 0.5f) * 0.18f;
                float right = 1f - Mathf.Clamp01((x / (float)w - 0.82f - (Mathf.PerlinNoise(y * 0.08f, 3f) - 0.5f) * 0.1f) / 0.12f);
                float streak = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.004f, y * 0.25f);
                float a = (v > edgeBot && v < edgeTop ? 1f : 0f) * right * streak;
                b.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a)));
            }
            b.Apply();
            File.WriteAllBytes($"{Res}/brush.png", b.EncodeToPNG());

            // soft vertical gradient for panel backdrops (left side menu fade)
            var g = new Texture2D(512, 8, TextureFormat.RGBA32, false);
            for (int x = 0; x < 512; x++)
            {
                float a = Mathf.Clamp01(1f - Mathf.Pow(x / 511f, 1.6f));
                for (int y = 0; y < 8; y++) g.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            g.Apply();
            File.WriteAllBytes($"{Res}/fade_h.png", g.EncodeToPNG());
            var gv = new Texture2D(8, 256, TextureFormat.RGBA32, false);
            for (int y = 0; y < 256; y++)
            {
                float a = Mathf.Clamp01(1f - y / 255f);
                for (int x = 0; x < 8; x++) gv.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
            gv.Apply();
            File.WriteAllBytes($"{Res}/fade_v.png", gv.EncodeToPNG());
            foreach (var n in new[] { "grunge", "brush", "fade_h", "fade_v" })
            {
                string p = $"{Res}/{n}.png";
                AssetDatabase.ImportAsset(p);
                var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                imp.alphaIsTransparency = true;
                imp.wrapMode = n == "grunge" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
        }
    }
}
