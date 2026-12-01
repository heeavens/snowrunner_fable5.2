using UnityEngine;

namespace Offroad.Vehicles
{
    /// <summary>Marks a world object the winch can hook onto (pole, boulder, stump...).</summary>
    public class WinchAnchor : MonoBehaviour
    {
        public Vector3 localPoint = new Vector3(0f, 1f, 0f);
        public string label = "Опора";
    }
}
