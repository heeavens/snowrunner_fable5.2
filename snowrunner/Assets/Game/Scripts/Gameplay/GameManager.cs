using System;
using System.Collections.Generic;
using System.Linq;
using Offroad.CameraRig;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;

namespace Offroad.Gameplay
{
    public enum GameState { Title, Playing, Paused, Menu, Ending }

    /// <summary>
    /// Owns the profile (money, rank, flags), the fleet of trucks and trailers, contract progress,
    /// exploration, saving and the overall game state.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        public static event Action FlagsChanged, ProfileChanged, FleetChanged, StateChanged, ActiveTruckChanged;
        public static event Action<int> RankUp;
        public static event Action<string, string, Color> Notify;

        [Header("Scene references")]
        public MapInfo map;
        public Transform garageSpawn;
        public Transform[] garageSlots;
        public GameObject[] truckPrefabs;      // Bison, Atlant, Magnum
        public GameObject[] trailerPrefabs;    // scout, stake, semi
        public Transform[] trailerSpawns;      // same order as trailerPrefabs
        public Transform magnumSpawn;
        public Transform titleCameraPos, titleCameraLook;

        public SaveData data;
        public SettingsData settings;
        public GameState State { get; private set; } = GameState.Title;
        public readonly List<Truck> trucks = new List<Truck>();
        public readonly List<Trailer> trailers = new List<Trailer>();
        public readonly Dictionary<Truck, string> truckUid = new Dictionary<Truck, string>();
        public readonly HashSet<Truck> unowned = new HashSet<Truck>();
        public Truck Active { get; private set; }
        public FogOfWar fog;
        public readonly ContractSystem contracts = new ContractSystem();

        public static readonly int[] RankXp = { 0, 800, 2000, 3600, 5600, 8000, 11000, 14500, 18500, 23000 };
        public const float FuelPrice = 1.2f;
        public const float RepairPricePerPoint = 2.5f;
        public const int RecoverPrice = 400;

        float autosave;

