using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{

    /// <summary>
    /// Maps terrain splat layers to driving surfaces. Builds a byte map of the dominant layer once,
    /// so per-wheel lookups are a single array read.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class TerrainSurface : MonoBehaviour
    {
        public static TerrainSurface Instance { get; private set; }

        public Terrain terrain;
        public SurfaceType[] layerSurfaces;

        byte[] dominant;
        int res;
        Vector3 tPos, tSize;
        static readonly Dictionary<Collider, SurfaceType> tagCache = new Dictionary<Collider, SurfaceType>();

        void Awake()
        {
            Instance = this;
            if (!terrain) terrain = GetComponent<Terrain>();
            Build();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            tagCache.Clear();
        }

        void Build()
        {
            if (!terrain) return;
            var td = terrain.terrainData;
            res = td.alphamapResolution;
            tPos = terrain.transform.position;
            tSize = td.size;
            dominant = new byte[res * res];
            int layers = td.alphamapLayers;
            const int strip = 128;
            for (int y0 = 0; y0 < res; y0 += strip)
            {
                int h = Mathf.Min(strip, res - y0);
                var a = td.GetAlphamaps(0, y0, res, h);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < res; x++)
                {
                    int best = 0;
                    float bw = -1f;
                    for (int l = 0; l < layers; l++)
                    {
                        float w = a[y, x, l];
                        if (w > bw) { bw = w; best = l; }
                    }
                    dominant[(y0 + y) * res + x] = (byte)best;
                }
            }
        }

        public SurfaceType AtTerrain(Vector3 p)
        {
            if (dominant == null || layerSurfaces == null || layerSurfaces.Length == 0) return SurfaceType.Dirt;
            int x = Mathf.Clamp((int)((p.x - tPos.x) / tSize.x * res), 0, res - 1);
            int y = Mathf.Clamp((int)((p.z - tPos.z) / tSize.z * res), 0, res - 1);
            int l = dominant[y * res + x];
            return l < layerSurfaces.Length ? layerSurfaces[l] : SurfaceType.Dirt;
        }

        public static SurfaceType Of(Collider col, Vector3 p)
        {
            if (col is TerrainCollider)
                return Instance ? Instance.AtTerrain(p) : SurfaceType.Dirt;
            if (!tagCache.TryGetValue(col, out var s))
            {
                var tag = col.GetComponentInParent<SurfaceTag>();
                s = tag ? tag.surface : SurfaceType.Concrete;
                tagCache[col] = s;
            }
            return s;
        }
    }
}
