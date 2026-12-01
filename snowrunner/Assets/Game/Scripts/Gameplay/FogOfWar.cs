using System;
using UnityEngine;

namespace Offroad.Gameplay
{
    /// <summary>Explored-area mask for the map screen (256×256 cells over the region).</summary>
    public class FogOfWar
    {
        public const int Res = 256;
        readonly byte[] cells = new byte[Res * Res];
        readonly Vector2 size;
        public int Version { get; private set; }

        public FogOfWar(Vector2 worldSize) => size = worldSize;

        public void Reveal(Vector3 world, float radius)
        {
            float cx = world.x / size.x * Res, cz = world.z / size.y * Res;
            float r = radius / size.x * Res;
            int x0 = Mathf.Max(0, (int)(cx - r - 1)), x1 = Mathf.Min(Res - 1, (int)(cx + r + 1));
            int z0 = Mathf.Max(0, (int)(cz - r - 1)), z1 = Mathf.Min(Res - 1, (int)(cz + r + 1));
            bool changed = false;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (z + 0.5f - cz) * (z + 0.5f - cz));
                if (d > r) continue;
                byte v = (byte)Mathf.Clamp(255 * Mathf.Clamp01((r - d) / Mathf.Max(1f, r * 0.25f)), 0, 255);
                int i = z * Res + x;
                if (v > cells[i]) { cells[i] = v; changed = true; }
            }
            if (changed) Version++;
        }

        public float At(Vector3 world)
        {
            int x = Mathf.Clamp((int)(world.x / size.x * Res), 0, Res - 1);
            int z = Mathf.Clamp((int)(world.z / size.y * Res), 0, Res - 1);
            return cells[z * Res + x] / 255f;
        }

        public byte this[int x, int z] => cells[z * Res + x];

        public float Explored
        {
            get
            {
                int n = 0;
                foreach (var c in cells) if (c > 128) n++;
                return n / (float)cells.Length;
            }
        }

        public string Serialize() => Convert.ToBase64String(cells);

        public void Deserialize(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            try
            {
                var b = Convert.FromBase64String(s);
                if (b.Length == cells.Length) Buffer.BlockCopy(b, 0, cells, 0, b.Length);
                Version++;
            }
            catch { }
        }
    }
}
