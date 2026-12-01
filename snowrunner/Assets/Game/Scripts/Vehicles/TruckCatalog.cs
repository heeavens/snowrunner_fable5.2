using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicles
{
    public enum DriveFeature { None, Engageable, Permanent }

    public enum AddonType { None, PickupBed, Flatbed, Saddle, LogCarrier, FuelTank }

    public enum UpgradeCategory { Engine, Gearbox, Suspension, Winch, Snorkel, DiffLock, Tyres, Addon }

    [Serializable]
    public class AxleSpec
    {
        public float z;            // local Z of axle (m)
        public float track;        // centre-to-centre wheel distance (m)
        public float radius;       // tyre radius (m)
        public float width;        // tyre contact width (m), duals count as one wide tyre
        public float travel = 0.3f;
        public bool steer;
        public bool drivenRear;    // always connected to the drivetrain
        public bool awdFront;      // connected only when AWD is engaged
        public bool dual;
    }

    public class TruckSpec
    {
        public string id, name, classLabel, description, model;
        public int price, rank;
        public Color paint = Color.white, paint2 = Color.white;

        public float mass;
        public Vector3 com;

        public float torque, idleRpm, peakRpm, redline, stallRpm, converterRatio = 2f;
        public float[] gears;
        public float reverse, final, lowFactor;
        public DriveFeature awd, diff;
        public bool diffUpgrade;            // diff lock is available as an upgrade
        public float fuel, burnIdle, burnFull;
        public float maxSteer, steerSpeed;
        public AxleSpec[] axles;
        public float winchLength, winchForce;
        public float intakeHeight;
        public float durEngine, durGearbox, durSuspension, durTank;
        public TyreType defaultTyre;
        public TyreType[] tyres;
        public AddonType defaultAddon;
        public AddonType[] addons;
        public Vector3 winchPoint, hitchPoint, saddlePoint, cargoOrigin;
        public Vector3 cabCamera;
        public float cabLength;            // for camera distance
        public float brakeTorque;          // per wheel N·m
        public float maxSpeedKmh = 90f;

        public float WheelBase
        {
            get
            {
                float a = float.MinValue, b = float.MaxValue;
                foreach (var ax in axles) { a = Mathf.Max(a, ax.z); b = Mathf.Min(b, ax.z); }
                return a - b;
            }
        }

        public float PowerToWeight => torque * Mathf.Max(1f, peakRpm) / 9549f / (mass / 1000f);
    }

    public static class TruckCatalog
    {
        public static readonly List<TruckSpec> All = new List<TruckSpec>();
        static readonly Dictionary<string, TruckSpec> byId = new Dictionary<string, TruckSpec>();

        public const string Pickup = "bison_k15";
        public const string Medium = "atlant_2070";
        public const string Heavy = "magnum_mh95";

        static TruckCatalog()
        {
            Add(new TruckSpec
            {
                id = Pickup, name = "Бизон К15", classLabel = "Разведчик",
                model = "Truck_BisonK15",
                description = "Полноразмерный пикап 90-х на лифте. Лёгкий, быстрый, с подключаемым полным приводом. Разведка, вышки и мелкие грузы.",
                price = 9500, rank = 1,
                paint = Palette.Hex("#34528A"), paint2 = Palette.Hex("#C3C6CA"),
                mass = 2150f, com = new Vector3(0f, 0.64f, 0.15f),
                torque = 410f, idleRpm = 650f, peakRpm = 2800f, redline = 4800f, stallRpm = 2100f, converterRatio = 2.1f,
                gears = new[] { 3.06f, 1.63f, 1.0f, 0.70f }, reverse = 2.29f, final = 4.10f, lowFactor = 2.72f,
                awd = DriveFeature.Engageable, diff = DriveFeature.None, diffUpgrade = true,
                fuel = 80f, burnIdle = 0.12f, burnFull = 1.5f,
                maxSteer = 36f, steerSpeed = 95f,
                axles = new[]
                {
                    new AxleSpec { z = 1.50f, track = 1.72f, radius = 0.43f, width = 0.33f, travel = 0.30f, steer = true, awdFront = true },
                    new AxleSpec { z = -1.50f, track = 1.72f, radius = 0.43f, width = 0.33f, travel = 0.30f, drivenRear = true },
                },
                winchLength = 14f, winchForce = 32000f, intakeHeight = 1.05f,
                durEngine = 100, durGearbox = 120, durSuspension = 50, durTank = 50,
                defaultTyre = TyreType.Offroad,
                tyres = new[] { TyreType.Highway, TyreType.AllTerrain, TyreType.Offroad, TyreType.Mud },
                defaultAddon = AddonType.PickupBed, addons = new[] { AddonType.PickupBed },
                winchPoint = new Vector3(0f, 0.72f, 2.72f), hitchPoint = new Vector3(0f, 0.62f, -2.75f),
                cargoOrigin = new Vector3(0f, 1.10f, -1.55f), cabCamera = new Vector3(-0.38f, 1.78f, 0.05f),
                cabLength = 5.4f, brakeTorque = 2600f, maxSpeedKmh = 115f,
            });

            Add(new TruckSpec
            {
                id = Medium, name = "Атлант 2070", classLabel = "Средний грузовик",
                model = "Truck_Atlant2070",
                description = "Капотный грузовик 70-х с подключаемым полным приводом и блокировкой. Рабочая лошадка для досок, балок и кирпича.",
                price = 26000, rank = 1,
                paint = Palette.Hex("#D97A1E"), paint2 = Palette.Hex("#2B2B2B"),
                mass = 6900f, com = new Vector3(0f, 1.05f, 0.45f),
                torque = 1150f, idleRpm = 600f, peakRpm = 1600f, redline = 2800f, stallRpm = 1500f, converterRatio = 2.0f,
                gears = new[] { 6.2f, 3.5f, 2.1f, 1.4f, 1.0f }, reverse = 6.0f, final = 6.2f, lowFactor = 2.3f,
                awd = DriveFeature.Engageable, diff = DriveFeature.Engageable,
                fuel = 240f, burnIdle = 0.3f, burnFull = 4.4f,
                maxSteer = 33f, steerSpeed = 58f,
                axles = new[]
                {
                    new AxleSpec { z = 2.25f, track = 1.96f, radius = 0.53f, width = 0.32f, travel = 0.28f, steer = true, awdFront = true },
                    new AxleSpec { z = -2.15f, track = 1.86f, radius = 0.53f, width = 0.36f, travel = 0.26f, drivenRear = true },
                },
                winchLength = 16f, winchForce = 75000f, intakeHeight = 1.55f,
                durEngine = 150, durGearbox = 150, durSuspension = 120, durTank = 100,
                defaultTyre = TyreType.Highway,
                tyres = new[] { TyreType.Highway, TyreType.AllTerrain, TyreType.Offroad },
                defaultAddon = AddonType.Flatbed, addons = new[] { AddonType.Flatbed, AddonType.FuelTank },
                winchPoint = new Vector3(0f, 0.85f, 4.15f), hitchPoint = new Vector3(0f, 0.95f, -4.05f),
                cargoOrigin = new Vector3(0f, 1.42f, -1.85f), cabCamera = new Vector3(-0.45f, 2.35f, 0.75f),
                cabLength = 8.2f, brakeTorque = 7500f, maxSpeedKmh = 80f,
            });

            Add(new TruckSpec
            {
                id = Heavy, name = "Магнум МХ95", classLabel = "Тяжёлый тягач",
                model = "Truck_MagnumMH95",
                description = "Тяжёлый капотный тягач 6x4 80-х. Огромный крутящий момент и блокировка, но без полного привода — король дорог, а не болот.",
                price = 48000, rank = 4,
                paint = Palette.Hex("#8E1E1A"), paint2 = Palette.Hex("#D8D2C4"),
                mass = 9300f, com = new Vector3(0f, 1.15f, 0.2f),
                torque = 1950f, idleRpm = 600f, peakRpm = 1300f, redline = 2100f, stallRpm = 1300f, converterRatio = 1.9f,
                gears = new[] { 7.6f, 5.1f, 3.5f, 2.5f, 1.8f, 1.3f, 1.0f }, reverse = 7.4f, final = 4.9f, lowFactor = 0f,
                awd = DriveFeature.None, diff = DriveFeature.Engageable,
                fuel = 360f, burnIdle = 0.4f, burnFull = 6.6f,
                maxSteer = 32f, steerSpeed = 46f,
                axles = new[]
                {
                    new AxleSpec { z = 2.70f, track = 2.02f, radius = 0.54f, width = 0.30f, travel = 0.24f, steer = true },
                    new AxleSpec { z = -1.75f, track = 1.84f, radius = 0.54f, width = 0.62f, travel = 0.22f, drivenRear = true, dual = true },
                    new AxleSpec { z = -3.10f, track = 1.84f, radius = 0.54f, width = 0.62f, travel = 0.22f, drivenRear = true, dual = true },
                },
                winchLength = 18f, winchForce = 95000f, intakeHeight = 2.1f,
                durEngine = 250, durGearbox = 200, durSuspension = 200, durTank = 150,
                defaultTyre = TyreType.Highway,
                tyres = new[] { TyreType.Highway, TyreType.AllTerrain },
                defaultAddon = AddonType.Flatbed, addons = new[] { AddonType.Flatbed, AddonType.Saddle, AddonType.LogCarrier },
                winchPoint = new Vector3(0f, 0.95f, 4.75f), hitchPoint = new Vector3(0f, 1.0f, -4.6f),
                saddlePoint = new Vector3(0f, 1.32f, -2.3f),
                cargoOrigin = new Vector3(0f, 1.5f, -2.3f), cabCamera = new Vector3(-0.5f, 2.6f, 1.0f),
                cabLength = 9.6f, brakeTorque = 9000f, maxSpeedKmh = 95f,
            });
        }

        static void Add(TruckSpec s)
        {
            All.Add(s);
            byId[s.id] = s;
        }

        public static TruckSpec Get(string id) => id != null && byId.TryGetValue(id, out var s) ? s : null;

        public static string AddonName(AddonType a)
        {
            switch (a)
            {
                case AddonType.PickupBed: return "Кузов пикапа";
                case AddonType.Flatbed: return "Бортовая платформа";
                case AddonType.Saddle: return "Седельное устройство";
                case AddonType.LogCarrier: return "Сортиментовоз";
                case AddonType.FuelTank: return "Топливная цистерна";
                default: return "Нет";
            }
        }

        public static int AddonSlots(TruckSpec s, AddonType a)
        {
            switch (a)
            {
                case AddonType.PickupBed: return 1;
                case AddonType.Flatbed: return s.id == Heavy ? 6 : 4;
                case AddonType.LogCarrier: return 4;
                default: return 0;
            }
        }

        public static float AddonMass(AddonType a)
        {
            switch (a)
            {
                case AddonType.Flatbed: return 650f;
                case AddonType.Saddle: return 300f;
                case AddonType.LogCarrier: return 700f;
                case AddonType.FuelTank: return 900f;
                default: return 0f;
            }
        }

        public static int AddonPrice(AddonType a)
        {
            switch (a)
            {
                case AddonType.Flatbed: return 2400;
                case AddonType.Saddle: return 1800;
                case AddonType.LogCarrier: return 3200;
                case AddonType.FuelTank: return 3600;
                default: return 0;
            }
        }
    }

    public class UpgradeDef
    {
        public string id, truckId, name, description;
        public UpgradeCategory category;
        public int level;            // tier inside the category
        public TyreType tyre;        // for tyre upgrades
        public AddonType addon;      // for add-ons
        public int price, rank;
        public bool hidden;          // must be found on the map before it can be bought
    }

    public static class UpgradeCatalog
    {
        public static readonly List<UpgradeDef> All = new List<UpgradeDef>();
        static readonly Dictionary<string, UpgradeDef> byId = new Dictionary<string, UpgradeDef>();

        static UpgradeCatalog()
        {
            // Engines
            U(TruckCatalog.Pickup, UpgradeCategory.Engine, 1, "Двигатель V8 5.7 HO", "+18% крутящего момента.", 3200, 2);
            U(TruckCatalog.Pickup, UpgradeCategory.Engine, 2, "Двигатель V8 6.5 л Турбо", "+34% крутящего момента, расход выше.", 6800, 5, hidden: true, id: "hu_bison_engine");
            U(TruckCatalog.Medium, UpgradeCategory.Engine, 1, "Дизель 7.6 л", "+18% крутящего момента.", 5200, 2);
            U(TruckCatalog.Medium, UpgradeCategory.Engine, 2, "Дизель 8.7 л Турбо", "+34% крутящего момента.", 9800, 6);
            U(TruckCatalog.Heavy, UpgradeCategory.Engine, 1, "Дизель V8 12 л", "+18% крутящего момента.", 8400, 5);
            U(TruckCatalog.Heavy, UpgradeCategory.Engine, 2, "Дизель I6 14.6 л Турбо", "+34% крутящего момента.", 14500, 7, hidden: true, id: "hu_magnum_engine");

            // Gearboxes
            U(TruckCatalog.Pickup, UpgradeCategory.Gearbox, 1, "КПП «Внедорожная»", "Короче пониженная передача, быстрее переключения.", 2600, 3);
            U(TruckCatalog.Medium, UpgradeCategory.Gearbox, 1, "КПП «Внедорожная»", "Короче пониженная передача, быстрее переключения.", 4200, 3, hidden: true, id: "hu_atlant_gearbox");
            U(TruckCatalog.Heavy, UpgradeCategory.Gearbox, 1, "КПП с понижающим рядом", "Открывает пониженную передачу (L).", 6500, 4, hidden: true, id: "hu_magnum_gearbox");

            // Suspension
            U(TruckCatalog.Pickup, UpgradeCategory.Suspension, 1, "Лифт-подвеска", "+12 см клиренса и длиннее ход.", 2900, 2);
            U(TruckCatalog.Medium, UpgradeCategory.Suspension, 1, "Высокая подвеска", "+12 см клиренса.", 4600, 4);
            U(TruckCatalog.Heavy, UpgradeCategory.Suspension, 1, "Усиленная подвеска", "+10 см клиренса и выше грузоподъёмность.", 6200, 5);

            // Winches
            U(TruckCatalog.Pickup, UpgradeCategory.Winch, 1, "Лебёдка «Тягач»", "Сила ×1.6, трос +6 м.", 1900, 2);
            U(TruckCatalog.Medium, UpgradeCategory.Winch, 1, "Лебёдка «Бурлак»", "Сила ×1.6, трос +6 м.", 3100, 3, hidden: true, id: "hu_winch_burlak");
            U(TruckCatalog.Heavy, UpgradeCategory.Winch, 1, "Лебёдка «Бурлак»", "Сила ×1.6, трос +6 м.", 3100, 3, hidden: true, id: "hu_winch_burlak_h");

            // Snorkels
            U(TruckCatalog.Pickup, UpgradeCategory.Snorkel, 1, "Шноркель", "Воздухозаборник выше на 0.9 м: глубокие броды.", 1500, 2);
            U(TruckCatalog.Medium, UpgradeCategory.Snorkel, 1, "Шноркель", "Воздухозаборник выше на 0.9 м.", 2200, 3, hidden: true, id: "hu_atlant_snorkel");
            U(TruckCatalog.Heavy, UpgradeCategory.Snorkel, 1, "Шноркель", "Воздухозаборник выше на 0.9 м.", 2600, 4);

            // Diff lock for the pickup
            U(TruckCatalog.Pickup, UpgradeCategory.DiffLock, 1, "Блокировка дифференциала", "Открывает блокировку межколёсных дифференциалов.", 4200, 3, hidden: true, id: "hu_bison_diff");

            // Tyres
            foreach (var s in TruckCatalog.All)
            foreach (var t in s.tyres)
            {
                if (t == s.defaultTyre) continue;
                bool hidden = (s.id == TruckCatalog.Pickup && t == TyreType.Mud) || (s.id == TruckCatalog.Medium && t == TyreType.Offroad);
                string hid = hidden ? "hu_" + s.id + "_tyre_" + t.ToString().ToLowerInvariant() : null;
                int price = t == TyreType.Highway ? 900 : t == TyreType.AllTerrain ? 1400 : t == TyreType.Offroad ? 2100 : 2900;
                if (s.id != TruckCatalog.Pickup) price *= 2;
                int rank = t == TyreType.Mud ? 3 : t == TyreType.Offroad ? 2 : 1;
                var u = U(s.id, UpgradeCategory.Tyres, (int)t, "Шины: " + TyreModel.Name(t), TyreModel.Description(t), price, rank, hidden, hid);
                u.tyre = t;
            }

            // Add-ons
            foreach (var s in TruckCatalog.All)
            foreach (var a in s.addons)
            {
                if (a == s.defaultAddon) continue;
                var u = U(s.id, UpgradeCategory.Addon, (int)a, TruckCatalog.AddonName(a), AddonDescription(a), TruckCatalog.AddonPrice(a), a == AddonType.LogCarrier ? 3 : 1);
                u.addon = a;
            }
        }

        static string AddonDescription(AddonType a)
        {
            switch (a)
            {
                case AddonType.Saddle: return "Позволяет цеплять полуприцепы.";
                case AddonType.LogCarrier: return "Перевозка брёвен (4 места).";
                case AddonType.FuelTank: return "Цистерна на 900 л: заправка других машин в поле.";
                case AddonType.Flatbed: return "Платформа для штучных грузов.";
                default: return "";
            }
        }

        static UpgradeDef U(string truck, UpgradeCategory cat, int level, string name, string desc, int price, int rank,
            bool hidden = false, string id = null)
        {
            var u = new UpgradeDef
            {
                id = id ?? $"up_{truck}_{cat}_{level}".ToLowerInvariant(),
                truckId = truck, category = cat, level = level, name = name, description = desc,
                price = price, rank = rank, hidden = hidden
            };
            All.Add(u);
            byId[u.id] = u;
            return u;
        }

        public static UpgradeDef Get(string id) => id != null && byId.TryGetValue(id, out var u) ? u : null;

        public static IEnumerable<UpgradeDef> For(string truckId, UpgradeCategory cat)
        {
            foreach (var u in All)
                if (u.truckId == truckId && u.category == cat) yield return u;
        }

        public static string CategoryName(UpgradeCategory c)
        {
            switch (c)
            {
                case UpgradeCategory.Engine: return "Двигатель";
                case UpgradeCategory.Gearbox: return "Коробка передач";
                case UpgradeCategory.Suspension: return "Подвеска";
                case UpgradeCategory.Winch: return "Лебёдка";
                case UpgradeCategory.Snorkel: return "Шноркель";
                case UpgradeCategory.DiffLock: return "Дифференциал";
                case UpgradeCategory.Tyres: return "Шины";
                default: return "Надстройка";
            }
        }
    }

    /// <summary>Installed configuration of one owned truck (saved).</summary>
    [Serializable]
    public class TruckConfig
    {
        public TyreType tyre;
        public int engine, gearbox, suspension, winch;
        public bool snorkel, diffUnlocked;
        public AddonType addon;

        public static TruckConfig Default(TruckSpec s) => new TruckConfig { tyre = s.defaultTyre, addon = s.defaultAddon };

        public TruckConfig Clone() => (TruckConfig)MemberwiseClone();

        public bool IsInstalled(UpgradeDef u)
        {
            switch (u.category)
            {
                case UpgradeCategory.Engine: return engine == u.level;
                case UpgradeCategory.Gearbox: return gearbox == u.level;
                case UpgradeCategory.Suspension: return suspension == u.level;
                case UpgradeCategory.Winch: return winch == u.level;
                case UpgradeCategory.Snorkel: return snorkel;
                case UpgradeCategory.DiffLock: return diffUnlocked;
                case UpgradeCategory.Tyres: return tyre == u.tyre;
                case UpgradeCategory.Addon: return addon == u.addon;
            }
            return false;
        }

        public void Install(UpgradeDef u)
        {
            switch (u.category)
            {
                case UpgradeCategory.Engine: engine = u.level; break;
                case UpgradeCategory.Gearbox: gearbox = u.level; break;
                case UpgradeCategory.Suspension: suspension = u.level; break;
                case UpgradeCategory.Winch: winch = u.level; break;
                case UpgradeCategory.Snorkel: snorkel = true; break;
                case UpgradeCategory.DiffLock: diffUnlocked = true; break;
                case UpgradeCategory.Tyres: tyre = u.tyre; break;
                case UpgradeCategory.Addon: addon = u.addon; break;
            }
        }
    }
}
