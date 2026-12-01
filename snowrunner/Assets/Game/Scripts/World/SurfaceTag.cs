using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>Tag a non-terrain collider with the surface it represents (bridge planks, concrete pads...).</summary>
    public class SurfaceTag : MonoBehaviour
    {
        public SurfaceType surface = SurfaceType.Concrete;
    }
}
