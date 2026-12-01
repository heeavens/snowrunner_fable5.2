using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Offroad.World
{
    /// <summary>
    /// Deformable mud / snow layer. The terrain is the hard bottom; this layer is a thickness field
    /// on top of it, stored in 9.6 m chunks at 15 cm resolution. Wheels compact it (pressure above
    /// bearing capacity), spinning tyres dig it out, and the removed soil piles into side berms.
    /// Ruts persist for the session.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SoftGround : MonoBehaviour
    {
        public static SoftGround Instance { get; private set; }

        public SoftGroundData data;
        public Terrain terrain;
        public Material mudMaterial;
        public Material snowMaterial;
        public float visualRadius = 120f;
        public float fullResRadius = 50f;

        public const int N = 64;
        public const float Cell = 0.15f;
        public const float ChunkSize = N * Cell;
        const int V = N + 1;
        const float Lift = 0.02f;

        class Chunk
        {
            public int cx, cz;
            public Vector3 origin;
            public float[] hard, h, h0, disturb, wet;
            public byte[] type;
            public bool anySoft, modified, dirty;
            public SoftType majority;
            public GameObject go;
            public Mesh mesh;
            public int lod = -1;
            public float lastVisible;
            public float minY, maxY;
        }

        readonly Dictionary<long, Chunk> chunks = new Dictionary<long, Chunk>();
        readonly HashSet<long> emptyChunks = new HashSet<long>();
        readonly List<Chunk> dirtyList = new List<Chunk>();
        readonly List<long> scratchKeys = new List<long>();
        float nextScan;
        Transform focusCamera;

        static readonly Vector3[] vertBuf = new Vector3[V * V];
        static readonly Vector3[] normBuf = new Vector3[V * V];
        static readonly Color32[] colBuf = new Color32[V * V];

        public static System.Action<Vector3, SoftType, float> OnDig; // pos, type, amount (for particles)

        void Awake()
        {
            Instance = this;
            if (!terrain) terrain = Terrain.activeTerrain;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        // ---------------------------------------------------------------- sampling

        /// <summary>Deterministic base thickness: baked map plus lumpy micro-detail.</summary>
        public float BaseThickness(float x, float z, out SoftType type, out float wet)
        {
            type = SoftType.None;
            wet = 0f;
            if (data == null) return 0f;
            float d = data.Sample(x, z, out type, out wet);
            if (d <= 0.001f) return 0f;
            float n1 = Mathf.PerlinNoise(x * 0.31f + 17.3f, z * 0.31f + 5.1f);
            float n2 = Mathf.PerlinNoise(x * 1.9f + 3.7f, z * 1.9f + 41.2f);
            d *= 0.82f + 0.36f * n1;
            d += (n2 - 0.5f) * 0.05f * Mathf.Clamp01(d * 6f);
            return Mathf.Max(0f, d);
        }

        /// <summary>Current soft thickness at a point (metres), its type, the untouched thickness and wetness.</summary>
        public float Sample(Vector3 p, out SoftType type, out float baseThickness, out float wet)
        {
            int cx = Mathf.FloorToInt(p.x / ChunkSize), cz = Mathf.FloorToInt(p.z / ChunkSize);
            if (chunks.TryGetValue(Key(cx, cz), out var c) && c.anySoft)
            {
                float u = (p.x - c.origin.x) / Cell, v = (p.z - c.origin.z) / Cell;
                int i = Mathf.Clamp((int)u, 0, N - 1), j = Mathf.Clamp((int)v, 0, N - 1);
                float fx = Mathf.Clamp01(u - i), fz = Mathf.Clamp01(v - j);
                int a = j * V + i, b = a + 1, cc = a + V, d = cc + 1;
                float h = Bil(c.h, a, b, cc, d, fx, fz);
                baseThickness = Bil(c.h0, a, b, cc, d, fx, fz);
                wet = Bil(c.wet, a, b, cc, d, fx, fz);
                type = (SoftType)c.type[fx < 0.5f ? (fz < 0.5f ? a : cc) : (fz < 0.5f ? b : d)];
                if (type == SoftType.None && h > 0.001f) type = c.majority;
                return h;
            }
            float t = BaseThickness(p.x, p.z, out type, out wet);
            baseThickness = t;
            return t;
        }

        static float Bil(float[] arr, int a, int b, int c, int d, float fx, float fz) =>
            Mathf.Lerp(Mathf.Lerp(arr[a], arr[b], fx), Mathf.Lerp(arr[c], arr[d], fx), fz);

        // ---------------------------------------------------------------- deformation

        /// <summary>
        /// Press a tyre footprint into the soft layer.
        /// pressure: contact pressure (Pa). slip: tyre slip speed (m/s). dig: tyre dig factor.
        /// Returns the rut depth under the footprint centre after deformation.
        /// </summary>
        public float Press(Vector3 centre, Vector3 forward, float width, float length, float pressure, float slip,
            float dig, float dt)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            float halfW = width * 0.5f, halfL = length * 0.5f;
            float bermW = Mathf.Max(0.3f, width * 0.6f);
            float reach = halfW + bermW + Cell;
            float ext = Mathf.Abs(forward.x) * halfL + Mathf.Abs(right.x) * reach;
            float extZ = Mathf.Abs(forward.z) * halfL + Mathf.Abs(right.z) * reach;

            float removed = 0f;
            int bermCount = 0;
            // pass 1: compaction + digging under the footprint
            ForCells(centre, ext, extZ, (c, idx, wx, wz) =>
            {
                float h0 = c.h0[idx];
                if (h0 <= 0.002f) return;
                float dx = wx - centre.x, dz = wz - centre.z;
                float lu = dx * forward.x + dz * forward.z;
                float lv = dx * right.x + dz * right.z;
                float av = Mathf.Abs(lv), au = Mathf.Abs(lu);
                if (au <= halfL && av <= halfW)
                {
                    var t = (SoftType)c.type[idx];
                    if (t == SoftType.None) t = c.majority;
                    float edge = Mathf.Clamp01((halfW - av) / (halfW * 0.45f + 0.01f)) *
                                 Mathf.Clamp01((halfL - au) / (halfL * 0.5f + 0.01f));
                    float h = c.h[idx];
                    float compaction = 1f - h / Mathf.Max(0.02f, h0);
                    float bearing = SoftSoil.BearingBase(t) + SoftSoil.BearingCompaction(t) * Mathf.Max(0f, compaction);
                    float excess = (pressure - bearing) / bearing;
                    float dh = 0f;
                    if (excess > 0f) dh += SoftSoil.SinkRate(t) * Mathf.Min(excess, 3f) * dt;
                    dh += SoftSoil.DigRate(t) * Mathf.Min(slip, 8f) * dig * dt * (0.4f + 0.6f * Mathf.Clamp01(h / 0.15f));
                    dh *= edge;
                    dh = Mathf.Min(dh, 0.01f);
                    float nh = Mathf.Max(0f, h - dh);
                    removed += (h - nh);
                    c.h[idx] = nh;
                    c.disturb[idx] = Mathf.Min(1f, c.disturb[idx] + edge * (0.5f + slip * 0.2f) * dt * 6f);
                    c.wet[idx] = Mathf.Min(1f, c.wet[idx] + (h - nh) * 3f);
                    c.modified = true;
                    MarkDirty(c);
                }
                else if (av > halfW && av <= halfW + bermW && au <= halfL)
                {
                    bermCount++;
                }
            });

            // pass 2: push the removed soil to the sides as berms (some is lost as spray / compaction)
            if (removed > 0f && bermCount > 0)
            {
                float add = removed * 0.5f / bermCount;
                ForCells(centre, ext, extZ, (c, idx, wx, wz) =>
                {
                    float h0 = c.h0[idx];
                    if (h0 <= 0.002f) return;
                    float dx = wx - centre.x, dz = wz - centre.z;
                    float lu = dx * forward.x + dz * forward.z;
                    float av = Mathf.Abs(dx * right.x + dz * right.z);
                    if (av > halfW && av <= halfW + bermW && Mathf.Abs(lu) <= halfL)
                    {
                        float k = 1f - (av - halfW) / bermW;
                        float cap = h0 * 1.12f + 0.06f;
                        c.h[idx] = Mathf.Min(cap, c.h[idx] + add * 2f * k);
                        c.disturb[idx] = Mathf.Min(1f, c.disturb[idx] + 0.05f);
                        MarkDirty(c);
                    }
                });
                if (slip > 1.5f && OnDig != null) OnDig(centre, SoftType.Mud, removed);
            }

            float rut = 0f;
            Sample(centre, out _, out float b, out _);
            float cur = Sample(centre, out _, out _, out _);
            rut = Mathf.Max(0f, b - cur);
            return rut;
        }

        delegate void CellAction(Chunk c, int idx, float wx, float wz);

        void ForCells(Vector3 centre, float extX, float extZ, CellAction act)
        {
            float x0 = centre.x - extX, x1 = centre.x + extX, z0 = centre.z - extZ, z1 = centre.z + extZ;
            int cx0 = Mathf.FloorToInt(x0 / ChunkSize), cx1 = Mathf.FloorToInt(x1 / ChunkSize);
            int cz0 = Mathf.FloorToInt(z0 / ChunkSize), cz1 = Mathf.FloorToInt(z1 / ChunkSize);
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                var c = GetOrCreate(cx, cz);
                if (c == null || !c.anySoft) continue;
                int i0 = Mathf.Max(0, Mathf.CeilToInt((x0 - c.origin.x) / Cell));
                int i1 = Mathf.Min(N, Mathf.FloorToInt((x1 - c.origin.x) / Cell));
                int j0 = Mathf.Max(0, Mathf.CeilToInt((z0 - c.origin.z) / Cell));
                int j1 = Mathf.Min(N, Mathf.FloorToInt((z1 - c.origin.z) / Cell));
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    act(c, j * V + i, c.origin.x + i * Cell, c.origin.z + j * Cell);
            }
        }

        void MarkDirty(Chunk c)
        {
            if (c.dirty) return;
            c.dirty = true;
            dirtyList.Add(c);
        }

        Chunk GetOrCreate(int cx, int cz)
        {
            long k = Key(cx, cz);
            if (chunks.TryGetValue(k, out var c)) return c;
            if (emptyChunks.Contains(k)) return null;
            if (!ChunkHasSoft(cx, cz))
            {
                emptyChunks.Add(k);
                return null;
            }
            c = BuildChunkData(cx, cz);
            chunks[k] = c;
            return c;
        }

        bool ChunkHasSoft(int cx, int cz)
        {
            if (data == null) return false;
            float ox = cx * ChunkSize, oz = cz * ChunkSize;
            for (float z = -1f; z <= ChunkSize + 1f; z += 1f)
            for (float x = -1f; x <= ChunkSize + 1f; x += 1f)
                if (data.Sample(ox + x, oz + z, out _, out _) > 0.001f) return true;
            return false;
        }

        Chunk BuildChunkData(int cx, int cz)
        {
            var c = new Chunk
            {
                cx = cx, cz = cz,
                origin = new Vector3(cx * ChunkSize, 0f, cz * ChunkSize),
                hard = new float[V * V], h = new float[V * V], h0 = new float[V * V],
                disturb = new float[V * V], wet = new float[V * V], type = new byte[V * V]
            };
            int mud = 0, snow = 0;
            float tY = terrain ? terrain.transform.position.y : 0f;
            c.minY = float.MaxValue;
            c.maxY = float.MinValue;
            for (int j = 0; j < V; j++)
            for (int i = 0; i < V; i++)
            {
                int idx = j * V + i;
                float x = c.origin.x + i * Cell, z = c.origin.z + j * Cell;
                float hy = terrain ? terrain.SampleHeight(new Vector3(x, 0f, z)) + tY : 0f;
                float d = BaseThickness(x, z, out var t, out float w);
                c.hard[idx] = hy;
                c.h[idx] = c.h0[idx] = d;
                c.wet[idx] = w;
                c.type[idx] = (byte)t;
                if (d > 0.002f)
                {
                    c.anySoft = true;
                    if (t == SoftType.Snow) snow++;
                    else mud++;
                }
                c.minY = Mathf.Min(c.minY, hy);
                c.maxY = Mathf.Max(c.maxY, hy + d);
            }
            c.majority = snow > mud ? SoftType.Snow : SoftType.Mud;
            return c;
        }

        // ---------------------------------------------------------------- visuals

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam) focusCamera = cam.transform;
            if (focusCamera && Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.2f;
                ScanVisible(focusCamera.position);
            }

            // Rebuild dirty meshes, nearest first, bounded per frame.
            if (dirtyList.Count > 0)
            {
                Vector3 cp = focusCamera ? focusCamera.position : Vector3.zero;
                dirtyList.Sort((a, b) =>
                    (a.origin - cp).sqrMagnitude.CompareTo((b.origin - cp).sqrMagnitude));
                int budget = 10;
                for (int n = 0; n < dirtyList.Count && budget > 0; n++)
                {
                    var c = dirtyList[n];
                    c.dirty = false;
                    if (c.go) RebuildMesh(c);
                    dirtyList.RemoveAt(n);
                    n--;
                    budget--;
                }
                // Chunks without visuals don't need rebuilding; drop their flags.
                for (int n = dirtyList.Count - 1; n >= 0; n--)
                    if (!dirtyList[n].go) { dirtyList[n].dirty = false; dirtyList.RemoveAt(n); }
            }
        }

        void ScanVisible(Vector3 cp)
        {
            int r = Mathf.CeilToInt(visualRadius / ChunkSize);
            int ccx = Mathf.FloorToInt(cp.x / ChunkSize), ccz = Mathf.FloorToInt(cp.z / ChunkSize);
            float now = Time.unscaledTime;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ccx + dx, cz = ccz + dz;
                Vector3 centre = new Vector3((cx + 0.5f) * ChunkSize, cp.y, (cz + 0.5f) * ChunkSize);
                float dist = Vector2.Distance(new Vector2(centre.x, centre.z), new Vector2(cp.x, cp.z));
                if (dist > visualRadius) continue;
                var c = GetOrCreate(cx, cz);
                if (c == null || !c.anySoft) continue;
                int lod = dist < fullResRadius ? 0 : (dist < visualRadius * 0.7f ? 1 : 2);
                c.lastVisible = now;
                if (!c.go) CreateVisual(c);
                if (c.lod != lod)
                {
                    c.lod = lod;
                    RebuildMesh(c);
                }
            }

            // Retire far chunks; keep data only when the player has deformed it.
            scratchKeys.Clear();
            foreach (var kv in chunks)
            {
                var c = kv.Value;
                if (c.go && now - c.lastVisible > 1.0f)
                {
                    Destroy(c.mesh);
                    Destroy(c.go);
                    c.go = null;
                    c.lod = -1;
                    if (!c.modified) scratchKeys.Add(kv.Key);
                }
            }
            foreach (var k in scratchKeys) chunks.Remove(k);
        }

        void CreateVisual(Chunk c)
        {
            c.go = new GameObject($"Soft_{c.cx}_{c.cz}");
            c.go.layer = gameObject.layer;
            c.go.transform.SetParent(transform, false);
            c.go.transform.position = c.origin;
            var mf = c.go.AddComponent<MeshFilter>();
            var mr = c.go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = c.majority == SoftType.Snow ? snowMaterial : mudMaterial;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            c.mesh = new Mesh { name = c.go.name };
            c.mesh.indexFormat = IndexFormat.UInt32;
            c.mesh.MarkDynamic();
            mf.sharedMesh = c.mesh;
        }

        void RebuildMesh(Chunk c)
        {
            int step = c.lod <= 0 ? 1 : (c.lod == 1 ? 2 : 4);
            int n = N / step, vv = n + 1;
            int count = vv * vv;
            for (int j = 0; j < vv; j++)
            for (int i = 0; i < vv; i++)
            {
                int si = i * step, sj = j * step, idx = sj * V + si;
                float y = c.hard[idx] + c.h[idx] + Lift;
                int o = j * vv + i;
                vertBuf[o] = new Vector3(si * Cell, y, sj * Cell);

                // central differences on the surface for normals
                int il = Mathf.Max(0, si - step), ir = Mathf.Min(N, si + step);
                int jd = Mathf.Max(0, sj - step), ju = Mathf.Min(N, sj + step);
                float hl = c.hard[sj * V + il] + c.h[sj * V + il], hr = c.hard[sj * V + ir] + c.h[sj * V + ir];
                float hd = c.hard[jd * V + si] + c.h[jd * V + si], hu = c.hard[ju * V + si] + c.h[ju * V + si];
                normBuf[o] = new Vector3((hl - hr) / ((ir - il) * Cell), 1f, (hd - hu) / ((ju - jd) * Cell)).normalized;

                float h0 = c.h0[idx];
                float rut = h0 > 0.01f ? Mathf.Clamp01((h0 - c.h[idx]) / Mathf.Max(0.08f, h0 * 0.7f)) : 0f;
                float vis = Mathf.Clamp01((c.h[idx] - 0.004f) / 0.03f);
                if (h0 > 0.01f) vis = Mathf.Max(vis, Mathf.Clamp01((h0 - 0.004f) / 0.03f) * 0.999f);
                colBuf[o] = new Color32(
                    (byte)(Mathf.Clamp01(c.disturb[idx]) * 255),
                    (byte)(Mathf.Clamp01(c.wet[idx]) * 255),
                    (byte)(rut * 255),
                    (byte)(vis * 255));
            }

            var verts = new Vector3[count];
            var norms = new Vector3[count];
            var cols = new Color32[count];
            System.Array.Copy(vertBuf, verts, count);
            System.Array.Copy(normBuf, norms, count);
            System.Array.Copy(colBuf, cols, count);

            var tris = new List<int>(n * n * 6);
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * vv + i, b = a + 1, d = a + vv, e = d + 1;
                if (cols[a].a == 0 && cols[b].a == 0 && cols[d].a == 0 && cols[e].a == 0) continue;
                tris.Add(a); tris.Add(d); tris.Add(b);
                tris.Add(b); tris.Add(d); tris.Add(e);
            }

            c.mesh.Clear();
            c.mesh.vertices = verts;
            c.mesh.normals = norms;
            c.mesh.colors32 = cols;
            c.mesh.SetTriangles(tris, 0);
            c.mesh.RecalculateBounds();
        }

        /// <summary>Reset every rut (new game / load).</summary>
        public void ResetAll()
        {
            foreach (var c in chunks.Values)
            {
                if (c.go) { Destroy(c.mesh); Destroy(c.go); }
            }
            chunks.Clear();
            emptyChunks.Clear();
            dirtyList.Clear();
        }
    }
}
