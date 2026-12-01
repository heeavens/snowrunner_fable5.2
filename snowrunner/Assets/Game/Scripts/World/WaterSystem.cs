using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{

    public static class WaterSystem
    {
        static readonly List<WaterBody> bodies = new List<WaterBody>();
        public const float Density = 1000f;

        public static void Register(WaterBody b) { if (!bodies.Contains(b)) bodies.Add(b); }
        public static void Unregister(WaterBody b) => bodies.Remove(b);

        /// <summary>Highest water surface covering the point, if any.</summary>
        public static bool Level(Vector3 p, out float level, out Vector2 current)
        {
            level = float.NegativeInfinity;
            current = Vector2.zero;
            bool found = false;
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (!b.Contains(p.x, p.z)) continue;
                if (b.level > level)
                {
                    level = b.level;
                    current = b.current;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Water depth over terrain at a point (0 when dry).</summary>
        public static float Depth(Vector3 p)
        {
            if (!Level(p, out float lv, out _)) return 0f;
            var t = Terrain.activeTerrain;
            float g = t ? t.SampleHeight(p) + t.transform.position.y : 0f;
            return Mathf.Max(0f, lv - g);
        }
    }
}
