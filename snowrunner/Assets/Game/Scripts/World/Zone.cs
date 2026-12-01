using System.Collections.Generic;
using Offroad.Gameplay;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// An area on the ground with a gameplay meaning (garage, fuel, loading, delivery, watchtower...).
    /// Detection is a simple oriented-box test against the active truck, so no trigger colliders.
    /// </summary>
    public class Zone : MonoBehaviour
    {
        public string id;
        public string label;
        public PoiType type;
        public Vector2 size = new Vector2(16f, 16f);   // local X / Z extents
        public List<CargoType> cargo = new List<CargoType>();   // loading zones
        public string flagRequired;   // zone inactive until this world flag is set
        public string flagBlocked;    // zone inactive once this flag is set
        public string contractRequired; // zone only exists while this contract is active
        public string oneShotFlag;    // set when cargo is taken here (single pickup)
        public string region;         // watchtower id that reveals it on the map

        public static readonly List<Zone> All = new List<Zone>();

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        public bool Contains(Vector3 p)
        {
            Vector3 l = transform.InverseTransformPoint(p);
            return Mathf.Abs(l.x) <= size.x * 0.5f && Mathf.Abs(l.z) <= size.y * 0.5f && l.y > -6f && l.y < 12f;
        }

        public bool Active
        {
            get
            {
                var gm = GameManager.Instance;
                if (!string.IsNullOrEmpty(flagRequired) && (gm == null || !gm.HasFlag(flagRequired))) return false;
                if (!string.IsNullOrEmpty(flagBlocked) && gm != null && gm.HasFlag(flagBlocked)) return false;
                if (!string.IsNullOrEmpty(contractRequired) && (gm == null || gm.contracts.State(contractRequired) != ContractState.Active)) return false;
                return true;
            }
        }

        public Color ZoneColor
        {
            get
            {
                switch (type)
                {
                    case PoiType.Loading: return Palette.ZoneLoad;
                    case PoiType.Delivery: return Palette.ZoneDeliver;
                    case PoiType.Garage:
                    case PoiType.Fuel:
                    case PoiType.Repair: return Palette.ZoneService;
                    case PoiType.Watchtower: return Palette.ZoneTower;
                    default: return Palette.Amber;
                }
            }
        }

        public static Zone Find(string id) => All.Find(z => z.id == id);

        void OnDrawGizmos()
        {
            Gizmos.color = ZoneColor;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up, new Vector3(size.x, 2f, size.y));
        }
    }
}
