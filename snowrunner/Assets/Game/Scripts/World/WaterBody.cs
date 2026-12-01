using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>A flat body of water: lake, river reach or flooded pit.</summary>
    public class WaterBody : MonoBehaviour
    {
        public float level = 20f;
        public Vector2 min = new Vector2(-1e5f, -1e5f);
        public Vector2 max = new Vector2(1e5f, 1e5f);
        [Tooltip("Current along +X/+Z in m/s, pushes vehicles gently downstream.")]
        public Vector2 current;

        void OnEnable() => WaterSystem.Register(this);
        void OnDisable() => WaterSystem.Unregister(this);

        public bool Contains(float x, float z) => x >= min.x && x <= max.x && z >= min.y && z <= max.y;
    }
}
