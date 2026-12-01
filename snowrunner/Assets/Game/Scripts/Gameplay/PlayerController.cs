using System;
using System.Collections.Generic;
using System.Linq;
using Offroad.CameraRig;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;

namespace Offroad.Gameplay
{
    /// <summary>
    /// What the player can do right now: zone detection (towers, visits, discoveries), the context
    /// prompts (garage, fuel, repair, loading, unloading) and global keys (map, pause, camera...).
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        public static PlayerController Instance { get; private set; }

        public struct Prompt
        {
            public string text;
            public bool enabled;
            public Action action;
        }

        public readonly List<Zone> inside = new List<Zone>();
        public readonly List<Prompt> prompts = new List<Prompt>();
        readonly HashSet<Zone> previous = new HashSet<Zone>();
        float discoverTimer;

        public static event Action OpenGarage, OpenMap, OpenPause, AskRecover, Horn;
        public static event Action<Zone> OpenCargo;
        public static event Action<string> Message;

        void Awake() => Instance = this;

        GameManager gm => GameManager.Instance;

        void Update()
        {
            if (gm == null || gm.State != GameState.Playing || !gm.Active) { prompts.Clear(); return; }
            var t = gm.Active;
            Vector3 p = t.transform.position;

            // ---- zones
            inside.Clear();
            foreach (var z in Zone.All)
                if (z.Active && z.Contains(p)) inside.Add(z);
            foreach (var z in inside)
            {
                if (previous.Contains(z)) continue;
                OnEnter(z, t);
            }
            previous.Clear();
            foreach (var z in inside) previous.Add(z);

            // ---- discoveries
            discoverTimer -= Time.deltaTime;
            if (discoverTimer <= 0f)
            {
                discoverTimer = 0.5f;
                gm.DiscoverNear(p, 70f);
                foreach (var hu in FindObjectsByType<HiddenUpgrade>())
                    if (!gm.data.foundUpgrades.Contains(hu.upgradeId) && Vector3.Distance(hu.transform.position, p) < hu.radius + 3f)
                        gm.FoundUpgrade(hu);
                foreach (var other in gm.unowned.ToList())
                    if (other && Vector3.Distance(other.transform.position, p) < 14f)
                        gm.DiscoverTruck(other, "find_magnum");
            }

            BuildPrompts(t);

            // ---- input
            if (GameInput.Down(GameInput.Interact) && (t.GetComponent<Winch>()?.state ?? Winch.State.Idle) != Winch.State.Aiming)
            {
                var pr = prompts.FirstOrDefault(x => x.enabled && x.action != null);
                pr.action?.Invoke();
            }
            if (GameInput.Down(GameInput.Map)) OpenMap?.Invoke();
            if (GameInput.Down(GameInput.Pause) && (t.GetComponent<Winch>()?.state ?? Winch.State.Idle) != Winch.State.Aiming) OpenPause?.Invoke();
            if (GameInput.Down(GameInput.CameraMode) && TruckCamera.Instance) TruckCamera.Instance.CycleMode();
            if (GameInput.Down(GameInput.Horn)) Horn?.Invoke();
            if (GameInput.Down(GameInput.Recover)) AskRecover?.Invoke();
            if (!t.engineOn && GameInput.Down(GameInput.Throttle))
            {
                if (t.TryStartEngine()) Message?.Invoke("Двигатель запущен");
                else Message?.Invoke(t.fuel <= 0f ? "Нет топлива" : "Двигатель не заводится");
            }
        }

        void OnEnter(Zone z, Truck t)
        {
            if (!gm.data.discovered.Contains(z.id)) gm.data.discovered.Add(z.id);
            switch (z.type)
            {
                case PoiType.Watchtower: gm.RevealTower(z); break;
                case PoiType.Visit: gm.contracts.Visit(z.id); break;
            }
        }

        // ---------------------------------------------------------------- prompts

