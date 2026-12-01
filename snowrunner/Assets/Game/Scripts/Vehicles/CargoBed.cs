using System;
using System.Collections.Generic;
using Offroad.Gameplay;
using UnityEngine;

namespace Offroad.Vehicles
{
    /// <summary>Slots on a flatbed / pickup bed / trailer. Cargo is laid front to back.</summary>
    public class CargoBed : MonoBehaviour
    {
        public int slots = 4;
        public float length = 3.4f;          // usable deck length (m)
        public bool logsOnly;
        public bool smallOnly;                // pickup bed: 1-slot cargo only
        public Transform origin;              // front-centre of the deck surface

        public readonly List<CargoType> items = new List<CargoType>();
        readonly List<GameObject> visuals = new List<GameObject>();

        public event Action Changed;

        public int Used
        {
            get
            {
                int u = 0;
                foreach (var c in items) u += CargoCatalog.Get(c).slots;
                return u;
            }
        }

        public int Free => slots - Used;

        public float Mass
        {
            get
            {
                float m = 0f;
                foreach (var c in items) m += CargoCatalog.Get(c).mass;
                return m;
            }
        }

        public bool CanLoad(CargoType t, out string reason)
        {
            var d = CargoCatalog.Get(t);
            reason = null;
            if (!isActiveAndEnabled || slots <= 0) { reason = "Нет грузовой платформы"; return false; }
            if (d.logs != logsOnly) { reason = d.logs ? "Нужен сортиментовоз" : "Сортиментовоз возит только брёвна"; return false; }
            if (smallOnly && d.slots > 1) { reason = "Слишком большой груз для кузова"; return false; }
            if (d.slots > Free) { reason = "Недостаточно места"; return false; }
            return true;
        }

        public bool Load(CargoType t)
        {
            if (!CanLoad(t, out _)) return false;
            items.Add(t);
            Rebuild();
            return true;
        }

        public bool Unload(CargoType t)
        {
            int i = items.LastIndexOf(t);
            if (i < 0) return false;
            items.RemoveAt(i);
            Rebuild();
            return true;
        }

        public void Clear()
        {
            items.Clear();
            Rebuild();
        }

        public void SetItems(IEnumerable<CargoType> list)
        {
            items.Clear();
            items.AddRange(list);
            Rebuild();
        }

        void Rebuild()
        {
            foreach (var v in visuals) if (v) Destroy(v);
            visuals.Clear();
            var o = origin ? origin : transform;
            float slotLen = slots > 0 ? length / slots : 1f;
            float z = 0f;
            foreach (var c in items)
            {
                var d = CargoCatalog.Get(c);
                var prefab = Resources.Load<GameObject>("Cargo/" + d.model);
                float span = d.slots * slotLen;
                if (prefab)
                {
                    var go = Instantiate(prefab, o);
                    go.transform.localPosition = new Vector3(0f, 0f, -(z + span * 0.5f));
                    go.transform.localRotation = Quaternion.identity;
                    foreach (var col in go.GetComponentsInChildren<Collider>()) Destroy(col);
                    visuals.Add(go);
                }
                z += span;
            }
            Changed?.Invoke();
        }
    }
}
