using UnityEngine;

namespace Offroad.Vehicles
{
    /// <summary>Couples / uncouples trailers to the truck's rear hitch or fifth wheel.</summary>
    public class TrailerHitch : MonoBehaviour
    {
        public Trailer attached;
        Truck truck;
        public static System.Action<Truck, Trailer> OnCoupled, OnUncoupled;
        public static System.Action<string> OnMessage;

        void Awake() => truck = GetComponent<Truck>();

        void Update()
        {
            if (!truck.controlled) return;
            if (GameInput.Down(GameInput.Trailer)) Toggle();
        }

        public void Toggle()
        {
            if (attached)
            {
                var t = attached;
                attached.Detach();
                attached = null;
                OnUncoupled?.Invoke(truck, t);
                return;
            }
            var best = FindCandidate(out var hitch, out string why);
            if (best == null)
            {
                OnMessage?.Invoke(why ?? "Рядом нет прицепа");
                return;
            }
            best.Attach(truck, hitch);
            attached = best;
            OnCoupled?.Invoke(truck, best);
        }

        public Trailer FindCandidate(out Transform hitch, out string why)
        {
            hitch = null;
            why = null;
            Trailer best = null;
            float bestD = 2.6f;
            foreach (var t in FindObjectsByType<Trailer>())
            {
                if (t.IsAttached || !t.couplingPoint) continue;
                Transform h = t.coupling == CouplingType.KingPin ? truck.saddlePoint : truck.hitchPoint;
                if (t.coupling == CouplingType.KingPin && truck.config.addon != AddonType.Saddle)
                {
                    if (Vector3.Distance(t.couplingPoint.position, truck.transform.TransformPoint(truck.spec.saddlePoint)) < 4f)
                        why = "Нужно седельное устройство";
                    continue;
                }
                if (!h) continue;
                float d = Vector3.Distance(t.couplingPoint.position, h.position);
                if (d < bestD)
                {
                    bestD = d;
                    best = t;
                    hitch = h;
                }
            }
            return best;
        }
    }
}
