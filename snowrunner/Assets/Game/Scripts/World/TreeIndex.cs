using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>Spatial hash of terrain tree trunks for winch anchoring.</summary>
    public static class TreeIndex
    {
        const float Cell = 24f;
        static readonly Dictionary<long, List<Vector3>> grid = new Dictionary<long, List<Vector3>>();
        static Terrain built;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public static void Build(Terrain t)
        {
            grid.Clear();
            built = t;
            if (!t) return;
            var td = t.terrainData;
            Vector3 size = td.size, origin = t.transform.position;
            foreach (var inst in td.treeInstances)
            {
                var proto = td.treePrototypes[inst.prototypeIndex];
                // shrubs / bushes are not anchors
                if (proto.prefab && proto.prefab.name.Contains("Bush")) continue;
                Vector3 p = origin + Vector3.Scale(inst.position, size);
                long k = Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
                if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<Vector3>();
                list.Add(p);
            }
        }

        public static void Query(Vector3 p, float r, List<Vector3> results)
        {
            results.Clear();
            if (built == null && Terrain.activeTerrain) Build(Terrain.activeTerrain);
            int x0 = Mathf.FloorToInt((p.x - r) / Cell), x1 = Mathf.FloorToInt((p.x + r) / Cell);
            int z0 = Mathf.FloorToInt((p.z - r) / Cell), z1 = Mathf.FloorToInt((p.z + r) / Cell);
            float r2 = r * r;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (!grid.TryGetValue(Key(x, z), out var list)) continue;
                foreach (var t in list)
                    if ((t - p).sqrMagnitude <= r2) results.Add(t);
            }
        }

        public static void Clear()
        {
            grid.Clear();
            built = null;
        }
    }
}
