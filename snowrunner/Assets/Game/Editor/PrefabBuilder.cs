using System.Collections.Generic;
using System.IO;
using System.Linq;
using Offroad.Gameplay;
using Offroad.Vehicles;
using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    public static class PrefabBuilder
    {
        const string Models = "Assets/Game/Models";
        const string PrefabDir = "Assets/Game/Prefabs";
        const string CargoDir = "Assets/Game/Resources/Cargo";

        static Dictionary<string, Material> shared;
        static PhysicsMaterial bodyPhys;

        [MenuItem("Offroad/2. Build Vehicle Prefabs")]
        public static void Run()
        {
            Directory.CreateDirectory(PrefabDir + "/Trucks");
            Directory.CreateDirectory(PrefabDir + "/Trailers");
            Directory.CreateDirectory(CargoDir);
            EnsureLayer("Vehicle", 8);
            BuildShared();
            foreach (var s in TruckCatalog.All) BuildTruck(s);
            BuildTrailers();
            BuildCargo();
            AssetDatabase.SaveAssets();
            Debug.Log("[Offroad] Vehicle prefabs built.");
        }

        public static void EnsureLayer(string name, int index)
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            var p = layers.GetArrayElementAtIndex(index);
            if (p.stringValue != name)
            {
                p.stringValue = name;
                tm.ApplyModifiedProperties();
            }
        }

        // ------------------------------------------------------------------ materials

        static Material V(string name, Color c, float metallic, float smooth, float accept = 1f, Texture2D detail = null,
            float detailScale = 1f, float detailStrength = 0f, Texture2D normal = null, float bump = 0f, Color? emission = null)
        {
            var m = new Material(Shader.Find("Offroad/Vehicle"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_DirtAccept", accept);
            m.SetTexture("_DirtMap", AssetSetup.T("brown_mud_03", "diff"));
            m.SetTexture("_DirtNormal", AssetSetup.T("brown_mud_03", "nor"));
            m.SetFloat("_Dirt", 0.12f);
            if (detail)
            {
                m.SetTexture("_BaseMap", detail);
                m.SetFloat("_DetailScale", detailScale);
                m.SetFloat("_DetailStrength", detailStrength);
            }
            if (normal)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", bump);
            }
            if (emission.HasValue) m.SetColor("_EmissionColor", emission.Value);
            return AssetSetup.SaveMat(m, "V_" + name);
        }

        static Material Matte(Material m, float mudScale)
        {
            m.SetFloat("_MudSmooth", 0.12f);
            m.SetFloat("_DirtScale", mudScale);
            m.SetFloat("_DirtBottom", 0.4f);
            m.SetFloat("_DirtTop", 1.2f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void BuildShared()
        {
            shared = new Dictionary<string, Material>
            {
                ["Chrome"] = V("Chrome", new Color(0.86f, 0.86f, 0.87f), 1f, 0.88f, 0.7f),
                ["Black"] = V("Black", new Color(0.035f, 0.035f, 0.037f), 0f, 0.35f),
                ["Rubber"] = Matte(V("Rubber", new Color(0.045f, 0.045f, 0.047f), 0f, 0.12f, 1f, AssetSetup.T("asphalt_03", "diff"), 1.6f, 0.2f), 2.2f),
                ["Rim"] = Matte(V("Rim", new Color(0.55f, 0.55f, 0.57f), 0.75f, 0.42f), 1.6f),
                ["Light"] = V("Light", new Color(0.9f, 0.9f, 0.85f), 0f, 0.95f, 0.3f, emission: new Color(0.15f, 0.14f, 0.12f)),
                ["Tail"] = V("Tail", new Color(0.55f, 0.03f, 0.03f), 0f, 0.85f, 0.3f, emission: new Color(0.25f, 0.01f, 0f)),
                ["Amber"] = V("Amber", new Color(0.95f, 0.5f, 0.06f), 0f, 0.85f, 0.3f, emission: new Color(0.12f, 0.05f, 0f)),
                ["Metal"] = V("Metal", new Color(0.09f, 0.09f, 0.1f), 0.55f, 0.35f, 1f, AssetSetup.T("metal_plate", "diff"), 1.2f, 0.4f),
                ["Rust"] = V("Rust", new Color(0.36f, 0.2f, 0.11f), 0.4f, 0.25f, 1f, AssetSetup.T("rusty_metal_02", "diff"), 0.8f, 0.8f),
                ["Wood"] = V("Wood", new Color(0.55f, 0.45f, 0.34f), 0f, 0.2f, 1f, AssetSetup.T("rough_wood", "diff"), 1.4f, 0.9f, AssetSetup.T("rough_wood", "nor"), 0.8f),
                ["Interior"] = V("Interior", new Color(0.07f, 0.07f, 0.075f), 0f, 0.15f, 0f),
                ["Strap"] = V("Strap", new Color(0.85f, 0.55f, 0.08f), 0f, 0.3f),
                ["Concrete"] = V("Concrete", new Color(0.62f, 0.61f, 0.57f), 0f, 0.1f, 1f, AssetSetup.T("concrete_floor_worn_001", "diff"), 1.2f, 0.9f),
                ["Brick"] = V("Brick", new Color(0.6f, 0.3f, 0.2f), 0f, 0.15f, 1f, AssetSetup.T("red_brick_03", "diff"), 1f, 0.8f),
                ["Wrap"] = V("Wrap", new Color(0.8f, 0.83f, 0.84f), 0f, 0.7f),
                ["Crate"] = V("Crate", new Color(0.55f, 0.44f, 0.3f), 0f, 0.2f, 1f, AssetSetup.T("weathered_planks", "diff"), 1.2f, 0.9f),
                ["Stencil"] = V("Stencil", new Color(0.08f, 0.08f, 0.08f), 0f, 0.2f),
                ["Barrel"] = V("Barrel", new Color(0.16f, 0.33f, 0.56f), 0.4f, 0.45f),
                ["Steel"] = V("Steel", new Color(0.42f, 0.43f, 0.45f), 0.95f, 0.6f, 0.6f),
                ["Bark"] = V("Bark", new Color(0.6f, 0.5f, 0.42f), 0f, 0.1f, 1f, AssetSetup.T("pine_bark", "diff"), 1.2f, 1f, AssetSetup.T("pine_bark", "nor"), 1f),
                ["LogEnd"] = V("LogEnd", new Color(0.72f, 0.57f, 0.38f), 0f, 0.15f),
            };
            var glass = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetColor("_BaseColor", new Color(0.05f, 0.07f, 0.08f, 0.55f));
            glass.SetFloat("_Smoothness", 0.96f);
            glass.SetFloat("_Metallic", 0.1f);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            glass.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            glass.SetInt("_ZWrite", 0);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue = 3000;
            shared["Glass"] = AssetSetup.SaveMat(glass, "V_Glass");

            bodyPhys = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/Game/Materials/PM_Body.physicMaterial");
            if (!bodyPhys)
            {
                bodyPhys = new PhysicsMaterial("PM_Body") { dynamicFriction = 0.35f, staticFriction = 0.4f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
                AssetDatabase.CreateAsset(bodyPhys, "Assets/Game/Materials/PM_Body.physicMaterial");
            }
        }

        static Material MapMaterial(string fbxMatName, Material paint, Material paint2)
        {
            string n = fbxMatName.Split('.')[0];
            if (n == "Paint") return paint;
            if (n == "Paint2") return paint2;
            return shared.TryGetValue(n, out var m) ? m : shared["Metal"];
        }

        // ------------------------------------------------------------------ helpers

        static GameObject MeshChild(Transform parent, GameObject src, string name, Material paint, Material paint2, int layer)
        {
            var mf = src.GetComponent<MeshFilter>();
            var mr = src.GetComponent<MeshRenderer>();
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            // the FBX carries the axis fix-up as an object rotation; keep it
            go.transform.localRotation = src.transform.localRotation;
            go.transform.localScale = src.transform.localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mr.sharedMaterials.Select(mm => MapMaterial(mm ? mm.name : "Metal", paint, paint2)).ToArray();
            return go;
        }

        static Transform Point(Transform parent, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        static void Box(GameObject go, Vector3 min, Vector3 max)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = (min + max) * 0.5f;
            b.size = max - min;
            b.sharedMaterial = bodyPhys;
        }

        // Mesh children keep the FBX node's 180° turn, so points and boxes given in truck space
        // must be converted into the child's frame or they end up mirrored front-to-back.
        static Transform PointIn(Transform host, Transform truckRoot, string name, Vector3 truckLocal)
        {
            var t = new GameObject(name).transform;
            t.SetParent(host, false);
            t.position = truckRoot.TransformPoint(truckLocal);
            t.rotation = truckRoot.rotation;
            return t;
        }

        static void BoxIn(GameObject go, Transform truckRoot, Vector3 min, Vector3 max)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = go.transform.InverseTransformPoint(truckRoot.TransformPoint((min + max) * 0.5f));
            Vector3 size = go.transform.InverseTransformVector(truckRoot.TransformVector(max - min));
            b.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            b.sharedMaterial = bodyPhys;
        }

        // ------------------------------------------------------------------ trucks

        static void BuildTruck(TruckSpec s)
        {
            string fbx = $"{Models}/Trucks/{s.model}.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (!model) { Debug.LogWarning("Missing model " + fbx); return; }
            Transform Src(string n) => model.transform.Cast<Transform>().FirstOrDefault(t => t.name == n);

            var paint = V(s.id + "_Paint", s.paint, 0.35f, 0.62f);
            var paint2 = V(s.id + "_Paint2", s.paint2, 0.35f, 0.62f);
            // mud climbs to about the sills, splatter fades out below the windows
            float top = s.id == TruckCatalog.Pickup ? 1.45f : s.id == TruckCatalog.Medium ? 1.9f : 2.1f;
            foreach (var pm in new[] { paint, paint2 })
            {
                pm.SetFloat("_DirtBottom", top * 0.45f);
                pm.SetFloat("_DirtTop", top);
                pm.SetFloat("_MudSmooth", 0.28f);
            }
            int layer = 8;

            var root = new GameObject(s.model) { layer = layer };
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = s.mass;
            rb.linearDamping = 0.02f;
            rb.angularDamping = 0.35f;
            var truck = root.AddComponent<Truck>();
            truck.specId = s.id;
            var vis = root.AddComponent<TruckVisuals>();

            var body = MeshChild(root.transform, Src("Body").gameObject, "Body", paint, paint2, layer);
            MeshChild(root.transform, Src("Glass").gameObject, "Glass", paint, paint2, layer);

            // compound colliders roughly following the bodywork
            var cols = new GameObject("Colliders") { layer = layer };
            cols.transform.SetParent(root.transform, false);
            float frontZ = s.winchPoint.z - 0.1f, rearZ = s.hitchPoint.z + 0.05f;
            if (s.id == TruckCatalog.Pickup)
            {
                Box(cols, new Vector3(-0.97f, 0.62f, -1.0f), new Vector3(0.97f, 1.45f, 2.72f));
                Box(cols, new Vector3(-0.88f, 1.45f, -0.98f), new Vector3(0.88f, 2.0f, 0.5f));
                Box(cols, new Vector3(-0.97f, 0.62f, -2.75f), new Vector3(0.97f, 1.0f, -1.0f));
                Box(cols, new Vector3(-0.97f, 1.0f, -2.6f), new Vector3(-0.83f, 1.45f, -1.0f));
                Box(cols, new Vector3(0.83f, 1.0f, -2.6f), new Vector3(0.97f, 1.45f, -1.0f));
            }
            else if (s.id == TruckCatalog.Medium)
            {
                Box(cols, new Vector3(-1.12f, 0.85f, 1.45f), new Vector3(1.12f, 1.5f, 4.1f));
                Box(cols, new Vector3(-0.6f, 1.5f, 1.55f), new Vector3(0.6f, 1.95f, 3.78f));
                Box(cols, new Vector3(-1.05f, 1.15f, -0.4f), new Vector3(1.05f, 2.75f, 1.55f));
                Box(cols, new Vector3(-0.55f, 0.82f, -4.1f), new Vector3(0.55f, 1.12f, 1.45f));
            }
            else
            {
                Box(cols, new Vector3(-1.22f, 0.9f, 1.8f), new Vector3(1.22f, 1.7f, 4.7f));
                Box(cols, new Vector3(-0.66f, 1.7f, 1.8f), new Vector3(0.66f, 2.15f, 4.45f));
                Box(cols, new Vector3(-1.16f, 1.2f, -0.3f), new Vector3(1.16f, 2.95f, 1.8f));
                Box(cols, new Vector3(-0.55f, 0.88f, -4.6f), new Vector3(0.55f, 1.2f, 1.8f));
            }

            // add-ons
            GameObject Addon(string n)
            {
                var src = Src(n);
                return src ? MeshChild(root.transform, src.gameObject, n, paint, paint2, layer) : null;
            }
            vis.flatbed = Addon("Addon_Flatbed");
            vis.saddle = Addon("Addon_Saddle");
            vis.logCarrier = Addon("Addon_LogCarrier");
            vis.fuelTank = Addon("Addon_FuelTank");
            vis.winchModel = Addon("Winch");
            vis.snorkel = Addon("Snorkel");

            CargoBed Bed(GameObject host, int slots, float length, Vector3 origin, bool logs = false, bool small = false)
            {
                if (!host) return null;
                var bed = host.AddComponent<CargoBed>();
                bed.slots = slots;
                bed.length = length;
                bed.logsOnly = logs;
                bed.smallOnly = small;
                bed.origin = PointIn(host.transform, root.transform, "CargoOrigin", origin);
                return bed;
            }
            if (s.id == TruckCatalog.Pickup)
            {
                Bed(body, 1, 1.45f, new Vector3(0f, 1.005f, -1.08f), small: true);
            }
            else if (s.id == TruckCatalog.Medium)
            {
                Bed(vis.flatbed, 4, 3.4f, new Vector3(0f, 1.425f, -0.6f));
                if (vis.flatbed) BoxIn(vis.flatbed, root.transform, new Vector3(-1.2f, 1.25f, -4.05f), new Vector3(1.2f, 1.42f, -0.55f));
            }
            else
            {
                Bed(vis.flatbed, 6, 4.0f, new Vector3(0f, 1.505f, -0.52f));
                Bed(vis.logCarrier, 4, 3.6f, new Vector3(0f, 1.5f, -0.6f), logs: true);
                if (vis.flatbed) BoxIn(vis.flatbed, root.transform, new Vector3(-1.25f, 1.3f, -4.55f), new Vector3(1.25f, 1.5f, -0.45f));
            }

            // axles
            var axList = new List<Transform>();
            for (int a = 0; a < s.axles.Length; a++)
            {
                var src = Src("Axle_" + a);
                if (!src) continue;
                var ax = MeshChild(root.transform, src.gameObject, "Axle_" + a, paint, paint2, layer);
                axList.Add(ax.transform);
            }
            vis.axles = axList.ToArray();

            // wheel meshes per tyre type
            Mesh M(string n) => Src(n) ? Src(n).GetComponent<MeshFilter>().sharedMesh : null;
            Mesh road = M("Wheel_road"), at = M("Wheel_at") ?? M("Wheel_ot"), ot = M("Wheel_ot") ?? at, mud = M("Wheel_mud") ?? ot;
            Mesh droad = M("WheelDual_road"), dat = M("WheelDual_at") ?? droad;
            vis.tyreMeshes = new List<TruckVisuals.TyreMesh>
            {
                new TruckVisuals.TyreMesh { tyre = TyreType.Highway, single = road, dual = droad },
                new TruckVisuals.TyreMesh { tyre = TyreType.AllTerrain, single = at, dual = dat },
                new TruckVisuals.TyreMesh { tyre = TyreType.Offroad, single = ot, dual = dat },
                new TruckVisuals.TyreMesh { tyre = TyreType.Mud, single = mud, dual = dat },
                new TruckVisuals.TyreMesh { tyre = TyreType.Chains, single = mud, dual = dat },
            };
            var wheelSrc = Src("Wheel_road");
            var wheelMats = wheelSrc.GetComponent<MeshRenderer>().sharedMaterials.Select(mm => MapMaterial(mm.name, paint, paint2)).ToArray();
            for (int a = 0; a < s.axles.Length; a++)
            {
                var ax = s.axles[a];
                for (int side = -1; side <= 1; side += 2)
                {
                    var w = new GameObject($"Wheel_{a}_{(side < 0 ? "L" : "R")}") { layer = layer };
                    w.transform.SetParent(root.transform, false);
                    w.transform.localPosition = new Vector3(side * ax.track * 0.5f, ax.radius, ax.z);
                    var mesh = new GameObject("Mesh") { layer = layer };
                    mesh.transform.SetParent(w.transform, false);
                    mesh.transform.localRotation = (side < 0 ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity) * wheelSrc.localRotation;
                    mesh.AddComponent<MeshFilter>().sharedMesh = ax.dual ? droad : road;
                    mesh.AddComponent<MeshRenderer>().sharedMaterials = wheelMats;
                }
            }

            // points
            truck.winchPoint = Point(root.transform, "WinchPoint", s.winchPoint);
            truck.hitchPoint = Point(root.transform, "HitchPoint", s.hitchPoint);
            truck.saddlePoint = Point(root.transform, "SaddlePoint", s.saddlePoint);
            truck.cabCamera = Point(root.transform, "CabCamera", s.cabCamera);
            truck.cargoRoot = Point(root.transform, "CargoRoot", s.cargoOrigin);
            var fx = root.AddComponent<VehicleFX>();
            if (s.id == TruckCatalog.Pickup)
            {
                var e = Point(root.transform, "Exhaust", new Vector3(-0.32f, 0.6f, -2.72f));
                e.localRotation = Quaternion.Euler(-80f, 0f, 0f);
                fx.exhausts = new[] { e };
                fx.diesel = false;
            }
            else
            {
                float x = s.id == TruckCatalog.Medium ? 0.98f : 1.08f;
                float y = s.id == TruckCatalog.Medium ? 3.45f : 3.98f;
                float z = s.id == TruckCatalog.Medium ? -0.52f : -0.45f;
                fx.exhausts = new[] { Point(root.transform, "ExhaustL", new Vector3(-x, y, z)), Point(root.transform, "ExhaustR", new Vector3(x, y, z)) };
            }
            truck.exhaust = fx.exhausts[0];

            // headlights
            var lights = new List<Light>();
            float lz = s.id == TruckCatalog.Pickup ? 2.6f : s.id == TruckCatalog.Medium ? 3.82f : 4.5f;
            float ly = s.id == TruckCatalog.Pickup ? 1.17f : s.id == TruckCatalog.Medium ? 1.33f : 1.42f;
            float lx = s.id == TruckCatalog.Pickup ? 0.66f : s.id == TruckCatalog.Medium ? 0.88f : 0.92f;
            for (int side = -1; side <= 1; side += 2)
            {
                var lgo = new GameObject("Headlight") { layer = layer };
                lgo.transform.SetParent(root.transform, false);
                lgo.transform.localPosition = new Vector3(side * lx, ly, lz);
                lgo.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 45f;
                l.spotAngle = 60f;
                l.innerSpotAngle = 30f;
                l.intensity = 30f;
                l.color = new Color(1f, 0.92f, 0.78f);
                l.shadows = side > 0 ? LightShadows.Soft : LightShadows.None;
                l.enabled = false;
                lights.Add(l);
            }
            vis.lights = lights.ToArray();
            truck.headlights = vis.lights;
            vis.lampRenderers = new Renderer[0];

            // chassis contact, buoyancy points
            float wb0 = s.axles.Max(x => x.z), wb1 = s.axles.Min(x => x.z);
            float frame = s.id == TruckCatalog.Pickup ? 0.56f : s.id == TruckCatalog.Medium ? 0.80f : 0.86f;
            var belly = new List<Vector3>();
            for (int i = 0; i <= 4; i++)
            {
                float z = Mathf.Lerp(wb1 - 0.6f, wb0 + 0.6f, i / 4f);
                belly.Add(new Vector3(-0.4f, frame, z));
                belly.Add(new Vector3(0.4f, frame, z));
            }
            truck.bellyPoints = belly.ToArray();
            var floats = new List<Vector3>();
            foreach (float z in new[] { frontZ - 0.4f, (frontZ + rearZ) * 0.5f, rearZ + 0.4f })
            foreach (float x in new[] { -0.85f, 0.85f })
            {
                floats.Add(new Vector3(x, frame + 0.2f, z));
                floats.Add(new Vector3(x, frame + 0.9f, z));
            }
            truck.floatPoints = floats.ToArray();
            truck.bodyVolume = s.mass * 0.42f / 1000f;

            root.AddComponent<Winch>();
            root.AddComponent<TrailerHitch>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

            PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Trucks/{s.model}.prefab");
            Object.DestroyImmediate(root);
        }

        // ------------------------------------------------------------------ trailers

        struct TrailerDef
        {
            public string id, file, name;
            public CouplingType coupling;
            public Vector3 coupling_pt;
            public float mass, radius, width, track, travel;
            public float[] axleZ;
            public int slots;
            public float length;
            public Vector3 bedOrigin;
            public Vector3 colMin, colMax;
        }

        static void BuildTrailers()
        {
            var defs = new[]
            {
                new TrailerDef { id = "trailer_scout", file = "Trailer_Scout", name = "Прицеп-разведчик", coupling = CouplingType.Ball,
                    coupling_pt = new Vector3(0f, 0.64f, 2.15f), mass = 420f, radius = 0.36f, width = 0.24f, track = 1.62f, travel = 0.16f,
                    axleZ = new[] { 0f }, slots = 2, length = 2.1f, bedOrigin = new Vector3(0f, 0.77f, 0.86f),
                    colMin = new Vector3(-0.86f, 0.6f, -1.33f), colMax = new Vector3(0.86f, 0.95f, 0.93f) },
                new TrailerDef { id = "trailer_stake", file = "Trailer_Stake", name = "Прицеп-платформа", coupling = CouplingType.Pintle,
                    coupling_pt = new Vector3(0f, 0.95f, 3.8f), mass = 1700f, radius = 0.48f, width = 0.3f, track = 1.76f, travel = 0.18f,
                    axleZ = new[] { -0.12f, -1.2f }, slots = 4, length = 3.9f, bedOrigin = new Vector3(0f, 1.235f, 1.96f),
                    colMin = new Vector3(-1.16f, 0.95f, -2.0f), colMax = new Vector3(1.16f, 1.23f, 2.0f) },
                new TrailerDef { id = "trailer_semi", file = "Trailer_Semi", name = "Полуприцеп", coupling = CouplingType.KingPin,
                    coupling_pt = new Vector3(0f, 1.30f, 4.1f), mass = 4600f, radius = 0.5f, width = 0.6f, track = 1.84f, travel = 0.18f,
                    axleZ = new[] { -2.9f, -4.25f }, slots = 8, length = 9.3f, bedOrigin = new Vector3(0f, 1.555f, 4.5f),
                    colMin = new Vector3(-1.25f, 1.05f, -4.95f), colMax = new Vector3(1.25f, 1.55f, 4.6f) },
            };
            var paint = V("Trailer_Paint", Palette.Hex("#4F5A44"), 0.3f, 0.5f);
            var paint2 = V("Trailer_Paint2", Palette.Hex("#2E2E2E"), 0.3f, 0.5f);
            foreach (var d in defs)
            {
                string fbx = $"{Models}/Trailers/{d.file}.fbx";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (!model) { Debug.LogWarning("Missing " + fbx); continue; }
                Transform Src(string n) => model.transform.Cast<Transform>().FirstOrDefault(t => t.name == n);
                var root = new GameObject(d.file) { layer = 8 };
                var rb = root.AddComponent<Rigidbody>();
                rb.mass = d.mass;
                rb.angularDamping = 0.4f;
                var tr = root.AddComponent<Trailer>();
                tr.trailerId = d.id;
                tr.displayName = d.name;
                tr.coupling = d.coupling;
                tr.emptyMass = d.mass;
                tr.comLocal = new Vector3(0f, d.bedOrigin.y - 0.3f, (d.axleZ.Average() + d.coupling_pt.z) * 0.35f);
                MeshChild(root.transform, Src("Body").gameObject, "Body", paint, paint2, 8);
                Box(root, d.colMin, d.colMax);
                if (d.coupling == CouplingType.KingPin)
                {
                    Box(root, new Vector3(-0.6f, 0.12f, 2.45f), new Vector3(-0.36f, 1.05f, 2.75f));
                    Box(root, new Vector3(0.36f, 0.12f, 2.45f), new Vector3(0.6f, 1.05f, 2.75f));
                }
                else
                {
                    Box(root, new Vector3(-0.08f, 0.1f, d.coupling_pt.z - 0.7f), new Vector3(0.08f, d.coupling_pt.y, d.coupling_pt.z));
                }
                tr.couplingPoint = Point(root.transform, "Coupling", d.coupling_pt);
                var bed = root.AddComponent<CargoBed>();
                bed.slots = d.slots;
                bed.length = d.length;
                bed.origin = Point(root.transform, "CargoOrigin", d.bedOrigin);
                tr.bed = bed;

                var wheelSrc = Src("Wheel");
                var wmesh = wheelSrc.GetComponent<MeshFilter>().sharedMesh;
                var wmats = wheelSrc.GetComponent<MeshRenderer>().sharedMaterials.Select(mm => MapMaterial(mm.name, paint, paint2)).ToArray();
                float total = d.mass + 2000f;
                int nWheels = d.axleZ.Length * 2;
                for (int a = 0; a < d.axleZ.Length; a++)
                {
                    var axSrc = Src("Axle_" + a) ?? Src("Axle_0");
                    var axGo = MeshChild(root.transform, axSrc.gameObject, "Axle_" + a, paint, paint2, 8);
                    axGo.transform.localPosition = new Vector3(0f, d.radius, d.axleZ[a]);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var w = new GameObject($"Wheel_{a}_{(side < 0 ? "L" : "R")}") { layer = 8 };
                        w.transform.SetParent(root.transform, false);
                        w.transform.localPosition = new Vector3(side * d.track * 0.5f, d.radius, d.axleZ[a]);
                        var mesh = new GameObject("Mesh") { layer = 8 };
                        mesh.transform.SetParent(w.transform, false);
                        mesh.transform.localRotation = (side < 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity) * wheelSrc.localRotation;
                        mesh.AddComponent<MeshFilter>().sharedMesh = wmesh;
                        mesh.AddComponent<MeshRenderer>().sharedMaterials = wmats;
                        float share = total * 9.81f / nWheels;
                        float k = share / (d.travel * 0.4f);
                        tr.wheels.Add(new Wheel
                        {
                            name = w.name, axle = a, side = side, radius = d.radius, width = d.width, travel = d.travel,
                            mount = new Vector3(side * d.track * 0.5f, d.radius + d.travel * 0.6f, d.axleZ[a]),
                            spring = k, damper = 2f * 0.4f * Mathf.Sqrt(k * share / 9.81f), mass = 70f, visual = w.transform
                        });
                    }
                }
                var vis = root.AddComponent<TruckVisuals>();
                vis.axles = Enumerable.Range(0, d.axleZ.Length).Select(i => root.transform.Find("Axle_" + i)).ToArray();
                tr.tyre = TyreType.AllTerrain;
                float zf = d.colMax.z, zr = d.colMin.z;
                tr.floatPoints = new[]
                {
                    new Vector3(-0.8f, d.bedOrigin.y - 0.3f, zf - 0.3f), new Vector3(0.8f, d.bedOrigin.y - 0.3f, zf - 0.3f),
                    new Vector3(-0.8f, d.bedOrigin.y - 0.3f, zr + 0.3f), new Vector3(0.8f, d.bedOrigin.y - 0.3f, zr + 0.3f)
                };
                tr.bodyVolume = d.mass * 0.4f / 1000f;
                tr.bellyPoints = new[] { new Vector3(0f, d.bedOrigin.y - 0.45f, (zf + zr) * 0.5f) };
                root.AddComponent<VehicleFX>();
                PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Trailers/{d.file}.prefab");
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ cargo

        static void BuildCargo()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/Cargo/Cargo.fbx");
            if (!model) return;
            foreach (Transform t in model.transform)
            {
                var root = new GameObject(t.name);
                var g = MeshChild(root.transform, t.gameObject, "Mesh", shared["Wood"], shared["Metal"], 0);
                g.transform.localPosition = Vector3.zero;
                var r = g.GetComponent<MeshRenderer>();
                r.sharedMaterials = t.GetComponent<MeshRenderer>().sharedMaterials
                    .Select(mm => shared.TryGetValue(mm.name.Split('.')[0], out var m) ? m : shared["Metal"]).ToArray();
                PrefabUtility.SaveAsPrefabAsset(root, $"{CargoDir}/{t.name}.prefab");
                Object.DestroyImmediate(root);
            }
        }
    }
}
