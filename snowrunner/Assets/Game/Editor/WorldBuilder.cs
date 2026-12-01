using System.Collections.Generic;
using System.IO;
using System.Linq;
using Offroad.Gameplay;
using Offroad.Vehicles;
using Offroad.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Offroad.EditorTools
{
    /// <summary>Generates the complete Cedar Creek scene from MapLayout.</summary>
    public static class WorldBuilder
    {
        const int HRes = 2049, ARes = 2048, DRes = 1024, G = 1600;   // G: 1 m grids
        const float MaxH = 220f, S = MapLayout.Size, WL = MapLayout.WaterLevel;
        const string Out = "Assets/Game/Generated/World";

        // 1 m grids
        static float[] riverD, roadD, roadH, roadHW, roadMud, soft, wet;
        static byte[] roadK, softT;
        // heightmap
        static float[,] hm;   // world metres [z,x] at HRes

        class RS { public Vector2 p; public float h; public bool water; }
        static readonly List<(RoadDef def, List<RS> s)> roads = new List<(RoadDef, List<RS>)>();
        static readonly Dictionary<Vector2, float> bridgeDeck = new Dictionary<Vector2, float>();

        // ================================================================ noise helpers

        static float Fbm(float x, float z, int oct)
        {
            float v = 0f, a = 0.5f, f = 1f, n = 0f;
            for (int i = 0; i < oct; i++)
            {
                v += a * Mathf.PerlinNoise(x * f + i * 17.13f, z * f + i * 31.7f);
                n += a;
                a *= 0.5f;
                f *= 2.03f;
            }
            return v / n;
        }

        static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Gauss(float x, float z, float cx, float cz, float r, float a) => a * Mathf.Exp(-((x - cx) * (x - cx) + (z - cz) * (z - cz)) / (r * r));

        static float DistSeg(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        static int I(int x, int z) => z * G + x;
        static float Grid(float[] g, float x, float z)
        {
            int ix = Mathf.Clamp((int)x, 0, G - 1), iz = Mathf.Clamp((int)z, 0, G - 1);
            return g[I(ix, iz)];
        }

        public static float ForestMask(float x, float z)
        {
            float f = SS(0.43f, 0.6f, Fbm(x * 0.0042f + 40f, z * 0.0042f + 17f, 4));
            float de = Mathf.Min(Mathf.Min(x, z), Mathf.Min(S - x, S - z));
            f = Mathf.Max(f, 1f - SS(60f, 160f, de));
            // farm fields and town are open
            if (x > 540 && x < 780 && z > 90 && z < 300) f *= 0.05f;
            if (Vector2.Distance(new Vector2(x, z), new Vector2(1290, 260)) < 170f) f *= 0.15f;
            return f;
        }

        // ================================================================ entry

        [MenuItem("Offroad/3. Build World")]
        public static void Build()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Directory.CreateDirectory(Out);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EnvironmentBuilder.EnsureFogFeature();

            RiverGrid();
            Heights();
            Roads();
            FinalizeHeights();
            var terrain = CreateTerrain();
            SoftLayer(terrain);
            Splat(terrain.terrainData);
            Vegetation(terrain);
            Debug.Log($"[Offroad] terrain + vegetation {sw.Elapsed.TotalSeconds:F1}s");

            var world = new GameObject("World").transform;
            Water(world);
            AsphaltMeshes(world);
            var mats = BuildingMaterials();
            Structures(world, mats);
            Bridges(world, mats);
            PowerLine(world, mats);
            var zones = Zones(world);
            HiddenUpgrades(world);
            Boundaries(world);

            var env = new GameObject("Environment").transform;
            EnvironmentBuilder.BuildLighting(env);
            EnvironmentBuilder.BuildVolume(env);
            var fogMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_HeightFog.mat");
            fogMat.SetFloat("_BaseHeight", WL + 1f);
            fogMat.SetFloat("_Density", 0.0032f);
            fogMat.SetFloat("_MaxOpacity", 0.85f);
            fogMat.SetFloat("_HeightFalloff", 0.04f);
            var cam = EnvironmentBuilder.BuildCamera(null);

            var map = MapAsset(zones);
            MapTexture(map);
            Systems(terrain, map, cam);

            EditorSceneManager.SaveScene(scene, "Assets/Game/Scenes/CedarCreek.unity");
            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == "Assets/Game/Scenes/CedarCreek.unity"))
            {
                list.Insert(0, new EditorBuildSettingsScene("Assets/Game/Scenes/CedarCreek.unity", true));
                EditorBuildSettings.scenes = list.ToArray();
            }
            Debug.Log($"[Offroad] World built in {sw.Elapsed.TotalSeconds:F1}s");
        }

        // ================================================================ river

        static void RiverGrid()
        {
            riverD = new float[G * G];
            for (int i = 0; i < riverD.Length; i++) riverD[i] = 9999f;
            var r = MapLayout.River;
            const float reach = 320f;
            for (int s = 0; s < r.Length - 1; s++)
            {
                Vector2 a = r[s], b = r[s + 1];
                int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - reach)), x1 = Mathf.Min(G - 1, (int)(Mathf.Max(a.x, b.x) + reach));
                int z0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - reach)), z1 = Mathf.Min(G - 1, (int)(Mathf.Max(a.y, b.y) + reach));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = DistSeg(new Vector2(x + 0.5f, z + 0.5f), a, b, out _);
                    // gentle meander wobble so banks are not mechanical
                    d += (Mathf.PerlinNoise(x * 0.02f, z * 0.02f) - 0.5f) * 6f;
                    int i = I(x, z);
                    if (d < riverD[i]) riverD[i] = d;
                }
            }
        }

        static float FordK(float x, float z) => 1f - SS(25f, 70f, Vector2.Distance(new Vector2(x, z), MapLayout.Ford));

        // ================================================================ base heights

        static float Base(float x, float z)
        {
            float h = 31f;
            h += (Fbm(x * 0.0022f + 11f, z * 0.0022f + 3f, 4) - 0.5f) * 32f;
            h += (Fbm(x * 0.008f + 5f, z * 0.008f + 9f, 3) - 0.5f) * 8f;
            h += (Fbm(x * 0.03f + 1f, z * 0.03f + 2f, 2) - 0.5f) * 1.6f;
            float dr = DistSeg(new Vector2(x, z), new Vector2(380, 1480), new Vector2(1200, 1530), out _);
            h += 112f * Mathf.Exp(-(dr * dr) / (175f * 175f)) * (0.85f + 0.3f * Fbm(x * 0.006f, z * 0.006f, 3));
            h += Gauss(x, z, 1470, 1090, 150, 34) + Gauss(x, z, 1480, 380, 100, 20) + Gauss(x, z, 130, 140, 190, 30)
                 + Gauss(x, z, 930, 1250, 120, 18) + Gauss(x, z, 1000, 300, 140, 12) + Gauss(x, z, 180, 880, 140, 16);
            float rd = Grid(riverD, x, z);
            float valley = 23.0f + (Fbm(x * 0.012f, z * 0.012f, 2) - 0.5f) * 1.8f;
            h = Mathf.Lerp(valley, h, SS(18f, 235f, rd));

            float dl = Vector2.Distance(new Vector2(x, z), MapLayout.Lake);
            if (dl < MapLayout.LakeRadius + 80f) h = Mathf.Lerp(Mathf.Min(h, 21.6f), h, SS(MapLayout.LakeRadius - 10f, MapLayout.LakeRadius + 80f, dl));

            float ds = Vector2.Distance(new Vector2(x, z), MapLayout.Swamp);
            float swampH = 20.45f + (Fbm(x * 0.035f, z * 0.035f, 3) - 0.5f) * 1.6f;
            h = Mathf.Lerp(Mathf.Min(h, swampH), h, SS(MapLayout.SwampRadius * 0.55f, MapLayout.SwampRadius * 1.45f, ds));

            float dq = Vector2.Distance(new Vector2(x, z), MapLayout.QuarryPit);
            if (dq < 70f) h -= 11f * (1f - SS(32f, 70f, dq));

            float de = Mathf.Min(Mathf.Min(x, z), Mathf.Min(S - x, S - z));
            h += 34f * (1f - SS(0f, 120f, de)) * SS(40f, 140f, rd);
            return h;
        }

        static void Heights()
        {
            hm = new float[HRes, HRes];
            float step = S / (HRes - 1);
            for (int z = 0; z < HRes; z++)
            for (int x = 0; x < HRes; x++)
                hm[z, x] = Base(x * step, z * step);

            // flatten pads to their mean height
            foreach (var pad in MapLayout.Pads)
            {
                float sum = 0f;
                int n = 0;
                for (int k = 0; k < 24; k++)
                {
                    float a = k / 24f * Mathf.PI * 2f;
                    for (float rr = 0f; rr <= pad.r; rr += pad.r / 3f)
                    {
                        sum += Base(pad.c.x + Mathf.Cos(a) * rr, pad.c.y + Mathf.Sin(a) * rr);
                        n++;
                    }
                }
                float target = Mathf.Max(sum / n, WL + 2.2f);
                int r0 = Mathf.CeilToInt((pad.r + 22f) / step);
                int cx = Mathf.RoundToInt(pad.c.x / step), cz = Mathf.RoundToInt(pad.c.y / step);
                for (int z = cz - r0; z <= cz + r0; z++)
                for (int x = cx - r0; x <= cx + r0; x++)
                {
                    if (x < 0 || z < 0 || x >= HRes || z >= HRes) continue;
                    float d = Vector2.Distance(new Vector2(x * step, z * step), pad.c);
                    float w = 1f - SS(pad.r, pad.r + 22f, d);
                    hm[z, x] = Mathf.Lerp(hm[z, x], target, w);
                }
            }
        }

        static float HmAt(float x, float z)
        {
            float step = S / (HRes - 1);
            float fx = Mathf.Clamp(x / step, 0, HRes - 1.001f), fz = Mathf.Clamp(z / step, 0, HRes - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            return Mathf.Lerp(Mathf.Lerp(hm[iz, ix], hm[iz, ix + 1], tx), Mathf.Lerp(hm[iz + 1, ix], hm[iz + 1, ix + 1], tx), tz);
        }

        // ================================================================ roads

        static List<Vector2> Spline(Vector2[] p, float spacing)
        {
            var o = new List<Vector2>();
            for (int i = 0; i < p.Length - 1; i++)
            {
                Vector2 p0 = p[Mathf.Max(0, i - 1)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(p.Length - 1, i + 2)];
                int n = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(p1, p2) / spacing));
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    o.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            o.Add(p[p.Length - 1]);
            return o;
        }

        static void Roads()
        {
            roads.Clear();
            bridgeDeck.Clear();
            foreach (var def in MapLayout.Roads)
            {
                var pts = Spline(def.pts, 2f);
                var s = pts.Select(p => new RS { p = p, h = HmAt(p.x, p.y), water = Grid(riverD, p.x, p.y) < MapLayout.RiverHalfWidth * (1f + FordK(p.x, p.y) * 0.5f) + 3f }).ToList();
                // smooth the profile and limit the grade
                for (int pass = 0; pass < 3; pass++)
                {
                    var copy = s.Select(x => x.h).ToArray();
                    for (int i = 0; i < s.Count; i++)
                    {
                        float sum = 0f; int n = 0;
                        for (int k = -6; k <= 6; k++)
                        {
                            int j = Mathf.Clamp(i + k, 0, s.Count - 1);
                            if (s[j].water) continue;
                            sum += copy[j]; n++;
                        }
                        if (n > 0) s[i].h = sum / n;
                    }
                }
                const float maxGrade = 0.13f;
                for (int i = 1; i < s.Count; i++) s[i].h = Mathf.Clamp(s[i].h, s[i - 1].h - maxGrade * 2f, s[i - 1].h + maxGrade * 2f);
                for (int i = s.Count - 2; i >= 0; i--) s[i].h = Mathf.Clamp(s[i].h, s[i + 1].h - maxGrade * 2f, s[i + 1].h + maxGrade * 2f);

                // bridge approaches: hold the profile at deck level
                foreach (var bridge in new[] { (MapLayout.OldBridge, 23.5f), (MapLayout.WoodBridge, 20.5f) })
                {
                    int ci = -1; float best = 1e9f;
                    for (int i = 0; i < s.Count; i++) { float d = Vector2.Distance(s[i].p, bridge.Item1); if (d < best) { best = d; ci = i; } }
                    if (best > 12f) continue;
                    float bankA = HmAt(s[Mathf.Max(0, ci - 15)].p.x, s[Mathf.Max(0, ci - 15)].p.y);
                    float bankB = HmAt(s[Mathf.Min(s.Count - 1, ci + 15)].p.x, s[Mathf.Min(s.Count - 1, ci + 15)].p.y);
                    float deck = Mathf.Max(bankA, bankB, WL + 2.6f) + 0.3f;
                    bridgeDeck[bridge.Item1] = deck;
                    for (int i = 0; i < s.Count; i++)
                    {
                        float d = Vector2.Distance(s[i].p, bridge.Item1);
                        if (d < bridge.Item2 + 30f) s[i].h = Mathf.Lerp(deck, s[i].h, SS(bridge.Item2 - 1f, bridge.Item2 + 30f, d));
                        if (d < bridge.Item2 + 1f) s[i].water = true;   // the span itself: no terrain fill
                    }
                }
                roads.Add((def, s));
            }

            // rasterise into the 1 m grids (closest road wins)
            roadD = new float[G * G];
            roadH = new float[G * G];
            roadHW = new float[G * G];
            roadMud = new float[G * G];
            roadK = new byte[G * G];
            for (int i = 0; i < roadD.Length; i++) roadD[i] = 999f;
            foreach (var (def, s) in roads)
            {
                float hw = def.width * 0.5f;
                float reach = hw + 10f;
                for (int k = 0; k < s.Count - 1; k++)
                {
                    if (s[k].water && s[k + 1].water) continue;
                    Vector2 a = s[k].p, b = s[k + 1].p;
                    int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - reach)), x1 = Mathf.Min(G - 1, (int)(Mathf.Max(a.x, b.x) + reach));
                    int z0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - reach)), z1 = Mathf.Min(G - 1, (int)(Mathf.Max(a.y, b.y) + reach));
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = DistSeg(new Vector2(x + 0.5f, z + 0.5f), a, b, out float t);
                        int i = I(x, z);
                        // compare by distance relative to the road's half width so wide roads dominate junctions
                        if (d - hw < roadD[i] - roadHW[i] || roadD[i] >= 999f)
                        {
                            roadD[i] = d;
                            roadHW[i] = hw;
                            roadH[i] = Mathf.Lerp(s[k].h, s[k + 1].h, t);
                            roadK[i] = (byte)(def.kind + 1);
                            roadMud[i] = def.mud;
                        }
                    }
                }
            }
        }

        static void FinalizeHeights()
        {
            float step = S / (HRes - 1);
            for (int z = 0; z < HRes; z++)
            for (int x = 0; x < HRes; x++)
            {
                float wx = x * step, wz = z * step;
                float h = hm[z, x];
                int gi = I(Mathf.Clamp((int)wx, 0, G - 1), Mathf.Clamp((int)wz, 0, G - 1));
                float d = roadD[gi];
                if (d < 999f)
                {
                    float hw = roadHW[gi];
                    if (d < hw + 9f)
                    {
                        var kind = (RoadKind)(roadK[gi] - 1);
                        float sink = kind == RoadKind.Dirt ? 0.12f : 0f;
                        float target = roadH[gi] - sink + (kind == RoadKind.Dirt ? 0f : 0.05f * (1f - d / Mathf.Max(hw, 0.1f)));
                        float w = d <= hw + 0.6f ? 1f : 1f - SS(hw + 0.6f, hw + 9f, d);
                        h = Mathf.Lerp(h, target, w);
                    }
                }
                // river bed and banks
                float rd = Grid(riverD, wx, wz);
                float fk = FordK(wx, wz);
                float hwR = MapLayout.RiverHalfWidth * (1f + fk * 0.55f);
                float depth = Mathf.Lerp(MapLayout.RiverDepth, 0.85f, fk);
                if (rd < hwR)
                {
                    float u = rd / hwR;
                    float bed = WL - depth * (1f - u * u) - 0.25f;
                    bed += (Mathf.PerlinNoise(wx * 0.08f, wz * 0.08f) - 0.5f) * 0.4f;
                    h = Mathf.Min(h, bed);
                }
                else if (rd < hwR + 14f)
                {
                    float target = Mathf.Lerp(WL - 0.3f, h, SS(hwR, hwR + 14f, rd));
                    h = Mathf.Min(h, target);
                }
                float dl = Vector2.Distance(new Vector2(wx, wz), MapLayout.Lake);
                if (dl < MapLayout.LakeRadius)
                {
                    float u = dl / MapLayout.LakeRadius;
                    h = Mathf.Min(h, WL - 4.2f * (1f - u * u) - 0.3f);
                }
                hm[z, x] = h;
            }
        }

        // ================================================================ terrain

        static Terrain CreateTerrain()
        {
            var td = new TerrainData { heightmapResolution = HRes, alphamapResolution = ARes, baseMapResolution = 1024 };
            td.size = new Vector3(S, MaxH, S);
            var n = new float[HRes, HRes];
            for (int z = 0; z < HRes; z++)
            for (int x = 0; x < HRes; x++)
                n[z, x] = Mathf.Clamp01(hm[z, x] / MaxH);
            td.SetHeights(0, 0, n);
            td.terrainLayers = AssetSetup.Layers.Select(l => AssetDatabase.LoadAssetAtPath<TerrainLayer>($"Assets/Game/Terrain/TL_{l.name}.terrainlayer")).ToArray();
            td.SetDetailResolution(DRes, 16);
            string path = Out + "/CedarCreekTerrain.asset";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(td, path);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            var t = go.GetComponent<Terrain>();
            t.materialTemplate = TestTrackBuilder.TerrainMaterial();
            t.heightmapPixelError = 4f;
            t.basemapDistance = 260f;
            t.treeDistance = 1100f;
            t.treeBillboardDistance = 1100f;
            t.treeMaximumFullLODCount = 2000;
            t.detailObjectDistance = 120f;
            t.detailObjectDensity = 1f;
            t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.TwoSided;
            var ts = go.AddComponent<TerrainSurface>();
            ts.terrain = t;
            ts.layerSurfaces = AssetSetup.Layers.Select(l => l.surface).ToArray();
            return t;
        }

        // ================================================================ soft layer

        static void SoftLayer(Terrain terrain)
        {
            soft = new float[G * G];
            wet = new float[G * G];
            softT = new byte[G * G];
            for (int z = 0; z < G; z++)
            for (int x = 0; x < G; x++)
            {
                int i = I(x, z);
                float wx = x + 0.5f, wz = z + 0.5f;
                float h = HmAt(wx, wz);
                float d = 0f, w = 0f;
                SoftType t = SoftType.None;
                float n = Fbm(wx * 0.022f + 7f, wz * 0.022f + 3f, 3);
                float low = 1f - SS(22f, 36f, h);

                // muddy dirt roads
                if (roadD[i] < roadHW[i] + 1.5f && roadK[i] == (byte)(RoadKind.Dirt + 1))
                {
                    float patch = SS(0.38f, 0.6f, n * 0.75f + low * 0.45f);
                    float edge = 1f - SS(roadHW[i] - 0.5f, roadHW[i] + 1.5f, roadD[i]);
                    float rut = 1f + 0.25f * Mathf.Sin(roadD[i] * 2.4f);
                    d = roadMud[i] * patch * (0.22f + 0.5f * low) * edge * rut;
                    w = patch * 0.75f;
                    if (d > 0.01f) t = SoftType.Mud;
                }
                else if (roadD[i] < roadHW[i] + 1f && roadK[i] == (byte)(RoadKind.Gravel + 1))
                {
                    float patch = SS(0.62f, 0.72f, n);
                    d = 0.06f * patch * roadMud[i] * 4f;
                    w = patch * 0.6f;
                    if (d > 0.01f) t = SoftType.Mud;
                }
                else if (roadD[i] > roadHW[i] + 2.5f)
                {
                    // swamp
                    float ds = Vector2.Distance(new Vector2(wx, wz), MapLayout.Swamp);
                    if (ds < MapLayout.SwampRadius * 1.15f)
                    {
                        float k = 1f - SS(MapLayout.SwampRadius * 0.7f, MapLayout.SwampRadius * 1.15f, ds);
                        d = Mathf.Max(d, (0.55f + 0.45f * n) * k);
                        w = Mathf.Max(w, 0.9f * k);
                        t = SoftType.Mud;
                    }
                    // farm fields with furrows
                    if (wx > 560 && wx < 760 && wz > 100 && wz < 210)
                    {
                        float furrow = 0.5f + 0.5f * Mathf.Sin(wz * 2.1f);
                        d = Mathf.Max(d, 0.18f + 0.14f * furrow + 0.1f * n);
                        w = Mathf.Max(w, 0.35f);
                        t = SoftType.Mud;
                    }
                    // meadow mud holes in low ground
                    float n2 = Fbm(wx * 0.011f + 91f, wz * 0.011f + 13f, 3);
                    if (n2 > 0.7f && low > 0.3f && ForestMask(wx, wz) < 0.5f)
                    {
                        float k = SS(0.7f, 0.78f, n2) * low;
                        d = Mathf.Max(d, 0.35f * k);
                        w = Mathf.Max(w, 0.7f * k);
                        t = SoftType.Mud;
                    }
                }
                // river crossings and their banks
                float rd = Grid(riverD, wx, wz);
                foreach (var c in new[] { MapLayout.Ford, MapLayout.OldBridge, MapLayout.WoodBridge })
                {
                    float dc = Vector2.Distance(new Vector2(wx, wz), c);
                    if (dc < 55f && rd < MapLayout.RiverHalfWidth + 26f && roadD[i] < roadHW[i] + 4f)
                    {
                        float k = (1f - SS(25f, 55f, dc));
                        d = Mathf.Max(d, 0.5f * k);
                        w = Mathf.Max(w, 0.85f * k);
                        t = SoftType.Mud;
                    }
                }
                // loading yards that churn into mud
                foreach (var yard in new[] { new Vector2(178, 1514), new Vector2(1325, 1290), new Vector2(336, 1325) })
                {
                    float dy = Vector2.Distance(new Vector2(wx, wz), yard);
                    if (dy < 26f)
                    {
                        float k = 1f - SS(12f, 26f, dy);
                        d = Mathf.Max(d, (0.25f + 0.2f * n) * k);
                        w = Mathf.Max(w, 0.6f * k);
                        t = SoftType.Mud;
                    }
                }
                // snow on the ridge overrides everything
                if (h > 98f)
                {
                    float k = SS(98f, 116f, h);
                    float sd = (0.3f + 0.3f * n) * k;
                    if (roadD[i] < roadHW[i] + 1f) sd = Mathf.Max(sd, 0.38f * k);
                    if (sd > 0.01f) { d = sd; t = SoftType.Snow; w = 0f; }
                }
                // firm ground in town / garage pads
                foreach (var pad in MapLayout.Pads.Take(4))
                    if (Vector2.Distance(new Vector2(wx, wz), pad.c) < pad.r + 4f) { d = 0f; t = SoftType.None; }
                if (roadK[i] == (byte)(RoadKind.Asphalt + 1) && roadD[i] < roadHW[i] + 1f) { d = 0f; t = SoftType.None; }

                soft[i] = d;
                wet[i] = w;
                softT[i] = (byte)t;
            }

            var data = ScriptableObject.CreateInstance<SoftGroundData>();
            data.width = G;
            data.height = G;
            data.cellSize = 1f;
            data.origin = Vector2.zero;
            data.maxDepth = 1.2f;
            data.depth = new byte[G * G];
            data.type = new byte[G * G];
            data.wetness = new byte[G * G];
            for (int i = 0; i < soft.Length; i++)
            {
                data.depth[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(soft[i] / data.maxDepth * 255f), 0, 255);
                data.type[i] = softT[i];
                data.wetness[i] = (byte)(Mathf.Clamp01(wet[i]) * 255f);
            }
            string path = Out + "/CedarCreekSoft.asset";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(data, path);

            var sgo = new GameObject("SoftGround");
            var sg = sgo.AddComponent<SoftGround>();
            sg.data = data;
            sg.terrain = terrain;
            sg.mudMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Mud.mat");
            sg.snowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Snow.mat");
        }

        // ================================================================ splat

        static void Splat(TerrainData td)
        {
            int L = td.alphamapLayers;
            var a = new float[ARes, ARes, L];
            float step = S / ARes;
            float hs = S / (HRes - 1);
            for (int z = 0; z < ARes; z++)
            for (int x = 0; x < ARes; x++)
            {
                float wx = (x + 0.5f) * step, wz = (z + 0.5f) * step;
                float h = HmAt(wx, wz);
                float dx = HmAt(wx + hs, wz) - HmAt(wx - hs, wz), dz = HmAt(wx, wz + hs) - HmAt(wx, wz - hs);
                float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * hs)) * Mathf.Rad2Deg;
                int gi = I(Mathf.Clamp((int)wx, 0, G - 1), Mathf.Clamp((int)wz, 0, G - 1));
                float f = ForestMask(wx, wz);
                float n = Fbm(wx * 0.05f, wz * 0.05f, 2);
                float n2 = Fbm(wx * 0.012f + 50f, wz * 0.012f, 3);

                float[] w = new float[L];
                w[0] = (1f - f) * (0.7f + 0.3f * n);                 // grass
                w[1] = f * (0.8f + 0.2f * n);                        // leaves
                w[7] = SS(0.55f, 0.75f, n2) * 0.8f + (1f - f) * 0.1f; // soil patches
                if (wx > 540 && wx < 780 && wz > 90 && wz < 300) { w[7] += 1.2f; w[0] *= 0.3f; }

                float rock = SS(24f, 36f, slope);
                for (int l = 0; l < L; l++) w[l] *= (1f - rock);
                w[4] += rock;

                float snow = SS(96f, 112f, h + (n - 0.5f) * 6f);
                for (int l = 0; l < L; l++) w[l] *= (1f - snow);
                w[6] += snow * (1f - rock * 0.5f);

                // shores
                float rd = Grid(riverD, wx, wz);
                float shore = 1f - SS(0.4f, 2.2f, h - WL);
                if (shore > 0f) { for (int l = 0; l < L; l++) w[l] *= (1f - shore); w[7] += shore * 0.6f; w[3] += shore * 0.4f; }

                // roads
                float d = roadD[gi], hw = roadHW[gi];
                if (d < hw + 3f)
                {
                    float core = 1f - SS(hw - 0.8f, hw + 0.8f, d + (n - 0.5f) * 1.2f);
                    float edge = (1f - SS(hw + 0.5f, hw + 3f, d)) * (1f - core);
                    var kind = (RoadKind)(roadK[gi] - 1);
                    int rl = kind == RoadKind.Dirt ? 2 : 5;
                    if (h > 104f && kind == RoadKind.Dirt) rl = 6;
                    for (int l = 0; l < L; l++) w[l] *= (1f - core);
                    w[rl] += core;
                    w[7] += edge * 0.6f;
                }

                // mud where the soft layer lies
                float sd = soft[gi];
                if (sd > 0.02f && softT[gi] == (byte)SoftType.Mud)
                {
                    float m = SS(0.02f, 0.14f, sd);
                    for (int l = 0; l < L; l++) w[l] *= (1f - m);
                    w[3] += m;
                }

                float sum = 0f;
                for (int l = 0; l < L; l++) sum += w[l];
                for (int l = 0; l < L; l++) a[z, x, l] = w[l] / Mathf.Max(1e-4f, sum);
            }
            td.SetAlphamaps(0, 0, a);
        }

        // ================================================================ vegetation

        static readonly string[] TreeNames = { "Tree_Spruce0", "Tree_Spruce1", "Tree_Pine0", "Tree_Pine1", "Tree_Maple0", "Tree_Maple1", "Tree_Birch0", "Tree_Birch1", "Tree_Dead0", "Tree_Dead1", "Bush_Autumn0", "Bush_Autumn1" };

        static bool Blocked(float x, float z, float margin)
        {
            int gi = I(Mathf.Clamp((int)x, 0, G - 1), Mathf.Clamp((int)z, 0, G - 1));
            if (roadD[gi] < roadHW[gi] + margin) return true;
            foreach (var p in MapLayout.Pads) if (Vector2.Distance(new Vector2(x, z), p.c) < p.r + margin) return true;
            foreach (var s in MapLayout.Structures) if (Vector2.Distance(new Vector2(x, z), s.pos) < 14f + margin) return true;
            foreach (var zd in MapLayout.Zones) if (Vector2.Distance(new Vector2(x, z), zd.pos) < Mathf.Max(zd.size.x, zd.size.y) * 0.5f + margin) return true;
            return false;
        }

        static void Vegetation(Terrain terrain)
        {
            var td = terrain.terrainData;
            td.treePrototypes = TreeNames.Select(n => new TreePrototype
            {
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Generated/Vegetation/{n}.prefab")
            }).ToArray();
            var rnd = new System.Random(2024);
            float R() => (float)rnd.NextDouble();
            var trees = new List<TreeInstance>();
            const float stepT = 6.2f;
            for (float z = 6f; z < S - 6f; z += stepT)
            for (float x = 6f; x < S - 6f; x += stepT)
            {
                float px = x + (R() - 0.5f) * stepT * 0.9f, pz = z + (R() - 0.5f) * stepT * 0.9f;
                float h = HmAt(px, pz);
                float ds = Vector2.Distance(new Vector2(px, pz), MapLayout.Swamp);
                bool swamp = ds < MapLayout.SwampRadius * 1.1f;
                if (h < WL + (swamp ? -0.3f : 0.5f)) continue;
                if (Blocked(px, pz, swamp ? 3f : 4.5f)) continue;
                float hs = 1.5f;
                float dxh = HmAt(px + hs, pz) - HmAt(px - hs, pz), dzh = HmAt(px, pz + hs) - HmAt(px, pz - hs);
                if (Mathf.Sqrt(dxh * dxh + dzh * dzh) / (2 * hs) > 0.75f) continue;
                float f = ForestMask(px, pz);
                float p = swamp ? 0.22f : f * 0.92f + 0.012f;
                if (h > 96f) p = Mathf.Max(p, 0.35f) * (1f - SS(130f, 150f, h));
                if (R() > p) continue;

                int proto;
                float r = R();
                if (swamp) proto = r < 0.6f ? 8 + rnd.Next(2) : 6 + rnd.Next(2);
                else if (h > 85f) proto = r < 0.7f ? rnd.Next(2) : 2 + rnd.Next(2);
                else
                {
                    // mixed Great Lakes forest: maples and birches on lower ground, conifers in damp hollows
                    float conifer = 0.35f + 0.3f * Fbm(px * 0.01f + 200f, pz * 0.01f, 2) + (h > 60f ? 0.2f : 0f);
                    if (r < conifer) proto = R() < 0.65f ? rnd.Next(2) : 2 + rnd.Next(2);
                    else proto = R() < 0.6f ? 4 + rnd.Next(2) : 6 + rnd.Next(2);
                }
                float scale = 0.75f + R() * 0.55f;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(px / S, h / MaxH, pz / S),
                    prototypeIndex = proto,
                    heightScale = scale,
                    widthScale = scale * (0.9f + R() * 0.2f),
                    rotation = R() * Mathf.PI * 2f,
                    color = Color.white,
                    lightmapColor = Color.white
                });
            }
            // bushes along forest edges and roadsides
            for (float z = 5f; z < S - 5f; z += 9f)
            for (float x = 5f; x < S - 5f; x += 9f)
            {
                float px = x + (R() - 0.5f) * 8f, pz = z + (R() - 0.5f) * 8f;
                float h = HmAt(px, pz);
                if (h < WL + 0.4f || h > 100f || Blocked(px, pz, 2.5f)) continue;
                float f = ForestMask(px, pz);
                int gi = I(Mathf.Clamp((int)px, 0, G - 1), Mathf.Clamp((int)pz, 0, G - 1));
                bool roadside = roadD[gi] < roadHW[gi] + 9f;
                float p = (f > 0.2f && f < 0.75f ? 0.45f : 0.06f) + (roadside ? 0.25f : 0f);
                if (R() > p) continue;
                float sc = 0.7f + R() * 0.7f;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(px / S, h / MaxH, pz / S), prototypeIndex = 10 + rnd.Next(2),
                    heightScale = sc, widthScale = sc, rotation = R() * 6.28f, color = Color.white, lightmapColor = Color.white
                });
            }
            td.SetTreeInstances(trees.ToArray(), true);
            Debug.Log($"[Offroad] trees: {trees.Count}");

            // grass details
            var grassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Generated/Vegetation/Grass_Tuft.prefab");
            td.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototype = grassPrefab, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                    minWidth = 0.8f, maxWidth = 1.5f, minHeight = 0.6f, maxHeight = 1.3f, noiseSpread = 0.3f,
                    healthyColor = Color.white, dryColor = new Color(0.9f, 0.85f, 0.7f), density = 1f, alignToGround = 0.6f, positionJitter = 1f
                }
            };
            var det = new int[DRes, DRes];
            float dstep = S / DRes;
            for (int z = 0; z < DRes; z++)
            for (int x = 0; x < DRes; x++)
            {
                float wx = (x + 0.5f) * dstep, wz = (z + 0.5f) * dstep;
                float h = HmAt(wx, wz);
                if (h < WL + 0.3f || h > 98f) continue;
                int gi = I(Mathf.Clamp((int)wx, 0, G - 1), Mathf.Clamp((int)wz, 0, G - 1));
                if (roadD[gi] < roadHW[gi] + 0.8f || soft[gi] > 0.08f) continue;
                if (MapLayout.Pads.Take(4).Any(p => Vector2.Distance(new Vector2(wx, wz), p.c) < p.r)) continue;
                float f = ForestMask(wx, wz);
                float n = Fbm(wx * 0.04f, wz * 0.04f, 2);
                float v = (1f - f) * (2f + 5f * n) + f * 1.2f * n;
                det[z, x] = Mathf.Clamp(Mathf.RoundToInt(v), 0, 7);
            }
            td.SetDetailLayer(0, 0, 0, det);
        }

        // ================================================================ water

        static void Water(Transform world)
        {
            var wgo = new GameObject("Water") { layer = 4 };
            wgo.transform.SetParent(world, false);
            var body = wgo.AddComponent<WaterBody>();
            body.level = WL;
            body.min = new Vector2(-200, -200);
            body.max = new Vector2(S + 200, S + 200);
            body.current = new Vector2(0.25f, -0.12f);
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Water.mat");
            const float cell = 8f, tile = 200f;
            for (float tz = -tile * 0.5f; tz < S + tile * 0.5f; tz += tile)
            for (float tx = -tile * 0.5f; tx < S + tile * 0.5f; tx += tile)
            {
                var verts = new List<Vector3>();
                var tris = new List<int>();
                for (float z = tz; z < tz + tile; z += cell)
                for (float x = tx; x < tx + tile; x += cell)
                {
                    float m = Mathf.Min(Mathf.Min(HmAt(x, z), HmAt(x + cell, z)), Mathf.Min(HmAt(x, z + cell), HmAt(x + cell, z + cell)));
                    if (x < 0 || z < 0 || x >= S || z >= S) m = HmAt(Mathf.Clamp(x, 0, S - 1), Mathf.Clamp(z, 0, S - 1));
                    if (m > WL + 0.15f) continue;
                    int b = verts.Count;
                    verts.Add(new Vector3(x, WL, z)); verts.Add(new Vector3(x + cell, WL, z));
                    verts.Add(new Vector3(x, WL, z + cell)); verts.Add(new Vector3(x + cell, WL, z + cell));
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
                }
                if (verts.Count == 0) continue;
                var mesh = new Mesh { name = $"Water_{tx}_{tz}", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(verts);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, $"{Out}/{mesh.name}.asset");
                var g = new GameObject(mesh.name) { layer = 4 };
                g.transform.SetParent(wgo.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ================================================================ asphalt

        static void AsphaltMeshes(Transform world)
        {
            var asph = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            asph.SetTexture("_BaseMap", AssetSetup.T("asphalt_03", "diff"));
            asph.SetTexture("_BumpMap", AssetSetup.T("asphalt_03", "nor"));
            asph.EnableKeyword("_NORMALMAP");
            asph.SetColor("_BaseColor", new Color(0.72f, 0.72f, 0.72f));
            asph.SetFloat("_Smoothness", 0.28f);
            asph.SetTextureScale("_BaseMap", new Vector2(1f, 1f));
            asph = AssetSetup.SaveMat(asph, "M_Asphalt");
            var paint = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            paint.SetColor("_BaseColor", new Color(0.86f, 0.78f, 0.45f));
            paint.SetFloat("_Smoothness", 0.35f);
            paint = AssetSetup.SaveMat(paint, "M_RoadPaint");

            var root = new GameObject("Asphalt").transform;
            root.SetParent(world, false);
            foreach (var (def, s) in roads)
            {
                if (def.kind != RoadKind.Asphalt) continue;
                float hw = def.width * 0.5f - 0.3f;
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
                var lv = new List<Vector3>(); var ltri = new List<int>();
                float dist = 0f;
                const int across = 4;
                for (int i = 0; i < s.Count; i++)
                {
                    Vector2 dir = (s[Mathf.Min(i + 1, s.Count - 1)].p - s[Mathf.Max(i - 1, 0)].p).normalized;
                    Vector2 nrm = new Vector2(-dir.y, dir.x);
                    if (i > 0) dist += Vector2.Distance(s[i].p, s[i - 1].p);
                    for (int k = 0; k <= across; k++)
                    {
                        float u = k / (float)across;
                        Vector2 p = s[i].p + nrm * Mathf.Lerp(-hw, hw, u);
                        v.Add(new Vector3(p.x, HmAt(p.x, p.y) + 0.06f, p.y));
                        uv.Add(new Vector2(u * def.width / 4f, dist / 4f));
                    }
                    if (i > 0)
                    {
                        int b = (i - 1) * (across + 1);
                        for (int k = 0; k < across; k++)
                        {
                            tri.Add(b + k); tri.Add(b + k + across + 1); tri.Add(b + k + 1);
                            tri.Add(b + k + 1); tri.Add(b + k + across + 1); tri.Add(b + k + across + 2);
                        }
                    }
                    // dashed centre line
                    if (i > 0 && ((int)(dist / 3f)) % 2 == 0)
                    {
                        Vector2 a = s[i - 1].p, c = s[i].p;
                        int b2 = lv.Count;
                        lv.Add(new Vector3(a.x + nrm.x * 0.08f, HmAt(a.x, a.y) + 0.075f, a.y + nrm.y * 0.08f));
                        lv.Add(new Vector3(a.x - nrm.x * 0.08f, HmAt(a.x, a.y) + 0.075f, a.y - nrm.y * 0.08f));
                        lv.Add(new Vector3(c.x + nrm.x * 0.08f, HmAt(c.x, c.y) + 0.075f, c.y + nrm.y * 0.08f));
                        lv.Add(new Vector3(c.x - nrm.x * 0.08f, HmAt(c.x, c.y) + 0.075f, c.y - nrm.y * 0.08f));
                        ltri.Add(b2); ltri.Add(b2 + 2); ltri.Add(b2 + 1); ltri.Add(b2 + 1); ltri.Add(b2 + 2); ltri.Add(b2 + 3);
                    }
                }
                var mesh = new Mesh { name = "Road_" + def.name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, $"{Out}/Road_{def.name.GetHashCode():X}.asset");
                var g = new GameObject(mesh.name);
                g.transform.SetParent(root, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                g.AddComponent<MeshRenderer>().sharedMaterial = asph;
                g.AddComponent<MeshCollider>().sharedMesh = mesh;
                g.AddComponent<SurfaceTag>().surface = SurfaceType.Asphalt;

                var lm = new Mesh { name = "Lines_" + def.name, indexFormat = IndexFormat.UInt32 };
                lm.SetVertices(lv); lm.SetTriangles(ltri, 0); lm.RecalculateNormals(); lm.RecalculateBounds();
                AssetDatabase.CreateAsset(lm, $"{Out}/Lines_{def.name.GetHashCode():X}.asset");
                var lg = new GameObject(lm.name);
                lg.transform.SetParent(root, false);
                lg.AddComponent<MeshFilter>().sharedMesh = lm;
                var lr = lg.AddComponent<MeshRenderer>();
                lr.sharedMaterial = paint;
                lr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ================================================================ structures

        static Dictionary<string, Material> BuildingMaterials()
        {
            Material L(string name, string tex, Color tint, float smooth = 0.2f, float metallic = 0f, float scale = 1f)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                if (tex != null)
                {
                    m.SetTexture("_BaseMap", AssetSetup.T(tex, "diff"));
                    var nrm = AssetSetup.T(tex, "nor");
                    if (nrm) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
                    m.SetTextureScale("_BaseMap", new Vector2(scale, scale));
                }
                m.SetColor("_BaseColor", tint);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metallic);
                m.enableInstancing = true;
                return AssetSetup.SaveMat(m, "B_" + name);
            }
            return new Dictionary<string, Material>
            {
                ["Siding"] = L("Siding", "blue_painted_planks", new Color(0.8f, 0.85f, 0.88f)),
                ["SidingWhite"] = L("SidingWhite", "weathered_planks", new Color(1.55f, 1.5f, 1.4f)),
                ["SidingRed"] = L("SidingRed", "weathered_planks", new Color(1.2f, 0.35f, 0.25f)),
                ["Wood"] = L("Wood", "weathered_planks", new Color(0.9f, 0.85f, 0.8f)),
                ["WoodDark"] = L("WoodDark", "rough_wood", new Color(0.55f, 0.48f, 0.42f)),
                ["Brick"] = L("Brick", "red_brick_03", Color.white),
                ["Concrete"] = L("Concrete", "concrete_floor_worn_001", new Color(0.92f, 0.92f, 0.9f)),
                ["Roof"] = L("Roof", "roof_tiles_14", new Color(0.75f, 0.72f, 0.7f), 0.25f),
                ["Corrugated"] = L("Corrugated", "corrugated_iron_02", new Color(0.85f, 0.88f, 0.9f), 0.45f, 0.6f),
                ["CorrugatedRust"] = L("CorrugatedRust", "corrugated_iron_02", new Color(0.75f, 0.55f, 0.42f), 0.3f, 0.4f),
                ["Metal"] = L("Metal", "metal_plate", new Color(0.6f, 0.62f, 0.64f), 0.4f, 0.7f),
                ["Rust"] = L("Rust", "rusty_metal_02", Color.white, 0.25f, 0.3f),
                ["Glass"] = L("Glass", null, new Color(0.06f, 0.08f, 0.09f), 0.95f, 0.2f),
                ["Black"] = L("Black", null, new Color(0.03f, 0.03f, 0.03f), 0.3f),
                ["Shutter"] = L("Shutter", "corrugated_iron_02", new Color(0.45f, 0.52f, 0.58f), 0.4f, 0.5f),
                ["Stripe"] = L("Stripe", null, new Color(0.72f, 0.08f, 0.06f), 0.4f),
                ["White"] = L("White", null, new Color(0.86f, 0.86f, 0.84f), 0.35f),
                ["Yellow"] = L("Yellow", null, new Color(0.85f, 0.6f, 0.08f), 0.4f),
                ["Asphalt"] = L("Asph", "asphalt_03", Color.white, 0.25f),
            };
        }

        static GameObject structuresModel;
        static Transform Model(string name)
        {
            if (!structuresModel) structuresModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Models/Structures/Structures.fbx");
            return structuresModel.transform.Cast<Transform>().FirstOrDefault(t => t.name == name);
        }

        static GameObject Place(string model, Vector3 pos, float yaw, Transform parent, Dictionary<string, Material> mats, bool collider = true)
        {
            var src = Model(model);
            if (!src) { Debug.LogWarning("missing structure " + model); return null; }
            var go = new GameObject(model);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0) * src.localRotation);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials.Select(m =>
            {
                string n = m ? m.name.Split('.')[0] : "Concrete";
                return mats.TryGetValue(n, out var mm) ? mm : mats["Concrete"];
            }).ToArray();
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            go.isStatic = true;
            return go;
        }

        static void Structures(Transform world, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Structures").transform;
            root.SetParent(world, false);
            foreach (var s in MapLayout.Structures)
            {
                float h = HmAt(s.pos.x, s.pos.y);
                if (s.model == "Bld_Dam") h = WL - 4.5f;
                var go = Place(s.model, new Vector3(s.pos.x, h + s.yOffset, s.pos.y), s.yaw, root, mats);
                if (!go) continue;
                if (s.model.StartsWith("Prop_LogPile") || s.model == "Bld_Watchtower" || s.model == "Prop_FuelTank" || s.model == "Bld_Silo")
                {
                    var a = go.AddComponent<WinchAnchor>();
                    a.localPoint = new Vector3(0, 1f, 0);
                    a.label = s.model == "Bld_Watchtower" ? "Вышка" : "Опора";
                }
                if (s.model == "Bld_Garage" || s.model == "Bld_Warehouse") AddSign(go, s.model == "Bld_Garage" ? "ГАРАЖ" : "СКЛАД", s.model == "Bld_Garage" ? new Vector3(0, 6.9f, 7.25f) : new Vector3(0, 7.3f, 8.25f));
            }
            // fences around the farm and a few barriers
            var fenceRoot = new GameObject("Fences").transform;
            fenceRoot.SetParent(root, false);
            for (int i = 0; i < 18; i++)
            {
                float x = 560f + i * 4.1f;
                Place("Prop_Fence", new Vector3(x, HmAt(x, 96), 96), 0, fenceRoot, mats, false);
                Place("Prop_Fence", new Vector3(x, HmAt(x, 212), 212), 0, fenceRoot, mats, false);
            }
        }

        static void AddSign(GameObject building, string text, Vector3 local)
        {
            var g = new GameObject("Sign_" + text);
            g.transform.SetParent(building.transform, false);
            g.transform.localPosition = local + new Vector3(0, 0, 0.1f);
            var tm = g.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 64;
            tm.characterSize = 0.09f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.12f, 0.12f, 0.13f);
            var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Game/UI/Fonts/PTSansNarrow-Bold.ttf");
            if (font)
            {
                tm.font = font;
                g.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        }

        static void Bridges(Transform world, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Bridges").transform;
            root.SetParent(world, false);
            // old concrete bridge: broken until the contract is done
            float yaw = RoadYawAt(MapLayout.OldBridge);
            float deck = bridgeDeck.TryGetValue(MapLayout.OldBridge, out var dd) ? dd : 24f;
            var pos = new Vector3(MapLayout.OldBridge.x, deck - 5.7f, MapLayout.OldBridge.y);
            var flagGo = new GameObject("OldBridge");
            flagGo.transform.SetParent(root, false);
            var fo = flagGo.AddComponent<WorldFlagObject>();
            fo.flag = "bridge_repaired";
            fo.whenSet = Place("Bld_Bridge", pos, yaw, flagGo.transform, mats);
            fo.whenUnset = new GameObject("Broken");
            fo.whenUnset.transform.SetParent(flagGo.transform, false);
            Place("Bld_BridgeBroken", pos, yaw, fo.whenUnset.transform, mats);
            var q = Quaternion.Euler(0, yaw, 0);
            foreach (float along in new[] { -30f, 30f })
            {
                Vector3 bp = pos + q * new Vector3(0, 0, along);
                bp.y = HmAt(bp.x, bp.z);
                var b = Place("Prop_Barrier", bp, yaw, fo.whenUnset.transform, mats);
            }
            foreach (Transform c in flagGo.GetComponentsInChildren<Transform>())
                if (c.GetComponent<MeshCollider>()) c.gameObject.AddComponent<SurfaceTag>().surface = SurfaceType.Concrete;

            float wyaw = RoadYawAt(MapLayout.WoodBridge);
            float wdeck = bridgeDeck.TryGetValue(MapLayout.WoodBridge, out var wd) ? wd : 23f;
            var wb = Place("Bld_WoodBridge", new Vector3(MapLayout.WoodBridge.x, wdeck - 3.35f, MapLayout.WoodBridge.y), wyaw, root, mats);
            if (wb) wb.AddComponent<SurfaceTag>().surface = SurfaceType.Wood;
        }

        static float RoadYawAt(Vector2 p)
        {
            float best = 1e9f;
            Vector2 dir = Vector2.up;
            foreach (var (def, s) in roads)
                for (int i = 1; i < s.Count; i++)
                {
                    float d = Vector2.Distance(s[i].p, p);
                    if (d < best) { best = d; dir = s[i].p - s[i - 1].p; }
                }
            return Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        }

        static void PowerLine(Transform world, Dictionary<string, Material> mats)
        {
            var root = new GameObject("PowerLine").transform;
            root.SetParent(world, false);
            var road = roads.First(r => r.def.name == "Северная дорога").s;
            float acc = 0f;
            Vector2 broken = new Vector2(1070, 900);
            for (int i = 1; i < road.Count; i++)
            {
                acc += Vector2.Distance(road[i].p, road[i - 1].p);
                if (acc < 44f) continue;
                acc = 0f;
                Vector2 dir = (road[i].p - road[i - 1].p).normalized;
                Vector2 side = new Vector2(dir.y, -dir.x);
                Vector2 p = road[i].p + side * (road.Count > 0 ? 8f : 0f);
                if (Grid(riverD, p.x, p.y) < MapLayout.RiverHalfWidth + 6f) continue;
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + 90f;
                var pos = new Vector3(p.x, HmAt(p.x, p.y), p.y);
                if (Vector2.Distance(p, broken) < 60f)
                {
                    var g = new GameObject("PoleSite");
                    g.transform.SetParent(root, false);
                    var fo = g.AddComponent<WorldFlagObject>();
                    fo.flag = "power_restored";
                    fo.whenSet = Place("Prop_PowerPole", pos, yaw, g.transform, mats);
                    fo.whenUnset = Place("Prop_PowerPoleBroken", pos, yaw, g.transform, mats);
                    if (fo.whenUnset) fo.whenUnset.AddComponent<WinchAnchor>();
                }
                else
                {
                    var pole = Place("Prop_PowerPole", pos, yaw, root, mats);
                    if (pole) { var a = pole.AddComponent<WinchAnchor>(); a.localPoint = new Vector3(0, 1.2f, 0); a.label = "Столб"; }
                }
            }
        }

        static List<Zone> Zones(Transform world)
        {
            var root = new GameObject("Zones").transform;
            root.SetParent(world, false);
            var list = new List<Zone>();
            var zmat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Zone.mat");
            Directory.CreateDirectory("Assets/Game/Resources");
            if (!File.Exists("Assets/Game/Resources/M_Zone.mat")) AssetDatabase.CopyAsset("Assets/Game/Materials/M_Zone.mat", "Assets/Game/Resources/M_Zone.mat");
            foreach (var zd in MapLayout.Zones)
            {
                var g = new GameObject("Zone_" + zd.id);
                g.transform.SetParent(root, false);
                g.transform.SetPositionAndRotation(new Vector3(zd.pos.x, HmAt(zd.pos.x, zd.pos.y), zd.pos.y), Quaternion.Euler(0, zd.yaw, 0));
                var z = g.AddComponent<Zone>();
                z.id = zd.id;
                z.label = zd.label;
                z.type = zd.type;
                z.size = zd.size;
                z.cargo = zd.cargo != null ? zd.cargo.ToList() : new List<CargoType>();
                z.flagRequired = zd.flagRequired;
                z.flagBlocked = zd.flagBlocked;
                z.contractRequired = zd.contractRequired;
                z.oneShotFlag = zd.oneShotFlag;
                z.region = zd.region;
                if (zd.type != PoiType.Truck)
                {
                    var v = g.AddComponent<ZoneVisual>();
                    v.material = zmat;
                }
                if (zd.id == "load_lost")
                {
                    var crate = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Resources/Cargo/Cargo_Parts.prefab"));
                    crate.transform.SetParent(g.transform, false);
                    crate.transform.localPosition = new Vector3(2.5f, 0.1f, 1.5f);
                    crate.transform.localRotation = Quaternion.Euler(4, 30, -6);
                    var zp = g.AddComponent<ZoneProp>();
                    zp.zone = z;
                    zp.prop = crate;
                }
                list.Add(z);
            }
            return list;
        }

        static void HiddenUpgrades(Transform world)
        {
            var root = new GameObject("HiddenUpgrades").transform;
            root.SetParent(world, false);
            var crateMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/V_Crate.mat");
            var amber = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/V_Amber.mat");
            foreach (var (id, p) in MapLayout.HiddenUpgrades)
            {
                var g = new GameObject("Upgrade_" + id);
                g.transform.SetParent(root, false);
                g.transform.position = new Vector3(p.x, HmAt(p.x, p.y), p.y);
                var hu = g.AddComponent<HiddenUpgrade>();
                hu.upgradeId = id;
                var vis = new GameObject("Crate").transform;
                vis.SetParent(g.transform, false);
                vis.localPosition = new Vector3(0, 0.6f, 0);
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(c.GetComponent<Collider>());
                c.transform.SetParent(vis, false);
                c.transform.localScale = new Vector3(1.1f, 0.8f, 0.8f);
                c.GetComponent<MeshRenderer>().sharedMaterial = crateMat;
                var band = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(band.GetComponent<Collider>());
                band.transform.SetParent(vis, false);
                band.transform.localScale = new Vector3(1.14f, 0.12f, 0.84f);
                band.GetComponent<MeshRenderer>().sharedMaterial = amber;
                hu.visual = vis;
                var lg = new GameObject("Glow");
                lg.transform.SetParent(g.transform, false);
                lg.transform.localPosition = new Vector3(0, 2f, 0);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.7f, 0.25f);
                l.range = 9f;
                l.intensity = 3f;
                hu.glow = l;
            }
        }

        static void Boundaries(Transform world)
        {
            var root = new GameObject("Boundaries").transform;
            root.SetParent(world, false);
            void Wall(Vector3 c, Vector3 size)
            {
                var g = new GameObject("Wall");
                g.transform.SetParent(root, false);
                g.transform.position = c;
                g.AddComponent<BoxCollider>().size = size;
            }
            Wall(new Vector3(-5, 100, S / 2), new Vector3(10, 400, S));
            Wall(new Vector3(S + 5, 100, S / 2), new Vector3(10, 400, S));
            Wall(new Vector3(S / 2, 100, -5), new Vector3(S, 400, 10));
            Wall(new Vector3(S / 2, 100, S + 5), new Vector3(S, 400, 10));
        }

        // ================================================================ map

        static MapInfo MapAsset(List<Zone> zones)
        {
            string path = Out + "/CedarCreekMap.asset";
            var map = AssetDatabase.LoadAssetAtPath<MapInfo>(path);
            if (!map) { map = ScriptableObject.CreateInstance<MapInfo>(); AssetDatabase.CreateAsset(map, path); }
            map.size = new Vector2(S, S);
            map.pois.Clear();
            foreach (var z in zones)
                map.pois.Add(new Poi { id = z.id, name = z.label, type = z.type, position = z.transform.position, radius = Mathf.Max(z.size.x, z.size.y) * 0.5f, region = z.region });
            foreach (var (id, p) in MapLayout.HiddenUpgrades)
                map.pois.Add(new Poi { id = id, name = "Улучшение", type = PoiType.Upgrade, position = new Vector3(p.x, HmAt(p.x, p.y), p.y), radius = 6f, region = "hidden" });
            foreach (var (name, p) in MapLayout.Landmarks)
                map.pois.Add(new Poi { id = "lm_" + name, name = name, type = PoiType.Landmark, position = new Vector3(p.x, 0, p.y), region = "always" });
            EditorUtility.SetDirty(map);
            return map;
        }

        static void MapTexture(MapInfo map)
        {
            const int R = 2048;
            var tex = new Texture2D(R, R, TextureFormat.RGB24, false);
            var px = new Color[R * R];
            float step = S / R;
            Vector3 light = new Vector3(-0.6f, 0.75f, 0.45f).normalized;
            Color paper = new Color(0.82f, 0.79f, 0.7f);
            for (int z = 0; z < R; z++)
            for (int x = 0; x < R; x++)
            {
                float wx = (x + 0.5f) * step, wz = (z + 0.5f) * step;
                float h = HmAt(wx, wz);
                int gi = I(Mathf.Clamp((int)wx, 0, G - 1), Mathf.Clamp((int)wz, 0, G - 1));
                float f = ForestMask(wx, wz);
                Color c = Color.Lerp(new Color(0.62f, 0.62f, 0.45f), new Color(0.36f, 0.42f, 0.3f), f);
                if (h > 100f) c = Color.Lerp(c, new Color(0.93f, 0.94f, 0.95f), SS(100f, 112f, h));
                if (soft[gi] > 0.08f && softT[gi] == 1) c = Color.Lerp(c, new Color(0.5f, 0.4f, 0.28f), 0.7f);
                // hillshade
                float e = 2.5f;
                Vector3 n = new Vector3(HmAt(wx - e, wz) - HmAt(wx + e, wz), 2f * e, HmAt(wx, wz - e) - HmAt(wx, wz + e)).normalized;
                float shade = Mathf.Clamp01(Vector3.Dot(n, light)) * 0.55f + 0.55f;
                c *= shade;
                // contours every 10 m
                float hc = h / 10f;
                if (Mathf.Abs(hc - Mathf.Round(hc)) < 0.06f && h > WL + 1f) c *= 0.82f;
                if (h < WL) c = Color.Lerp(new Color(0.42f, 0.52f, 0.56f), new Color(0.28f, 0.38f, 0.44f), Mathf.Clamp01((WL - h) / 3f));
                float d = roadD[gi], hw = roadHW[gi];
                if (d < hw + 1.5f && h >= WL - 0.5f)
                {
                    var k = (RoadKind)(roadK[gi] - 1);
                    Color rc = k == RoadKind.Asphalt ? new Color(0.25f, 0.25f, 0.26f) : k == RoadKind.Gravel ? new Color(0.9f, 0.86f, 0.74f) : new Color(0.78f, 0.62f, 0.42f);
                    Color edge = new Color(0.15f, 0.13f, 0.11f);
                    c = d < hw - 0.5f ? rc : Color.Lerp(c, edge, 0.75f);
                }
                c = Color.Lerp(c, paper, 0.12f);
                px[z * R + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            string path = Out + "/MapTexture.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.isReadable = true;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            map.mapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            EditorUtility.SetDirty(map);
        }

        // ================================================================ systems

        static Transform Marker(Transform parent, string name, Vector2 p, float yaw, float lift = 0.6f)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(new Vector3(p.x, HmAt(p.x, p.y) + lift, p.y), Quaternion.Euler(0, yaw, 0));
            return t;
        }

        static void Systems(Terrain terrain, MapInfo map, Camera cam)
        {
            var game = new GameObject("Game");
            var gm = game.AddComponent<GameManager>();
            game.AddComponent<PlayerController>();
            gm.map = map;
            var markers = new GameObject("Markers").transform;
            markers.SetParent(game.transform, false);
            gm.garageSlots = MapLayout.GarageSlots.Select((p, i) => Marker(markers, "GarageSlot" + i, p, MapLayout.GarageSlotYaw)).ToArray();
            gm.garageSpawn = gm.garageSlots[1];
            gm.truckPrefabs = TruckCatalog.All.Select(s => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Prefabs/Trucks/{s.model}.prefab")).ToArray();
            gm.trailerPrefabs = new[] { "Trailer_Scout", "Trailer_Stake", "Trailer_Semi" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Prefabs/Trailers/{n}.prefab")).ToArray();
            gm.trailerSpawns = MapLayout.TrailerSpawns.Select((t, i) => Marker(markers, "TrailerSpawn" + i, t.pos, t.yaw, 0.4f)).ToArray();
            gm.magnumSpawn = Marker(markers, "MagnumSpawn", MapLayout.MagnumSpawn.pos, MapLayout.MagnumSpawn.yaw);
            gm.titleCameraPos = Marker(markers, "TitleCamera", new Vector2(1262, 262), 0, 9f);
            gm.titleCameraLook = Marker(markers, "TitleLook", new Vector2(1300, 232), 0, 1.5f);
            cam.transform.SetPositionAndRotation(gm.titleCameraPos.position, Quaternion.LookRotation(gm.titleCameraLook.position - gm.titleCameraPos.position));

            // optional systems added when their scripts exist (UI, audio, bootstrap)
            foreach (var typeName in new[] { "Offroad.UI.UIRoot", "Offroad.Audio.AudioManager", "Offroad.Gameplay.GameBootstrap" })
            {
                var type = System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName)).FirstOrDefault(t => t != null);
                if (type != null) game.AddComponent(type);
            }
        }
    }
}
