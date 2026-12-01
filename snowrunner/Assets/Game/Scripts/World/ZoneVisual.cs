using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Glowing outline that hugs the terrain around a zone, plus a soft light column. Built at
    /// runtime so it always matches the terrain (and the deformed mud) under it.
    /// </summary>
    [RequireComponent(typeof(Zone))]
    public class ZoneVisual : MonoBehaviour
    {
        public Material material;
        public float wallHeight = 0.75f;
        Zone zone;
        GameObject ring;
        Material inst;
        float shown = 1f;

        void Start()
        {
            zone = GetComponent<Zone>();
            Build();
        }

        void Build()
        {
            if (!material) material = Resources.Load<Material>("M_Zone");
            ring = new GameObject("ZoneRing");
            ring.transform.SetParent(transform, false);
            var mf = ring.AddComponent<MeshFilter>();
            var mr = ring.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            inst = new Material(material);
            Color c = zone.ZoneColor;
            inst.SetColor("_Color", new Color(c.r, c.g, c.b, 0.55f));
            inst.SetFloat("_Intensity", 0.9f);
            mr.sharedMaterial = inst;

            var terrain = Terrain.activeTerrain;
            float hx = zone.size.x * 0.5f, hz = zone.size.y * 0.5f;
            // perimeter samples
            int perSide = Mathf.Max(4, Mathf.CeilToInt(Mathf.Max(hx, hz) * 2f / 1.5f));
            var pts = new System.Collections.Generic.List<Vector3>();
            Vector3[] corners = { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz) };
            for (int s = 0; s < 4; s++)
                for (int i = 0; i < perSide; i++)
                    pts.Add(Vector3.Lerp(corners[s], corners[(s + 1) % 4], i / (float)perSide));
            int n = pts.Count;
            var verts = new Vector3[(n + 1) * 2];
            var uvs = new Vector2[(n + 1) * 2];
            var cols = new Color[(n + 1) * 2];
            float perim = 0f;
            for (int i = 0; i <= n; i++)
            {
                Vector3 lp = pts[i % n];
                Vector3 wp = transform.TransformPoint(lp);
                float gy = terrain ? terrain.SampleHeight(wp) + terrain.transform.position.y : wp.y;
                if (SoftGround.Instance) gy += SoftGround.Instance.Sample(wp, out _, out _, out _);
                Vector3 baseW = new Vector3(wp.x, gy + 0.05f, wp.z);
                Vector3 baseL = transform.InverseTransformPoint(baseW);
                if (i > 0) perim += Vector3.Distance(pts[(i - 1) % n], lp);
                verts[i * 2] = baseL;
                verts[i * 2 + 1] = baseL + Vector3.up * wallHeight;
                uvs[i * 2] = new Vector2(perim / 4f, 0);
                uvs[i * 2 + 1] = new Vector2(perim / 4f, 1);
                cols[i * 2] = new Color(1, 1, 1, 0.75f);
                cols[i * 2 + 1] = new Color(1, 1, 1, 0f);
            }
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int a = i * 2, b = a + 1, c2 = a + 2, d = a + 3;
                tris[i * 6] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = c2;
                tris[i * 6 + 3] = b; tris[i * 6 + 4] = d; tris[i * 6 + 5] = c2;
            }
            var mesh = new Mesh { name = "ZoneRing" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = cols;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
        }

        void Update()
        {
            if (!ring) return;
            bool on = zone.Active;
            shown = Mathf.MoveTowards(shown, on ? 1f : 0f, Time.deltaTime * 2f);
            ring.SetActive(shown > 0.01f);
        }
    }
}