        void Awake()
        {
            Instance = this;
            settings = SaveSystem.LoadSettings();
            fog = new FogOfWar(map ? map.size : new Vector2(1600, 1600));
            data = new SaveData();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ---------------------------------------------------------------- state

        public void SetState(GameState s)
        {
            State = s;
            Time.timeScale = s == GameState.Playing ? 1f : (s == GameState.Title ? 1f : 0f);
            if (Active) Active.controlled = s == GameState.Playing;
            if (TruckCamera.Instance) TruckCamera.Instance.InputEnabled = s == GameState.Playing;
            StateChanged?.Invoke();
        }

        public int Money => data.money;
        public int Xp => data.xp;

        public int Rank
        {
            get
            {
                int r = 1;
                for (int i = 0; i < RankXp.Length; i++) if (data.xp >= RankXp[i]) r = i + 1;
                return r;
            }
        }

        public float RankProgress
        {
            get
            {
                int r = Rank;
                if (r >= RankXp.Length) return 1f;
                return Mathf.InverseLerp(RankXp[r - 1], RankXp[r], data.xp);
            }
        }

        public void AddMoney(int m)
        {
            data.money += m;
            ProfileChanged?.Invoke();
        }

        public bool Spend(int m)
        {
            if (data.money < m) return false;
            data.money -= m;
            ProfileChanged?.Invoke();
            return true;
        }

        public void AddXp(int x)
        {
            int before = Rank;
            data.xp += x;
            ProfileChanged?.Invoke();
            if (Rank > before) RankUp?.Invoke(Rank);
        }

        public bool HasFlag(string f) => data != null && data.flags.Contains(f);

        public void SetFlag(string f)
        {
            if (string.IsNullOrEmpty(f) || data.flags.Contains(f)) return;
            data.flags.Add(f);
            FlagsChanged?.Invoke();
        }

        public void Toast(string title, string body, Color c) => Notify?.Invoke(title, body, c);

        // ---------------------------------------------------------------- new game / load

        public void NewGame()
        {
            ClearWorld();
            data = new SaveData();
            fog = new FogOfWar(map.size);
            contracts.Init(this, data);
            HookContracts();

            var bison = SpawnTruck(TruckCatalog.Pickup, Slot(0), null, true);
            SpawnTruck(TruckCatalog.Medium, Slot(1), null, true);
            var magnum = SpawnTruck(TruckCatalog.Heavy, magnumSpawn ? magnumSpawn : Slot(2), null, false);
            if (magnum)
            {
                magnum.fuel = magnum.spec.fuel * 0.2f;
                magnum.hpSuspension *= 0.6f;
                magnum.dirt = 0.85f;
            }
            for (int i = 0; i < trailerPrefabs.Length && i < trailerSpawns.Length; i++)
                SpawnTrailer(i, trailerSpawns[i].position, trailerSpawns[i].rotation, null);

            SetActive(bison, true);
            fog.Reveal(bison.transform.position, 160f);
            DiscoverNear(bison.transform.position, 160f);
            if (SoftGround.Instance) SoftGround.Instance.ResetAll();
            FleetChanged?.Invoke();
            ProfileChanged?.Invoke();
            FlagsChanged?.Invoke();
            SetState(GameState.Playing);
            SaveGame();
            Toast("Кедровый Ручей, Мичиган", "Найдите вышки, чтобы открыть карту и контракты региона.", Palette.Amber);
        }

        /// <summary>Park the starting fleet in front of the garage as a title-screen backdrop.</summary>
        public void PreviewFleet()
        {
            if (trucks.Count > 0) return;
            SpawnTruck(TruckCatalog.Pickup, Slot(0), null, true);
            SpawnTruck(TruckCatalog.Medium, Slot(1), null, true);
            var m = SpawnTruck(TruckCatalog.Heavy, Slot(2), null, true);
            foreach (var t in trucks) { t.dirt = 0.35f; t.engineOn = false; }
            if (m) m.dirt = 0.6f;
        }

        public bool LoadGame()
        {
            var d = SaveSystem.Load();
            if (d == null) return false;
            ClearWorld();
            data = d;
            fog = new FogOfWar(map.size);
            fog.Deserialize(d.fog);
            contracts.Init(this, data);
            HookContracts();
            foreach (var ts in d.trucks)
            {
                var t = SpawnTruck(ts.spec, null, ts, !ts.uid.StartsWith("unowned"));
                if (!t) continue;
            }
            foreach (var tr in d.trailers)
            {
                int idx = TrailerIndex(tr.id);
                if (idx < 0) continue;
                var trailer = SpawnTrailer(idx, tr.pos, tr.rot, tr.uid);
                trailer.bed.SetItems(tr.cargo);
                if (!string.IsNullOrEmpty(tr.attachedTo))
                {
                    var truck = truckUid.FirstOrDefault(kv => kv.Value == tr.attachedTo).Key;
                    if (truck)
                    {
                        var hitch = truck.GetComponent<TrailerHitch>();
                        var h = trailer.coupling == CouplingType.KingPin ? truck.saddlePoint : truck.hitchPoint;
                        trailer.Attach(truck, h);
                        hitch.attached = trailer;
                    }
                }
            }
            var act = truckUid.FirstOrDefault(kv => kv.Value == d.activeTruck).Key ?? trucks.FirstOrDefault(t => !unowned.Contains(t));
            SetActive(act, true);
            ApplyHiddenUpgradeVisuals();
            if (SoftGround.Instance) SoftGround.Instance.ResetAll();
            FleetChanged?.Invoke();
            ProfileChanged?.Invoke();
            FlagsChanged?.Invoke();
            SetState(GameState.Playing);
            return true;
        }

        void HookContracts()
        {
            contracts.Revealed += c => Toast(c.task ? "Новое задание" : "Новый контракт", c.title, Palette.Amber);
            contracts.Accepted += c => Toast("Принято", c.title, Palette.Moss);
            contracts.Progressed += (c, i) => Toast(c.title, $"{c.objectives[i].text}: {contracts.Progress(c.id, i)}/{(c.objectives[i].type == ObjectiveType.Deliver ? c.objectives[i].count : 1)}", Palette.Bone);
            contracts.Completed += c =>
            {
                Toast(c.task ? "Задание выполнено" : "Контракт выполнен", $"{c.title}\n+${c.money:N0}   +{c.xp} опыта" + (string.IsNullOrEmpty(c.completionText) ? "" : "\n" + c.completionText), Palette.Amber);
                SaveGame();
                if (contracts.AllDone && !data.endingShown)
                {
                    data.endingShown = true;
                    RegionComplete?.Invoke();
                }
            };
        }

        public static event Action RegionComplete;

        void ClearWorld()
        {
            foreach (var t in trucks) if (t) Destroy(t.gameObject);
            foreach (var t in trailers) if (t) Destroy(t.gameObject);
            trucks.Clear();
            trailers.Clear();
            truckUid.Clear();
            unowned.Clear();
            Active = null;
        }

        Transform Slot(int i) => garageSlots != null && garageSlots.Length > i ? garageSlots[i] : garageSpawn;

        int SpecIndex(string spec) => TruckCatalog.All.FindIndex(s => s.id == spec);
        int TrailerIndex(string id) => Array.FindIndex(trailerPrefabs, p => p && p.GetComponent<Trailer>().trailerId == id);

        public Truck SpawnTruck(string spec, Transform at, TruckSave save, bool owned)
        {
            int idx = SpecIndex(spec);
            if (idx < 0 || idx >= truckPrefabs.Length) return null;
            Vector3 pos = save != null ? save.pos : at.position;
            Quaternion rot = save != null ? save.rot : at.rotation;
            var go = Instantiate(truckPrefabs[idx], pos, rot);
            var truck = go.GetComponent<Truck>();
            if (save != null)
            {
                truck.config = save.config ?? TruckConfig.Default(truck.spec);
                truck.ApplyConfig();
                truck.fuel = save.fuel;
                truck.hpEngine = save.hpEngine;
                truck.hpGearbox = save.hpGearbox;
                truck.hpSuspension = save.hpSuspension;
                truck.hpTank = save.hpTank;
                truck.suspensionHealth = truck.hpSuspension / Mathf.Max(1f, truck.spec.durSuspension);
                truck.dirt = save.dirt;
            }
            var vis = truck.GetComponent<TruckVisuals>();
            if (vis) vis.Apply();
            foreach (var b in truck.GetComponentsInChildren<CargoBed>(true))
                b.Changed += () => truck.SetCargoMass(ActiveBed(truck) ? ActiveBed(truck).Mass : 0f);
            var bed = ActiveBed(truck);
            if (bed && save != null) bed.SetItems(save.cargo);
            string uid = save != null ? save.uid : (owned ? "" : "unowned_") + Guid.NewGuid().ToString("N").Substring(0, 8);
            trucks.Add(truck);
            truckUid[truck] = uid;
            if (!owned) unowned.Add(truck);
            truck.controlled = false;
            truck.OnEngineStall += () => { if (truck == Active) Toast("Двигатель заглох", truck.flooded ? "Воздухозаборник под водой. Двигатель повреждён." : "Закончилось топливо.", Palette.Rust); };
            return truck;
        }

        Trailer SpawnTrailer(int idx, Vector3 pos, Quaternion rot, string uid)
        {
            var go = Instantiate(trailerPrefabs[idx], pos, rot);
            var tr = go.GetComponent<Trailer>();
            trailers.Add(tr);
            tr.name = tr.trailerId + "_" + (uid ?? Guid.NewGuid().ToString("N").Substring(0, 6));
            return tr;
        }

        public static CargoBed ActiveBed(Truck t)
        {
            foreach (var b in t.GetComponentsInChildren<CargoBed>(true))
                if (b.gameObject.activeInHierarchy && b.slots > 0) return b;
            return null;
        }

        public bool IsOwned(Truck t) => t && !unowned.Contains(t);

        public void SetActive(Truck t, bool snapCamera)
        {
            if (!t) return;
            if (Active) Active.controlled = false;
            Active = t;
            t.controlled = State == GameState.Playing || State == GameState.Title;
            if (TruckCamera.Instance) TruckCamera.Instance.SetTruck(t, snapCamera);
            data.activeTruck = truckUid.TryGetValue(t, out var u) ? u : null;
            ActiveTruckChanged?.Invoke();
        }

        // ---------------------------------------------------------------- loop

        void Update()
        {
            if (State != GameState.Playing || !Active) return;
            data.playTime += Time.deltaTime;
            fog.Reveal(Active.transform.position, 70f);
            autosave += Time.unscaledDeltaTime;
            if (autosave > 180f) { autosave = 0f; SaveGame(); }
        }

        public void DiscoverNear(Vector3 p, float r)
        {
            if (!map) return;
            foreach (var poi in map.pois)
            {
                if (data.discovered.Contains(poi.id)) continue;
                if (Vector3.Distance(new Vector3(poi.position.x, 0, poi.position.z), new Vector3(p.x, 0, p.z)) <= r)
                    data.discovered.Add(poi.id);
            }
        }

        public bool IsDiscovered(Poi p) => data.discovered.Contains(p.id) || (!string.IsNullOrEmpty(p.region) && data.towers.Contains(p.region));

        public void RevealTower(Zone tower)
        {
            if (data.towers.Contains(tower.id)) return;
            data.towers.Add(tower.id);
            fog.Reveal(tower.transform.position, 470f);
            DiscoverNear(tower.transform.position, 470f);
            contracts.RevealTower(tower.id);
            AddMoney(600);
            AddXp(200);
            Toast("Вышка активирована", $"{tower.label}: участок карты открыт.\n+$600   +200 опыта", Palette.Glacier);
            SaveGame();
        }

        public void FoundUpgrade(HiddenUpgrade hu)
        {
            if (data.foundUpgrades.Contains(hu.upgradeId)) return;
            data.foundUpgrades.Add(hu.upgradeId);
            hu.SetCollected(true);
            var u = UpgradeCatalog.Get(hu.upgradeId);
            AddXp(100);
            Toast("Найдено улучшение", u != null ? $"{u.name}\n({TruckCatalog.Get(u.truckId)?.name}) — доступно в гараже" : hu.upgradeId, Palette.Amber);
            SaveGame();
        }

        public void ApplyHiddenUpgradeVisuals()
        {
            foreach (var hu in FindObjectsByType<HiddenUpgrade>())
                hu.SetCollected(data.foundUpgrades.Contains(hu.upgradeId));
        }

        public void DiscoverTruck(Truck t, string zoneId)
        {
            if (!unowned.Contains(t)) return;
            unowned.Remove(t);
            truckUid[t] = truckUid[t].Replace("unowned_", "");
            if (!data.discovered.Contains(zoneId)) data.discovered.Add(zoneId);
            contracts.Visit(zoneId);
            AddXp(300);
            Toast("Найдена машина", $"{t.spec.name} теперь в вашем автопарке.", Palette.Amber);
            FleetChanged?.Invoke();
            SaveGame();
        }

        // ---------------------------------------------------------------- services

        public int RefuelCost(Truck t) => Mathf.CeilToInt((t.spec.fuel - t.fuel) * FuelPrice);
        public int RepairCost(Truck t)
        {
            float missing = (t.spec.durEngine - t.hpEngine) + (t.spec.durGearbox - t.hpGearbox) + (t.spec.durSuspension - t.hpSuspension) + (t.spec.durTank - t.hpTank);
            return Mathf.CeilToInt(missing * RepairPricePerPoint);
        }

        public bool Refuel(Truck t, bool free)
        {
            int cost = free ? 0 : RefuelCost(t);
            if (cost > 0 && !Spend(cost)) return false;
            t.fuel = t.spec.fuel;
            if (!t.engineOn) t.TryStartEngine();
            return true;
        }

        public bool Repair(Truck t, bool free)
        {
            int cost = free ? 0 : RepairCost(t);
            if (cost > 0 && !Spend(cost)) return false;
            t.RepairAll();
            t.TryStartEngine();
            return true;
        }

        public bool Recover(Truck t)
        {
            if (!t || !garageSpawn) return false;
            if (!Spend(RecoverPrice)) return false;
            var hitch = t.GetComponent<TrailerHitch>();
            if (hitch && hitch.attached) { hitch.attached.Detach(); hitch.attached = null; }
            var winch = t.GetComponent<Winch>();
            if (winch && winch.state != Winch.State.Idle) winch.Detach();
            Transform slot = FreeSlot();
            t.Teleport(slot.position + Vector3.up * 0.5f, slot.rotation);
            t.TryStartEngine();
            Toast("Эвакуация", $"{t.spec.name} доставлен в гараж. −${RecoverPrice}", Palette.Bone);
            return true;
        }

        Transform FreeSlot()
        {
            if (garageSlots == null || garageSlots.Length == 0) return garageSpawn;
            foreach (var s in garageSlots)
            {
                bool busy = trucks.Any(t => t && Vector3.Distance(t.transform.position, s.position) < 4f);
                if (!busy) return s;
            }
            return garageSlots[0];
        }

        public bool BuyTruck(TruckSpec s)
        {
            if (Rank < s.rank) return false;
            if (!Spend(s.price)) return false;
            var t = SpawnTruck(s.id, FreeSlot(), null, true);
            FleetChanged?.Invoke();
            Toast("Покупка", $"{s.name} ждёт в гараже.", Palette.Moss);
            SaveGame();
            return t != null;
        }

        public bool UpgradeAvailable(UpgradeDef u) => !u.hidden || data.foundUpgrades.Contains(u.id);

        /// <summary>Buy (if needed) and install an upgrade on a truck.</summary>
        public string Install(Truck t, UpgradeDef u)
        {
            if (t.config.IsInstalled(u)) return "Уже установлено";
            if (!UpgradeAvailable(u)) return "Улучшение не найдено";
            if (Rank < u.rank) return $"Нужен уровень {u.rank}";
            bool owned = data.ownedUpgrades.Contains(u.id);
            if (!owned)
            {
                if (!Spend(u.price)) return "Недостаточно денег";
                data.ownedUpgrades.Add(u.id);
            }
            var bed = ActiveBed(t);
            if (u.category == UpgradeCategory.Addon && bed && bed.items.Count > 0) return "Сначала разгрузите платформу";
            t.config.Install(u);
            t.ApplyConfig();
            var vis = t.GetComponent<TruckVisuals>();
            if (vis) vis.Apply();
            var nb = ActiveBed(t);
            t.SetCargoMass(nb ? nb.Mass : 0f);
            return null;
        }

        public void ResetUpgrade(Truck t, UpgradeCategory cat)
        {
            var def = TruckConfig.Default(t.spec);
            switch (cat)
            {
                case UpgradeCategory.Engine: t.config.engine = 0; break;
                case UpgradeCategory.Gearbox: t.config.gearbox = 0; break;
                case UpgradeCategory.Suspension: t.config.suspension = 0; break;
                case UpgradeCategory.Winch: t.config.winch = 0; break;
                case UpgradeCategory.Snorkel: t.config.snorkel = false; break;
                case UpgradeCategory.Tyres: t.config.tyre = def.tyre; break;
                case UpgradeCategory.Addon: t.config.addon = def.addon; break;
            }
            t.ApplyConfig();
            var vis = t.GetComponent<TruckVisuals>();
            if (vis) vis.Apply();
        }

        // ---------------------------------------------------------------- saving

        public void SaveGame()
        {
            if (State == GameState.Title || trucks.Count == 0) return;
            data.trucks.Clear();
            foreach (var t in trucks)
            {
                if (!t) continue;
                var bed = ActiveBed(t);
                data.trucks.Add(new TruckSave
                {
                    uid = truckUid[t], spec = t.specId, pos = t.transform.position + Vector3.up * 0.3f, rot = t.transform.rotation,
                    config = t.config.Clone(), fuel = t.fuel, hpEngine = t.hpEngine, hpGearbox = t.hpGearbox,
                    hpSuspension = t.hpSuspension, hpTank = t.hpTank, dirt = t.dirt,
                    cargo = bed ? new List<CargoType>(bed.items) : new List<CargoType>()
                });
            }
            data.trailers.Clear();
            foreach (var tr in trailers)
            {
                if (!tr) continue;
                data.trailers.Add(new TrailerSave
                {
                    uid = tr.name, id = tr.trailerId, pos = tr.transform.position + Vector3.up * 0.3f, rot = tr.transform.rotation,
                    cargo = new List<CargoType>(tr.bed.items), attachedTo = tr.towedBy && truckUid.TryGetValue(tr.towedBy, out var u) ? u : null
                });
            }
            data.fog = fog.Serialize();
            SaveSystem.Save(data);
        }

        void OnApplicationQuit()
        {
            if (State == GameState.Playing || State == GameState.Paused || State == GameState.Menu) SaveGame();
            SaveSystem.SaveSettings(settings);
        }
    }
}
