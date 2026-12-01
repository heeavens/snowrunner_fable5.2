using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Procedural vegetation: conifers built from drooping needle-spray cards in whorls, broadleaf
    /// trees from leaf-cluster cards around a crown with sphere-bent normals, bare swamp trees,
    /// bushes and grass tufts. Vertex colour: R wind flexibility, G ambient occlusion, B wind phase.
    /// </summary>
    public static class TreeGenerator
    {
        const string Dir = "Assets/Game/Generated/Vegetation";

        class MB
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector4> t = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int>[] sub = { new List<int>(), new List<int>() };

            public int Add(Vector3 p, Vector3 nrm, Vector2 u, Color col, Vector3 tan)
            {
                v.Add(p);
                n.Add(nrm.normalized);
                uv.Add(u);
                c.Add(col);
                t.Add(new Vector4(tan.x, tan.y, tan.z, 1f));
                return v.Count - 1;
            }

            public void Tri(int s, int a, int b, int d) { sub[s].Add(a); sub[s].Add(b); sub[s].Add(d); }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetTangents(t);
                m.SetUVs(0, uv);
                m.SetColors(c);
                m.subMeshCount = 2;
                m.SetTriangles(sub[0], 0);
                m.SetTriangles(sub[1], 1);
                m.RecalculateBounds();
                return m;
            }
        }

        // ---------------------------------------------------------------- primitives

        static void Trunk(MB mb, Vector3 a, Vector3 b, float ra, float rb, int sides, float flexA, float flexB, float phase, float uvScale = 1f)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 fwd = Vector3.Cross(axis, side);
            float len = Vector3.Distance(a, b);
            int baseIdx = mb.v.Count;
            for (int ring = 0; ring < 2; ring++)
            {
                Vector3 c = ring == 0 ? a : b;
                float r = ring == 0 ? ra : rb;
                for (int i = 0; i <= sides; i++)
                {
                    float ang = i / (float)sides * Mathf.PI * 2f;
                    Vector3 dir = side * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                    mb.Add(c + dir * r, dir, new Vector2(i / (float)sides * uvScale * 2f, ring * len / 2f * uvScale),
                        new Color(ring == 0 ? flexA : flexB, 0.75f + ring * 0.25f, phase, 1f), Vector3.Cross(axis, dir));
                }
            }
            for (int i = 0; i < sides; i++)
            {
                int a0 = baseIdx + i, a1 = a0 + 1, b0 = baseIdx + sides + 1 + i, b1 = b0 + 1;
                mb.Tri(0, a0, b0, a1);
                mb.Tri(0, a1, b0, b1);
            }
        }

        /// <summary>A foliage card: quad from 'root' along 'dir', bending down with 'droop'.</summary>
        static void Card(MB mb, Vector3 root, Vector3 dir, Vector3 up, float length, float width, float droop,
            Vector3 crownCentre, float normalBend, float flexRoot, float phase, float ao, bool sprayFromEdge)
        {
            dir.Normalize();
            Vector3 right = Vector3.Cross(up, dir).normalized;
            Vector3 cardUp = Vector3.Cross(dir, right).normalized;
            int segs = 3;
            int start = mb.v.Count;
            for (int s = 0; s <= segs; s++)
            {
                float f = s / (float)segs;
                Vector3 p = root + dir * (length * f) - Vector3.up * (droop * f * f);
                for (int k = 0; k < 2; k++)
                {
                    float off = (k == 0 ? -0.5f : 0.5f) * width;
                    Vector3 pos = p + right * off;
                    Vector3 nCard = cardUp;
                    Vector3 nSphere = (pos - crownCentre).normalized;
                    Vector3 nrm = Vector3.Lerp(nCard, nSphere, normalBend).normalized;
                    Vector2 uv = sprayFromEdge ? new Vector2(f, k) : new Vector2(k, f);
                    float flex = Mathf.Lerp(flexRoot, 1f, f);
                    mb.Add(pos, nrm, uv, new Color(flex, Mathf.Lerp(ao, 1f, f * 0.6f), phase, 1f), dir);
                }
            }
            for (int s = 0; s < segs; s++)
            {
                int a = start + s * 2, b = a + 1, c = a + 2, d = a + 3;
                mb.Tri(1, a, c, b);
                mb.Tri(1, b, c, d);
            }
        }

        /// <summary>Leaf cluster quad centred at p facing a random direction.</summary>
        static void Cluster(MB mb, Vector3 p, float size, Vector3 crownCentre, System.Random r, float flex, float phase, float ao)
        {
            Vector3 n0 = new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() * 0.6f, (float)r.NextDouble() - 0.5f).normalized;
            if (n0.sqrMagnitude < 0.01f) n0 = Vector3.up;
            Vector3 right = Vector3.Cross(Vector3.up, n0);
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(n0, right).normalized;
            float rot = (float)r.NextDouble() * Mathf.PI * 2f;
            Vector3 rr = right * Mathf.Cos(rot) + up * Mathf.Sin(rot), uu = Vector3.Cross(n0, rr);
            int s = mb.v.Count;
            for (int k = 0; k < 4; k++)
            {
                float x = (k == 1 || k == 2) ? 0.5f : -0.5f, y = k >= 2 ? 0.5f : -0.5f;
                Vector3 pos = p + (rr * x + uu * y) * size;
                Vector3 nrm = Vector3.Lerp(n0, (pos - crownCentre).normalized, 0.8f);
                mb.Add(pos, nrm, new Vector2(x + 0.5f, y + 0.5f), new Color(flex, ao, phase, 1f), rr);
            }
            mb.Tri(1, s, s + 2, s + 1);
            mb.Tri(1, s, s + 3, s + 2);
        }

        // ---------------------------------------------------------------- species

        static Mesh Conifer(string name, int lod, bool pine, int seed)
        {
            var r = new System.Random(seed);
            var mb = new MB();
            float H = pine ? 21f : 18f;
            Trunk(mb, Vector3.zero, Vector3.up * H, pine ? 0.32f : 0.36f, 0.05f, lod == 0 ? 9 : 6, 0f, 0.35f, 0f, 1f);
            float crownStart = pine ? H * 0.55f : 1.6f;
            int whorls = lod == 0 ? (pine ? 12 : 26) : lod == 1 ? (pine ? 7 : 13) : (pine ? 4 : 6);
            for (int w = 0; w < whorls; w++)
            {
                float f = w / (float)(whorls - 1);
                float y = Mathf.Lerp(crownStart, H - 0.6f, f);
                float len = pine ? Mathf.Lerp(3.2f, 1.0f, f) : Mathf.Lerp(4.6f, 0.7f, Mathf.Pow(f, 0.85f));
                int n = lod == 2 ? 5 : (pine ? 8 : 9);
                float baseAng = (float)r.NextDouble() * 360f;
                for (int i = 0; i < n; i++)
                {
                    float ang = (baseAng + i * 360f / n + (float)r.NextDouble() * 20f) * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Cos(ang), pine ? 0.25f : -0.12f, Mathf.Sin(ang));
                    float width = len * (pine ? 0.95f : 0.9f) * (lod == 2 ? 1.5f : 1f);
                    float ph = (float)r.NextDouble();
                    float ao = Mathf.Lerp(0.35f, 0.9f, f);
                    Card(mb, new Vector3(0, y, 0), dir, Vector3.up, len, width, pine ? 0.2f : len * 0.24f,
                        new Vector3(0, y - 1f, 0), 0.5f, 0.15f, ph, ao, true);
                    if (lod < 2)
                    {
                        // crossed card for volume: same branch, rolled 90 degrees
                        Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                        Card(mb, new Vector3(0, y, 0), dir, side, len * 0.9f, width * 0.7f, pine ? 0.2f : len * 0.24f,
                            new Vector3(0, y - 1f, 0), 0.6f, 0.15f, ph, ao * 0.9f, true);
                    }
                }
            }
            return mb.Build(name + "_LOD" + lod);
        }

        static Mesh Broadleaf(string name, int lod, bool birch, int seed)
        {
            var r = new System.Random(seed);
            var mb = new MB();
            float H = birch ? 15f : 13f;
            float crownR = birch ? 3.2f : 4.8f, crownH = birch ? 8.5f : 8f;
            Vector3 cc = new Vector3(0, H - crownH * 0.55f, 0);
            Trunk(mb, Vector3.zero, Vector3.up * (H * 0.72f), birch ? 0.24f : 0.4f, 0.14f, lod == 0 ? 8 : 6, 0f, 0.2f, 0f);
            int nb = lod == 2 ? 2 : 4;
            for (int b = 0; b < nb; b++)
            {
                float ang = b * Mathf.PI * 2f / nb + 0.3f;
                Vector3 s = Vector3.up * (H * (0.45f + 0.1f * b / nb));
                Vector3 e = cc + new Vector3(Mathf.Cos(ang) * crownR * 0.6f, crownH * 0.25f, Mathf.Sin(ang) * crownR * 0.6f);
                Trunk(mb, s, e, birch ? 0.09f : 0.14f, 0.04f, 5, 0.15f, 0.5f, (float)r.NextDouble());
            }
            int clusters = lod == 0 ? 150 : lod == 1 ? 60 : 18;
            for (int i = 0; i < clusters; i++)
            {
                Vector3 d = new Vector3((float)r.NextDouble() * 2 - 1, (float)r.NextDouble() * 2 - 1, (float)r.NextDouble() * 2 - 1);
                if (d.sqrMagnitude > 1f) { i--; continue; }
                d = d.normalized * Mathf.Pow((float)r.NextDouble(), 0.35f);
                Vector3 p = cc + new Vector3(d.x * crownR, d.y * crownH * 0.5f, d.z * crownR);
                float size = (birch ? 2.0f : 2.5f) * (lod == 2 ? 2.2f : lod == 1 ? 1.45f : 1f) * (0.8f + 0.4f * (float)r.NextDouble());
                float ao = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(d.magnitude * 0.8f + d.y * 0.3f + 0.2f));
                Cluster(mb, p, size, cc, r, 0.6f + 0.4f * d.magnitude, (float)r.NextDouble(), ao);
            }
            return mb.Build(name + "_LOD" + lod);
        }

        static Mesh DeadTree(string name, int seed)
        {
            var r = new System.Random(seed);
            var mb = new MB();
            float H = 9f + (float)r.NextDouble() * 4f;
            Trunk(mb, Vector3.zero, Vector3.up * H, 0.26f, 0.05f, 7, 0f, 0.2f, 0f);
            for (int i = 0; i < 7; i++)
            {
                float y = H * (0.35f + 0.08f * i);
                float ang = (float)r.NextDouble() * Mathf.PI * 2f;
                Vector3 e = new Vector3(Mathf.Cos(ang) * 2.2f, y + 1.2f + (float)r.NextDouble(), Mathf.Sin(ang) * 2.2f);
                Trunk(mb, Vector3.up * y, e, 0.07f, 0.015f, 4, 0.1f, 0.4f, (float)r.NextDouble());
            }
            // a few twig cards so the silhouette isn't bare cylinders
            for (int i = 0; i < 8; i++)
            {
                float ang = (float)r.NextDouble() * Mathf.PI * 2f;
                Vector3 root = new Vector3(0, H * (0.55f + 0.05f * i), 0);
                Card(mb, root, new Vector3(Mathf.Cos(ang), 0.5f, Mathf.Sin(ang)), Vector3.up, 2.2f, 2.2f, -0.3f, root, 0.2f, 0.2f, (float)r.NextDouble(), 0.8f, false);
            }
            return mb.Build(name);
        }

        static Mesh Bush(string name, int seed)
        {
            var r = new System.Random(seed);
            var mb = new MB();
            Vector3 cc = new Vector3(0, 0.9f, 0);
            for (int i = 0; i < 22; i++)
            {
                Vector3 d = new Vector3((float)r.NextDouble() * 2 - 1, (float)r.NextDouble(), (float)r.NextDouble() * 2 - 1);
                Vector3 p = cc + new Vector3(d.x * 1.3f, d.y * 1.0f - 0.2f, d.z * 1.3f);
                Cluster(mb, p, 1.3f + (float)r.NextDouble() * 0.6f, cc - Vector3.up * 0.4f, r, 0.7f, (float)r.NextDouble(), 0.6f + 0.4f * d.y);
            }
            return mb.Build(name);
        }

        static Mesh GrassTuft(string name)
        {
            var mb = new MB();
            for (int i = 0; i < 3; i++)
            {
                float ang = i * Mathf.PI / 3f;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                int s = mb.v.Count;
                for (int k = 0; k < 4; k++)
                {
                    float x = (k == 1 || k == 2) ? 0.5f : -0.5f, y = k >= 2 ? 1f : 0f;
                    Vector3 p = dir * x * 0.9f + Vector3.up * y * 0.75f;
                    mb.Add(p, Vector3.up, new Vector2(x + 0.5f, y), new Color(y, 0.6f + 0.4f * y, ang, 1f), dir);
                }
                mb.Tri(1, s, s + 2, s + 1);
                mb.Tri(1, s, s + 3, s + 2);
            }
            return mb.Build(name);
        }

        // ---------------------------------------------------------------- assets

        static Material FoliageMat(string name, string tex, Color tint, float variation, Color varColor, float wind, float translucency = 0.7f, float cutoff = 0.45f)
        {
            var m = new Material(Shader.Find("Offroad/Foliage"));
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Game/Generated/" + tex + ".png"));
            m.SetColor("_Color", tint);
            m.SetFloat("_Variation", variation);
            m.SetColor("_VariationColor", varColor);
            m.SetFloat("_WindStrength", wind);
            m.SetFloat("_Translucency", translucency);
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_BumpScale", 0f);
            m.enableInstancing = true;
            m.doubleSidedGI = true;
            return AssetSetup.SaveMat(m, name);
        }

        static Material BarkMat(string name, string texId, Color tint)
        {
            var m = new Material(Shader.Find("Offroad/Foliage"));
            m.SetTexture("_BaseMap", AssetSetup.T(texId, "diff"));
            m.SetTexture("_BumpMap", AssetSetup.T(texId, "nor"));
            m.SetFloat("_BumpScale", 1f);
            m.SetColor("_Color", tint);
            m.SetFloat("_Cutoff", 0f);
            m.SetFloat("_TrunkMode", 1f);
            m.SetFloat("_WindStrength", 0.15f);
            m.SetFloat("_UVScale", 0.5f);
            m.enableInstancing = true;
            return AssetSetup.SaveMat(m, name);
        }

        static Mesh SaveMesh(Mesh m)
        {
            string p = $"{Dir}/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (existing) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        static GameObject Prefab(string name, Mesh[] lods, Material bark, Material leaves, float[] screen, float trunkRadius, float colliderHeight)
        {
            var root = new GameObject(name);
            var renderers = new List<LOD>();
            if (lods.Length == 1)
            {
                // terrain trees need a renderer on the root when there is no LODGroup
                root.AddComponent<MeshFilter>().sharedMesh = lods[0];
                var single = root.AddComponent<MeshRenderer>();
                single.sharedMaterials = new[] { bark, leaves };
                single.shadowCastingMode = trunkRadius > 0f ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            for (int i = 0; i < lods.Length && lods.Length > 1; i++)
            {
                var g = new GameObject(name + "_LOD" + i);
                g.transform.SetParent(root.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = lods[i];
                var mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { bark, leaves };
                mr.shadowCastingMode = i == lods.Length - 1 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                renderers.Add(new LOD(screen[i], new Renderer[] { mr }));
            }
            if (lods.Length > 1)
            {
                var lg = root.AddComponent<LODGroup>();
                lg.SetLODs(renderers.ToArray());
                lg.fadeMode = LODFadeMode.None;
                lg.RecalculateBounds();
            }
            if (trunkRadius > 0f)
            {
                var cap = root.AddComponent<CapsuleCollider>();
                cap.radius = trunkRadius;
                cap.height = colliderHeight;
                cap.center = new Vector3(0, colliderHeight * 0.5f, 0);
            }
            string path = $"{Dir}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        [MenuItem("Offroad/Generate Vegetation")]
        public static void Generate()
        {
            Directory.CreateDirectory(Dir);
            var bark = BarkMat("F_BarkPine", "pine_bark", new Color(0.75f, 0.68f, 0.62f));
            var barkBirch = BarkMat("F_BarkBirch", "bark_brown_02", new Color(1.6f, 1.55f, 1.45f));
            var barkDead = BarkMat("F_BarkDead", "bark_brown_02", new Color(0.6f, 0.58f, 0.55f));
            var spruce = FoliageMat("F_Spruce", "Needles_Spruce", new Color(0.78f, 0.86f, 0.78f), 0.15f, new Color(0.7f, 0.8f, 0.5f), 0.12f, 0.35f, 0.4f);
            var pine = FoliageMat("F_Pine", "Needles_Pine", new Color(0.85f, 0.9f, 0.8f), 0.15f, new Color(0.8f, 0.85f, 0.5f), 0.14f, 0.4f, 0.4f);
            var maple = FoliageMat("F_Maple", "Leaves_Maple", Color.white, 0.55f, new Color(1f, 0.75f, 0.25f), 0.22f);
            var birch = FoliageMat("F_Birch", "Leaves_Birch", Color.white, 0.4f, new Color(1f, 0.6f, 0.2f), 0.25f);
            var green = FoliageMat("F_Bush", "Leaves_Green", new Color(0.9f, 0.85f, 0.7f), 0.6f, new Color(1f, 0.55f, 0.2f), 0.3f);
            var twigs = FoliageMat("F_Twigs", "Twigs_Bare", Color.white, 0f, Color.white, 0.1f, 0.1f, 0.5f);
            var grass = FoliageMat("F_Grass", "Grass_Dry", new Color(0.95f, 0.92f, 0.85f), 0.35f, new Color(1f, 0.85f, 0.5f), 0.5f, 0.6f, 0.35f);

            float[] screen = { 0.18f, 0.06f, 0.012f };
            for (int v = 0; v < 2; v++)
            {
                Prefab($"Tree_Spruce{v}", new[] { SaveMesh(Conifer($"Spruce{v}", 0, false, 10 + v)), SaveMesh(Conifer($"Spruce{v}", 1, false, 10 + v)), SaveMesh(Conifer($"Spruce{v}", 2, false, 10 + v)) },
                    bark, spruce, screen, 0.35f, 6f);
                Prefab($"Tree_Pine{v}", new[] { SaveMesh(Conifer($"Pine{v}", 0, true, 20 + v)), SaveMesh(Conifer($"Pine{v}", 1, true, 20 + v)), SaveMesh(Conifer($"Pine{v}", 2, true, 20 + v)) },
                    bark, pine, screen, 0.3f, 6f);
                Prefab($"Tree_Maple{v}", new[] { SaveMesh(Broadleaf($"Maple{v}", 0, false, 30 + v)), SaveMesh(Broadleaf($"Maple{v}", 1, false, 30 + v)), SaveMesh(Broadleaf($"Maple{v}", 2, false, 30 + v)) },
                    bark, maple, screen, 0.32f, 6f);
                Prefab($"Tree_Birch{v}", new[] { SaveMesh(Broadleaf($"Birch{v}", 0, true, 40 + v)), SaveMesh(Broadleaf($"Birch{v}", 1, true, 40 + v)), SaveMesh(Broadleaf($"Birch{v}", 2, true, 40 + v)) },
                    barkBirch, birch, screen, 0.2f, 6f);
            }
            Prefab("Tree_Dead0", new[] { SaveMesh(DeadTree("Dead0", 50)) }, barkDead, twigs, new[] { 0.01f }, 0.25f, 6f);
            Prefab("Tree_Dead1", new[] { SaveMesh(DeadTree("Dead1", 51)) }, barkDead, twigs, new[] { 0.01f }, 0.25f, 6f);
            Prefab("Bush_Autumn0", new[] { SaveMesh(Bush("Bush0", 60)) }, barkDead, green, new[] { 0.02f }, 0f, 0f);
            Prefab("Bush_Autumn1", new[] { SaveMesh(Bush("Bush1", 61)) }, barkDead, maple, new[] { 0.02f }, 0f, 0f);

            var tuft = SaveMesh(GrassTuft("GrassTuft"));
            var g = new GameObject("Grass_Tuft");
            g.AddComponent<MeshFilter>().sharedMesh = tuft;
            var gr = g.AddComponent<MeshRenderer>();
            gr.sharedMaterials = new[] { grass, grass };
            gr.shadowCastingMode = ShadowCastingMode.Off;
            PrefabUtility.SaveAsPrefabAsset(g, $"{Dir}/Grass_Tuft.prefab");
            Object.DestroyImmediate(g);
            AssetDatabase.SaveAssets();
            Debug.Log("[Offroad] Vegetation generated.");
        }
    }
}
