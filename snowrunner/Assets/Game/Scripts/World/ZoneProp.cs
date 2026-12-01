using UnityEngine;

namespace Offroad.World
{
    /// <summary>Shows its child only while a linked zone is active (lost cargo crate, etc.).</summary>
    public class ZoneProp : MonoBehaviour
    {
        public Zone zone;
        public GameObject prop;

        void Update()
        {
            if (zone && prop && prop.activeSelf != zone.Active) prop.SetActive(zone.Active);
        }
    }
}
