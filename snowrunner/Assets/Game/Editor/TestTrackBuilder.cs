using System.IO;
using Offroad.Vehicles;
using Offroad.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Offroad.EditorTools
{
    public static class TestTrackBuilder
    {
        const int Size = 320;

        [MenuItem("Offroad/Build Physics Test Track")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Assets/Game/Scenes");
            Directory.CreateDirectory("Assets/Game/Generated/Test");
            EnvironmentBuilder.EnsureFogFeature();
            var env = new GameObject("Environment").transform;
            EnvironmentBuilder.BuildLighting(env);
            EnvironmentBuilder.BuildVolume(env);

            // ---------------- terrain
            var td = new TerrainData { heightmapResolution = 513, alphamapResolution = 512 };
            td.size = new Vector3(Size, 60f, Size);
            int hr = td.heightmapResolution;
            var h = new float[hr, hr];
            for (int y = 0; y < hr; y++)
            for (int x = 0; x < hr; x++)
            {
                float wx = x / (float)(hr - 1) * Size, wz = y / (float)(hr - 1) * Size;
                float e = 12f + Mathf.PerlinNoise(wx * 0.012f, wz * 0.012f) * 3f + Mathf.PerlinNoise(wx * 0.05f, wz * 0.05f) * 0.6f;
                // hill for climbing
                float dh = Vector2.Distance(new Vector2(wx, wz), new Vector2(240f, 230f));
                e += Mathf.Clamp01(1f - dh / 70f) * 16f;
                // pond
                float dp = Vector2.Distance(new Vector2(wx, wz), new Vector2(90f, 230f));
                e -= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - dp / 38f)) * 5.2f;
                // flatten the test road strip
                if (wz > 120f && wz < 140f) e = Mathf.Lerp(e, 12.6f, Mathf.Clamp01(1f - Mathf.Abs(wz - 130f) / 10f));
                h[y, x] = e / 60f;
            }
            td.SetHeights(0, 0, h);
            td.terrainLayers = System.Array.ConvertAll(AssetSetup.Layers,
                l => AssetDatabase.LoadAssetAtPath<TerrainLayer>($"Assets/Game/Terrain/TL_{l.name}.terrainlayer"));
            int ar = td.alphamapResolution, nl = td.terrainLayers.Length;
            var a = new float[ar, ar, nl];
            for (int y = 0; y < ar; y++)
            for (int x = 0; x < ar; x++)
            {
                float wx = x / (float)ar * Size, wz = y / (float)ar * Size;
                int layer = 0;
                if (wz > 122f && wz < 138f) layer = 2;            // dirt road
                if (wz > 122f && wz < 138f && wx > 120f && wx < 200f) layer = 3; // mud strip
                if (Vector2.Distance(new Vector2(wx, wz), new Vector2(60f, 60f)) < 35f) layer = 6; // snow
                if (Vector2.Distance(new Vector2(wx, wz), new Vector2(240f, 230f)) < 30f) layer = 4; // rocky hilltop
                if (wx < 40f && wz > 110f && wz < 150f) layer = 5;  // gravel pad
                a[y, x, layer] = 1f;
            }
            td.SetAlphamaps(0, 0, a);
            AssetDatabase.CreateAsset(td, "Assets/Game/Generated/Test/TestTerrain.asset");
            var tgo = Terrain.CreateTerrainGameObject(td);
            tgo.name = "Terrain";
            var terrain = tgo.GetComponent<Terrain>();
            terrain.materialTemplate = TerrainMaterial();
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 160f;
            var ts = tgo.AddComponent<TerrainSurface>();
            ts.terrain = terrain;
            ts.layerSurfaces = System.Array.ConvertAll(AssetSetup.Layers, l => l.surface);

            // ---------------- soft layer
            var sd = ScriptableObject.CreateInstance<SoftGroundData>();
            sd.width = Size;
            sd.height = Size;
            sd.cellSize = 1f;
            sd.maxDepth = 1.2f;
            sd.depth = new byte[Size * Size];
            sd.type = new byte[Size * Size];
            sd.wetness = new byte[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                float d = 0f;
                SoftType t = SoftType.None;
                float wet = 0f;
                if (y > 122 && y < 138 && x > 116 && x < 204)
                {
                    float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(x - 116, 204 - x), Mathf.Min(y - 122, 138 - y)) / 5f);
                    float deep = x > 165 && x < 190 ? 0.85f : 0.45f;     // a deeper section
                    d = deep * edge;
                    t = SoftType.Mud;
                    wet = 0.5f + 0.3f * edge;
                }
                float ds = Vector2.Distance(new Vector2(x, y), new Vector2(60f, 60f));
                if (ds < 34f)
                {
                    d = 0.5f * Mathf.Clamp01((34f - ds) / 6f);
                    t = SoftType.Snow;
                    wet = 0f;
                }
                sd.depth[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(d / sd.maxDepth * 255f), 0, 255);
                sd.type[i] = (byte)t;
                sd.wetness[i] = (byte)(wet * 255f);
            }
            AssetDatabase.CreateAsset(sd, "Assets/Game/Generated/Test/TestSoft.asset");
            var sgo = new GameObject("SoftGround");
            var sg = sgo.AddComponent<SoftGround>();
            sg.data = sd;
            sg.terrain = terrain;
            sg.mudMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Mud.mat");
            sg.snowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Snow.mat");

            // ---------------- water
            var wgo = new GameObject("Pond");
            var wb = wgo.AddComponent<WaterBody>();
            wb.level = 10.4f;
            wb.min = new Vector2(45f, 185f);
            wb.max = new Vector2(135f, 275f);
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(plane.GetComponent<Collider>());
            plane.name = "WaterSurface";
            plane.transform.SetParent(wgo.transform, false);
            plane.transform.position = new Vector3(90f, 10.4f, 230f);
            plane.transform.localScale = new Vector3(9f, 1f, 9f);
            plane.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Water.mat");
            plane.layer = 4;

            // ---------------- trucks
            var cam = EnvironmentBuilder.BuildCamera(null);
            var boot = new GameObject("TestBootstrap").AddComponent<TestBootstrap>();
            var list = new System.Collections.Generic.List<Truck>();
            float z = 130f;
            foreach (var s in TruckCatalog.All)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Prefabs/Trucks/{s.model}.prefab");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                float x = 20f + list.Count * 0f;
                var p = new Vector3(60f + list.Count * 18f, 0f, z - 6f + list.Count * 6f);
                p.y = terrain.SampleHeight(p) + 0.6f;
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, 90f, 0f));
                list.Add(go.GetComponent<Truck>());
            }
            boot.trucks = list.ToArray();

            // a trailer to test coupling
            var tp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Trailers/Trailer_Stake.prefab");
            var tr = (GameObject)PrefabUtility.InstantiatePrefab(tp);
            var tpos = new Vector3(30f, 0f, 150f);
            tpos.y = terrain.SampleHeight(tpos) + 0.4f;
            tr.transform.SetPositionAndRotation(tpos, Quaternion.Euler(0, 90, 0));

            cam.transform.position = list[0].transform.position + new Vector3(-10f, 5f, -10f);
            EditorSceneManager.SaveScene(scene, "Assets/Game/Scenes/TestTrack.unity");
            Debug.Log("[Offroad] Test track built.");
        }

        public static Material TerrainMaterial()
        {
            string p = "Assets/Game/Materials/M_Terrain.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            m.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            AssetDatabase.CreateAsset(m, p);
            return m;
        }
    }
}
