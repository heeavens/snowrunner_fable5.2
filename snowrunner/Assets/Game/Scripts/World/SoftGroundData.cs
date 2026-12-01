using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Baked map of the soft layer (mud / snow) that lies on top of the hard terrain.
    /// The terrain heightmap is the hard bottom; this map says how deep the soft layer is.
    /// </summary>
    public class SoftGroundData : ScriptableObject
    {
        public Vector2 origin;          // world XZ of sample (0,0)
        public float cellSize = 1f;     // metres between samples
        public int width, height;
        public float maxDepth = 1.2f;   // metres represented by byte 255
        public byte[] depth;            // soft layer thickness
        public byte[] type;             // SoftType per sample
        public byte[] wetness;          // 0..255, standing water / gloss

        public bool Contains(float x, float z)
        {
            float u = (x - origin.x) / cellSize, v = (z - origin.y) / cellSize;
            return u >= 0 && v >= 0 && u < width - 1 && v < height - 1;
        }

        /// <summary>Bilinear thickness in metres plus the dominant type.</summary>
        public float Sample(float x, float z, out SoftType t, out float wet)
        {
            t = SoftType.None;
            wet = 0f;
            if (depth == null) return 0f;
            float u = (x - origin.x) / cellSize, v = (z - origin.y) / cellSize;
            int x0 = Mathf.FloorToInt(u), z0 = Mathf.FloorToInt(v);
            if (x0 < 0 || z0 < 0 || x0 >= width - 1 || z0 >= height - 1) return 0f;
            float fx = u - x0, fz = v - z0;
            int i00 = z0 * width + x0, i10 = i00 + 1, i01 = i00 + width, i11 = i01 + 1;
            float d = Mathf.Lerp(Mathf.Lerp(depth[i00], depth[i10], fx), Mathf.Lerp(depth[i01], depth[i11], fx), fz);
            wet = Mathf.Lerp(Mathf.Lerp(wetness[i00], wetness[i10], fx), Mathf.Lerp(wetness[i01], wetness[i11], fx), fz) / 255f;
            int nearest = (fx < 0.5f ? (fz < 0.5f ? i00 : i01) : (fz < 0.5f ? i10 : i11));
            t = (SoftType)type[nearest];
            if (t == SoftType.None)
            {
                // Edge sample: borrow the type of any soft neighbour so thin edges still classify.
                if (type[i00] != 0) t = (SoftType)type[i00];
                else if (type[i10] != 0) t = (SoftType)type[i10];
                else if (type[i01] != 0) t = (SoftType)type[i01];
                else if (type[i11] != 0) t = (SoftType)type[i11];
            }
            return d / 255f * maxDepth;
        }
    }
}
