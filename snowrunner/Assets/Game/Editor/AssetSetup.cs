using System.IO;
using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    public static class AssetSetup
    {
        public const string Root = "Assets/Game";
        public const string Tex = Root + "/Textures";
        public const string Mats = Root + "/Materials";
        public const string Gen = Root + "/Generated";

        [MenuItem("Offroad/Bake Particle Materials")]
        public static void BakeParticleMaterials()
        {
            const string dir = "Assets/Game/Resources/FX";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Game/Resources", "FX");
            var sh = Shader.Find("Universal Render Pipeline/Particles/Simple Lit");
            foreach (bool chunk in new[] { false, true })
            {
                string path = $"{dir}/{(chunk ? "ChunkParticle" : "SoftParticle")}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    m = new Material(sh);
                    AssetDatabase.CreateAsset(m, path);
                }
                else m.shader = sh;
                Offroad.Vehicles.ParticleFactory.Configure(m, chunk);
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Offroad/1. Setup Assets")]
        public static void Run()
        {
            Directory.CreateDirectory(Mats);
            Directory.CreateDirectory(Gen);
            ConfigureTextures();
            GenerateWaterNormal();
            GenerateFoliageTextures();
            AssetDatabase.Refresh();
            CreateGroundMaterials();
            CreateTerrainLayers();
            CreateSky();
            BakeParticleMaterials();
            AssetDatabase.SaveAssets();
            Debug.Log("[Offroad] Assets set up.");
        }

        // ------------------------------------------------------------------ textures

        static void ConfigureTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Tex }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                if (imp == null) continue;
                string n = Path.GetFileNameWithoutExtension(path);
                bool changed = false;
                if (n.EndsWith("_nor") && imp.textureType != TextureImporterType.NormalMap)
                {
                    imp.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                if ((n.EndsWith("_rough") || n.EndsWith("_ao")) && imp.sRGBTexture)
                {
                    imp.sRGBTexture = false;
                    changed = true;
                }
                if (imp.maxTextureSize != 2048 || imp.anisoLevel != 8)
                {
                    imp.maxTextureSize = 2048;
                    imp.anisoLevel = 8;
                    imp.mipmapEnabled = true;
                    imp.wrapMode = TextureWrapMode.Repeat;
                    changed = true;
                }
                if (changed) imp.SaveAndReimport();
            }
        }

        public static Texture2D T(string id, string map)
        {
            string p = $"{Tex}/{id}/{id}_{map}.jpg";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (!t) t = AssetDatabase.LoadAssetAtPath<Texture2D>(p.Replace(".jpg", ".png"));
            return t;
        }

        static void SavePng(Texture2D t, string path, bool normal = false, bool alpha = false, bool clampWrap = false)
        {
            File.WriteAllBytes(path, t.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.alphaIsTransparency = alpha;
            imp.mipmapEnabled = true;
            imp.wrapMode = clampWrap ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.anisoLevel = 4;
            if (alpha) imp.mipMapsPreserveCoverage = true;
            if (alpha) imp.alphaTestReferenceValue = 0.45f;
            imp.SaveAndReimport();
        }

        static void GenerateWaterNormal()
        {
            const int s = 512;
            string path = Gen + "/WaterNormal.png";
            if (File.Exists(path)) return;
            var h = new float[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float v = 0f, a = 1f, f = 4f;
                for (int o = 0; o < 5; o++)
                {
                    v += a * TileNoise(x / (float)s * f, y / (float)s * f, (int)f);
                    a *= 0.5f;
                    f *= 2f;
                }
                h[y * s + x] = v;
            }
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float l = h[y * s + (x + s - 1) % s], r = h[y * s + (x + 1) % s];
                float d = h[((y + s - 1) % s) * s + x], u = h[((y + 1) % s) * s + x];
                var n = new Vector3((l - r) * 3f, (d - u) * 3f, 1f).normalized;
                tex.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
            tex.Apply();
            SavePng(tex, path, normal: true);
        }

        // Tileable value noise with integer period.
        static float TileNoise(float x, float y, int period)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            float H(int i, int j)
            {
                i = ((i % period) + period) % period;
                j = ((j % period) + period) % period;
                uint k = (uint)(i * 73856093 ^ j * 19349663 ^ period * 83492791);
                k ^= k >> 13; k *= 0x5bd1e995; k ^= k >> 15;
                return (k & 0xFFFF) / 65535f;
            }
            float sx = fx * fx * (3 - 2 * fx), sy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), sx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), sx), sy);
        }

        // ------------------------------------------------------------------ foliage atlases

        static void GenerateFoliageTextures()
        {
            var rnd = new System.Random(1234);
            Leaves(Gen + "/Leaves_Maple.png", rnd, new[] { "#C4561E", "#D9822B", "#B23A1C", "#E3A33A", "#8E2F17", "#9C6B2C" }, 260, 0.062f, 5);
            Leaves(Gen + "/Leaves_Birch.png", rnd, new[] { "#E2B33C", "#D4A12A", "#EAC85A", "#B9932F", "#9DA03A" }, 420, 0.04f, 1);
            Leaves(Gen + "/Leaves_Green.png", rnd, new[] { "#5F7A35", "#4E6A2D", "#738C3E", "#6B6A2F" }, 300, 0.05f, 1);
            Needles(Gen + "/Needles_Spruce.png", rnd, new[] { "#2C3B26", "#33452B", "#273521", "#3D4E30" }, 0.055f, true);
            Needles(Gen + "/Needles_Pine.png", rnd, new[] { "#3D5230", "#4A5E35", "#55663A" }, 0.11f, false);
            Grass(Gen + "/Grass_Dry.png", rnd);
            Twigs(Gen + "/Twigs_Bare.png", rnd);
        }

        static Texture2D Blank(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, true);
            var c = new Color32[s * s];
            t.SetPixels32(c);
            return t;
        }

        static void Leaves(string path, System.Random rnd, string[] hex, int count, float size, int lobes)
        {
            if (File.Exists(path)) return;
            const int s = 1024;
            var t = Blank(s);
            var px = t.GetPixels();
            var cols = System.Array.ConvertAll(hex, Palette.Hex);
            // twig
            DrawLine(px, s, new Vector2(0.5f, 0.02f), new Vector2(0.5f, 0.75f), 0.006f, new Color(0.25f, 0.18f, 0.12f, 1));
            for (int b = 0; b < 6; b++)
            {
                float y = 0.15f + b * 0.1f;
                float side = b % 2 == 0 ? 1 : -1;
                DrawLine(px, s, new Vector2(0.5f, y), new Vector2(0.5f + side * 0.3f, y + 0.18f), 0.004f, new Color(0.25f, 0.18f, 0.12f, 1));
            }
            for (int i = 0; i < count; i++)
            {
                // cluster shape: roughly a fat ellipse
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float r = Mathf.Sqrt((float)rnd.NextDouble());
                var c = new Vector2(0.5f + Mathf.Cos(a) * r * 0.40f, 0.5f + Mathf.Sin(a) * r * 0.40f);
                var col = cols[rnd.Next(cols.Length)] * (0.8f + 0.35f * (float)rnd.NextDouble());
                col.a = 1f;
                float rot = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float sz = size * (0.7f + 0.6f * (float)rnd.NextDouble());
                DrawLeaf(px, s, c, sz, rot, col, lobes);
            }
            t.SetPixels(px);
            t.Apply();
            SavePng(t, path, alpha: true, clampWrap: true);
        }

        static void DrawLeaf(Color[] px, int s, Vector2 c, float size, float rot, Color col, int lobes)
        {
            int r = Mathf.CeilToInt(size * s * 1.2f);
            int cx = (int)(c.x * s), cy = (int)(c.y * s);
            float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                int X = cx + x, Y = cy + y;
                if (X < 0 || Y < 0 || X >= s || Y >= s) continue;
                float lx = (x * cs + y * sn) / (size * s), ly = (-x * sn + y * cs) / (size * s);
                float ang = Mathf.Atan2(ly, lx);
                float rr = Mathf.Sqrt(lx * lx + ly * ly);
                float edge = lobes > 1 ? 0.75f + 0.25f * Mathf.Abs(Mathf.Cos(ang * lobes * 0.5f)) : 1f;
                float shape = (lx * lx) / 0.36f + (ly * ly) / 1.0f;
                if (lobes > 1) shape = rr / edge;
                if (shape > 1f) continue;
                float vein = Mathf.Abs(lx) < 0.04f ? 0.75f : 1f;
                float shade = 0.85f + 0.15f * (1 - shape) ;
                var o = col * vein * shade;
                o.a = 1f;
                px[Y * s + X] = o;
            }
        }

        static void DrawLine(Color[] px, int s, Vector2 a, Vector2 b, float w, Color col)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * s * 2f);
            int rw = Mathf.CeilToInt(w * s);
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)steps);
                float tw = Mathf.Lerp(1f, 0.4f, i / (float)steps);
                int cx = (int)(p.x * s), cy = (int)(p.y * s);
                int rr = Mathf.Max(1, (int)(rw * tw));
                for (int y = -rr; y <= rr; y++)
                for (int x = -rr; x <= rr; x++)
                {
                    int X = cx + x, Y = cy + y;
                    if (X < 0 || Y < 0 || X >= s || Y >= s || x * x + y * y > rr * rr) continue;
                    px[Y * s + X] = col;
                }
            }
        }

        static void Needles(string path, System.Random rnd, string[] hex, float len, bool drooping)
        {
            if (File.Exists(path)) return;
            const int s = 1024;
            var t = Blank(s);
            var px = t.GetPixels();
            var cols = System.Array.ConvertAll(hex, Palette.Hex);
            var bark = new Color(0.22f, 0.16f, 0.11f, 1f);
            // main branch along X with side twigs, card is a spray of needles
            DrawLine(px, s, new Vector2(0.02f, 0.5f), new Vector2(0.98f, 0.5f + (drooping ? -0.08f : 0f)), 0.006f, bark);
            for (int b = 0; b < 20; b++)
            {
                float x = 0.06f + b * 0.046f;
                float y0 = 0.5f - (drooping ? 0.08f * x : 0f);
                float side = b % 2 == 0 ? 1f : -1f;
                float tl = 0.32f * (1f - x * 0.6f);
                var tip = new Vector2(x + tl * 0.55f, y0 + side * tl * 0.8f - (drooping ? 0.05f : 0f));
                DrawLine(px, s, new Vector2(x, y0), tip, 0.003f, bark);
                int n = 64;
                for (int i = 0; i < n; i++)
                {
                    float f = i / (float)n;
                    var p = Vector2.Lerp(new Vector2(x, y0), tip, f);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float ang = Mathf.Atan2(tip.y - y0, tip.x - x) + k * (0.9f + 0.3f * (float)rnd.NextDouble());
                        var q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len * (0.6f + 0.4f * (float)rnd.NextDouble()) * (1f - f * 0.4f);
                        var c = cols[rnd.Next(cols.Length)] * (0.8f + 0.3f * (float)rnd.NextDouble());
                        c.a = 1f;
                        DrawLine(px, s, p, q, 0.0038f, c);
                    }
                }
            }
            t.SetPixels(px);
            t.Apply();
            SavePng(t, path, alpha: true, clampWrap: true);
        }

        static void Grass(string path, System.Random rnd)
        {
            if (File.Exists(path)) return;
            const int s = 512;
            var t = Blank(s);
            var px = t.GetPixels();
            var cols = new[] { Palette.Hex("#9A8A4A"), Palette.Hex("#7E7A3E"), Palette.Hex("#B39C5A"), Palette.Hex("#6D7038"), Palette.Hex("#8C6E3A") };
            for (int i = 0; i < 160; i++)
            {
                float x = 0.1f + 0.8f * (float)rnd.NextDouble();
                float h = 0.45f + 0.5f * (float)rnd.NextDouble();
                float lean = ((float)rnd.NextDouble() - 0.5f) * 0.35f;
                var c = cols[rnd.Next(cols.Length)];
                c.a = 1f;
                int steps = 24;
                var prev = new Vector2(x, 0.0f);
                for (int k = 1; k <= steps; k++)
                {
                    float f = k / (float)steps;
                    var p = new Vector2(x + lean * f * f, h * f);
                    var cc = Color.Lerp(c * 0.55f, c * 1.1f, f);
                    cc.a = 1f;
                    DrawLine(px, s, prev, p, 0.0055f * (1f - f * 0.8f), cc);
                    prev = p;
                }
            }
            t.SetPixels(px);
            t.Apply();
            SavePng(t, path, alpha: true, clampWrap: true);
        }

        static void Twigs(string path, System.Random rnd)
        {
            if (File.Exists(path)) return;
            const int s = 512;
            var t = Blank(s);
            var px = t.GetPixels();
            var col = new Color(0.2f, 0.17f, 0.14f, 1f);
            void Branch(Vector2 a, float ang, float len, float w, int depth)
            {
                var b = a + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len;
                DrawLine(px, s, a, b, w, col);
                if (depth <= 0) return;
                Branch(b, ang + 0.5f + 0.3f * (float)rnd.NextDouble(), len * 0.7f, w * 0.7f, depth - 1);
                Branch(b, ang - 0.5f - 0.3f * (float)rnd.NextDouble(), len * 0.7f, w * 0.7f, depth - 1);
            }
            Branch(new Vector2(0.5f, 0.02f), Mathf.PI / 2, 0.3f, 0.012f, 5);
            t.SetPixels(px);
            t.Apply();
            SavePng(t, path, alpha: true, clampWrap: true);
        }

        // ------------------------------------------------------------------ materials

        public static Material SaveMat(Material m, string name)
        {
            string p = $"{Mats}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (existing)
            {
                existing.shader = m.shader;
                existing.CopyPropertiesFromMaterial(m);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        static void CreateGroundMaterials()
        {
            var soft = Shader.Find("Offroad/SoftGround");
            var mud = new Material(soft);
            mud.SetTexture("_BaseMap", T("brown_mud_leaves_01", "diff"));
            mud.SetTexture("_BumpMap", T("brown_mud_leaves_01", "nor"));
            mud.SetTexture("_RoughMap", T("brown_mud_leaves_01", "rough"));
            mud.SetTexture("_ChurnMap", T("brown_mud_03", "diff"));
            mud.SetTexture("_ChurnBump", T("brown_mud_03", "nor"));
            mud.SetTexture("_ChurnRough", T("brown_mud_03", "rough"));
            mud.SetFloat("_Tiling", 2.4f);
            mud.SetFloat("_ChurnTiling", 1.5f);
            mud.SetColor("_Tint", new Color(0.52f, 0.41f, 0.3f));
            mud.SetColor("_ChurnTint", new Color(0.47f, 0.37f, 0.27f));
            mud.SetColor("_PuddleColor", new Color(0.11f, 0.10f, 0.07f));
            mud.SetFloat("_WetDarken", 0.55f);
            mud.SetFloat("_NormalStrength", 1.2f);
            SaveMat(mud, "M_Mud");

            var snow = new Material(soft);
            snow.SetTexture("_BaseMap", T("snow_02", "diff"));
            snow.SetTexture("_BumpMap", T("snow_02", "nor"));
            snow.SetTexture("_RoughMap", T("snow_02", "rough"));
            snow.SetTexture("_ChurnMap", T("snow_03", "diff"));
            snow.SetTexture("_ChurnBump", T("snow_03", "nor"));
            snow.SetTexture("_ChurnRough", T("snow_03", "rough"));
            snow.SetFloat("_Tiling", 3f);
            snow.SetFloat("_ChurnTiling", 2f);
            snow.SetColor("_Tint", new Color(0.95f, 0.97f, 1f));
            snow.SetColor("_ChurnTint", new Color(0.72f, 0.68f, 0.63f));
            snow.SetColor("_PuddleColor", new Color(0.3f, 0.3f, 0.3f));
            snow.SetFloat("_WetDarken", 0.25f);
            snow.SetFloat("_Snow", 1f);
            SaveMat(snow, "M_Snow");

            var water = new Material(Shader.Find("Offroad/Water"));
            water.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Gen + "/WaterNormal.png"));
            SaveMat(water, "M_Water");

            var zone = new Material(Shader.Find("Offroad/ZoneGlow"));
            SaveMat(zone, "M_Zone");

            var fogMat = new Material(Shader.Find("Offroad/HeightFog"));
            fogMat.SetColor("_FogColor", new Color(0.60f, 0.64f, 0.66f));
            SaveMat(fogMat, "M_HeightFog");
        }

        // ------------------------------------------------------------------ terrain layers

        public static readonly (string name, string id, float tile, float smooth, SurfaceType surface)[] Layers =
        {
            ("Grass", "grass_ground", 4.5f, 0.05f, SurfaceType.Grass),
            ("Leaves", "forest_leaves_03", 3.5f, 0.05f, SurfaceType.Grass),
            ("DirtRoad", "rocky_trail_02", 4f, 0.1f, SurfaceType.Dirt),
            ("Mud", "brown_mud_leaves_01", 2.6f, 0.35f, SurfaceType.Dirt),
            ("Rock", "mossy_rock", 6f, 0.15f, SurfaceType.Rock),
            ("Gravel", "gravel_road", 3f, 0.1f, SurfaceType.Gravel),
            ("Snow", "snow_02", 4f, 0.3f, SurfaceType.Snow),
            ("Soil", "forest_ground_04", 4f, 0.1f, SurfaceType.Dirt),
        };

        static void CreateTerrainLayers()
        {
            Directory.CreateDirectory(Root + "/Terrain");
            foreach (var l in Layers)
            {
                string p = $"{Root}/Terrain/TL_{l.name}.terrainlayer";
                var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(p);
                bool create = tl == null;
                if (create) tl = new TerrainLayer();
                tl.diffuseTexture = T(l.id, "diff");
                tl.normalMapTexture = T(l.id, "nor");
                tl.tileSize = new Vector2(l.tile, l.tile);
                tl.smoothness = l.smooth;
                tl.metallic = 0f;
                tl.normalScale = 1f;
                if (l.name == "Mud") tl.diffuseRemapMax = new Vector4(0.8f, 0.74f, 0.68f, 1f);
                if (create) AssetDatabase.CreateAsset(tl, p);
                else EditorUtility.SetDirty(tl);
            }
        }

        static void CreateSky()
        {
            string hdr = Root + "/Sky/kloofendal_overcast_puresky_4k.hdr";
            var imp = (TextureImporter)AssetImporter.GetAtPath(hdr);
            if (imp != null && imp.textureShape != TextureImporterShape.TextureCube)
            {
                imp.textureShape = TextureImporterShape.TextureCube;
                imp.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                imp.maxTextureSize = 4096;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(hdr);
            var sky = new Material(Shader.Find("Skybox/Cubemap"));
            sky.SetTexture("_Tex", cube);
            sky.SetFloat("_Exposure", 1.05f);
            sky.SetColor("_Tint", new Color(0.52f, 0.53f, 0.55f));
            sky.SetFloat("_Rotation", 40f);
            SaveMat(sky, "M_Sky");
        }
    }
}