        void BuildPrompts(Truck t)
        {
            prompts.Clear();
            foreach (var z in inside)
            {
                switch (z.type)
                {
                    case PoiType.Garage:
                        prompts.Add(new Prompt { text = "Гараж", enabled = true, action = () => OpenGarage?.Invoke() });
                        break;
                    case PoiType.Fuel:
                    {
                        int cost = gm.RefuelCost(t);
                        bool full = t.fuel >= t.spec.fuel - 0.5f;
                        prompts.Add(new Prompt
                        {
                            text = full ? "Бак полон" : $"Заправить  ${cost:N0}", enabled = !full && gm.Money >= cost,
                            action = () => { if (gm.Refuel(t, false)) { Message?.Invoke($"Заправлено: {t.spec.fuel:F0} л"); Refuelled?.Invoke(); } }
                        });
                        break;
                    }
                    case PoiType.Repair:
                    {
                        int cost = gm.RepairCost(t);
                        prompts.Add(new Prompt
                        {
                            text = cost <= 0 ? "Ремонт не нужен" : $"Ремонт  ${cost:N0}", enabled = cost > 0 && gm.Money >= cost,
                            action = () => { if (gm.Repair(t, false)) { Message?.Invoke("Машина отремонтирована"); Repaired?.Invoke(); } }
                        });
                        break;
                    }
                    case PoiType.Loading:
                        prompts.Add(new Prompt { text = "Погрузка: " + z.label, enabled = true, action = () => OpenCargo?.Invoke(z) });
                        break;
                    case PoiType.Delivery:
                    {
                        int n = DeliverableCount(t, z);
                        if (n > 0) prompts.Add(new Prompt { text = $"Разгрузить ({n})", enabled = true, action = () => Deliver(t, z) });
                        else if (CarriesUnneeded(t, z, out string why)) prompts.Add(new Prompt { text = why, enabled = false });
                        break;
                    }
                }
            }
        }

        public static event Action Refuelled, Repaired, Unloaded;

        public IEnumerable<CargoBed> Beds(Truck t)
        {
            var b = GameManager.ActiveBed(t);
            if (b) yield return b;
            var hitch = t.GetComponent<TrailerHitch>();
            if (hitch && hitch.attached && hitch.attached.bed) yield return hitch.attached.bed;
        }

        int DeliverableCount(Truck t, Zone z)
        {
            var need = new Dictionary<CargoType, int>();
            int n = 0;
            foreach (var bed in Beds(t))
                foreach (var c in bed.items)
                {
                    if (!need.ContainsKey(c)) need[c] = gm.contracts.Needed(z.id, c);
                    if (need[c] > 0) { need[c]--; n++; }
                }
            return n;
        }

        bool CarriesUnneeded(Truck t, Zone z, out string why)
        {
            why = null;
            foreach (var bed in Beds(t))
                foreach (var c in bed.items)
                {
                    var inactive = gm.contracts.WantsButInactive(z.id, c);
                    if (inactive != null) { why = $"Примите «{inactive.title}» на карте"; return true; }
                }
            return false;
        }

        void Deliver(Truck t, Zone z)
        {
            int delivered = 0;
            foreach (var bed in Beds(t).ToList())
            {
                foreach (var c in bed.items.ToList())
                {
                    if (gm.contracts.Needed(z.id, c) <= 0) continue;
                    if (gm.contracts.TryDeliver(z.id, c))
                    {
                        bed.Unload(c);
                        delivered++;
                    }
                }
            }
            if (delivered > 0)
            {
                Message?.Invoke($"Разгружено: {delivered}");
                Unloaded?.Invoke();
                gm.SaveGame();
            }
        }

        /// <summary>Load cargo from a zone onto the truck (or its trailer if the truck is full).</summary>
        public string LoadCargo(Truck t, Zone z, CargoType c)
        {
            string firstReason = null;
            foreach (var bed in Beds(t))
            {
                if (bed.CanLoad(c, out string why))
                {
                    bed.Load(c);
                    if (!string.IsNullOrEmpty(z.oneShotFlag)) gm.SetFlag(z.oneShotFlag);
                    Loaded?.Invoke();
                    return null;
                }
                firstReason ??= why;
            }
            return firstReason ?? "Нет грузовой платформы. Установите её в гараже или прицепите прицеп.";
        }

        public static event Action Loaded;

        public bool UnloadAny(Truck t, CargoType c)
        {
            foreach (var bed in Beds(t))
                if (bed.Unload(c)) { Unloaded?.Invoke(); return true; }
            return false;
        }
    }
}
