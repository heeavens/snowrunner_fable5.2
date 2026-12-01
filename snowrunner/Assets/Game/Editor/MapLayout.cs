using System.Collections.Generic;
using Offroad.Gameplay;
using Offroad.World;
using UnityEngine;

namespace Offroad.EditorTools
{
    public enum RoadKind { Asphalt, Gravel, Dirt }

    public class RoadDef
    {
        public string name;
        public RoadKind kind;
        public float width;
        public float mud;          // 0..1 how muddy the road is in low ground
        public Vector2[] pts;
    }

    public class StructDef
    {
        public string model;
        public Vector2 pos;
        public float yaw;
        public string flagShow, flagHide;   // show only when flag set / hide when flag set
        public float yOffset;
        public bool anchor;                 // winch anchor
        public float pad = 0f;              // flatten radius
    }

    public class ZoneDef
    {
        public string id, label;
        public PoiType type;
        public Vector2 pos;
        public Vector2 size = new Vector2(16, 14);
        public float yaw;
        public CargoType[] cargo;
        public string flagRequired, flagBlocked, contractRequired, oneShotFlag, region;
    }

    /// <summary>Hand-placed layout of the original Cedar Creek region (1.6 × 1.6 km).</summary>
    public static class MapLayout
    {
        public const float Size = 1600f;
        public const float WaterLevel = 20f;

        public static readonly Vector2[] River =
        {
            new Vector2(-40, 1182), new Vector2(90, 1165), new Vector2(200, 1120), new Vector2(300, 1070),
            new Vector2(400, 1010), new Vector2(520, 950), new Vector2(640, 900), new Vector2(760, 830),
            new Vector2(880, 770), new Vector2(990, 700), new Vector2(1080, 640), new Vector2(1180, 600),
            new Vector2(1300, 560), new Vector2(1420, 520), new Vector2(1540, 480), new Vector2(1650, 450),
        };
        public const float RiverHalfWidth = 16f;
        public const float RiverDepth = 3.4f;
        public static readonly Vector2 Ford = new Vector2(760, 830);
        public static readonly Vector2 OldBridge = new Vector2(1080, 640);
        public static readonly Vector2 WoodBridge = new Vector2(268, 1088);

        public static readonly Vector2 Lake = new Vector2(330, 320);
        public const float LakeRadius = 105f;
        public static readonly Vector2 Swamp = new Vector2(470, 640);
        public const float SwampRadius = 120f;
        public static readonly Vector2 QuarryPit = new Vector2(1365, 1340);

        public static readonly List<RoadDef> Roads = new List<RoadDef>
        {
            R("Шоссе", RoadKind.Asphalt, 8f, 0f, (1100, -40), (1122, 90), (1172, 182), (1250, 240), (1330, 268), (1420, 298), (1520, 330), (1640, 352)),
            R("Окружная", RoadKind.Gravel, 7f, 0.15f, (1172, 182), (1080, 175), (960, 165), (860, 185), (760, 235), (690, 272), (620, 288), (520, 282), (450, 302)),
            R("К озеру", RoadKind.Dirt, 5.5f, 0.4f, (450, 302), (432, 345), (424, 392)),
            R("Болотная дорога", RoadKind.Dirt, 6f, 1f, (620, 288), (602, 380), (562, 470), (505, 560), (472, 640), (508, 708), (598, 768), (700, 800), (760, 830), (800, 880), (812, 960), (765, 1050), (705, 1140), (665, 1222), (585, 1282), (482, 1322), (402, 1336)),
            R("К делянке", RoadKind.Dirt, 5.5f, 0.9f, (402, 1336), (322, 1390), (252, 1452), (182, 1512)),
            R("Северная дорога", RoadKind.Dirt, 6.5f, 0.55f, (1250, 240), (1236, 330), (1202, 430), (1150, 505), (1086, 562), (1058, 607), (1080, 640), (1102, 673), (1108, 725), (1078, 800), (1062, 880), (1110, 970), (1170, 1060), (1220, 1140), (1252, 1200), (1300, 1258), (1332, 1298)),
            R("Восточная просека", RoadKind.Dirt, 5.5f, 0.7f, (1332, 1298), (1392, 1210), (1430, 1112), (1442, 1052), (1482, 932), (1530, 802), (1560, 702)),
            R("Дорога на хребет", RoadKind.Dirt, 5f, 0.35f, (812, 960), (872, 1040), (918, 1130), (900, 1222), (862, 1300), (880, 1380), (842, 1440), (820, 1474)),
            R("Западная дорога", RoadKind.Dirt, 5.5f, 0.75f, (402, 1336), (352, 1260), (302, 1160), (268, 1088), (240, 1000), (215, 900), (220, 790), (262, 690), (312, 590), (352, 482), (392, 382), (450, 302)),
            R("К плотине", RoadKind.Dirt, 5f, 0.6f, (302, 1160), (202, 1166), (120, 1160), (88, 1152)),
            R("К южной вышке", RoadKind.Dirt, 5f, 0.3f, (1420, 298), (1440, 340), (1452, 372)),
            R("К болотной вышке", RoadKind.Dirt, 4.5f, 0.9f, (508, 708), (548, 726), (568, 734)),
            R("Церковная", RoadKind.Gravel, 6f, 0f, (1250, 240), (1244, 290), (1236, 312)),
            R("Складская", RoadKind.Gravel, 7f, 0f, (1330, 268), (1350, 240), (1366, 228)),
            R("К гаражу", RoadKind.Gravel, 7f, 0f, (1290, 255), (1300, 232)),
            R("К заправке", RoadKind.Gravel, 7f, 0f, (1172, 182), (1196, 208), (1206, 238)),
            R("Полевая", RoadKind.Dirt, 5f, 0.9f, (690, 272), (700, 220), (680, 150), (620, 130)),
            R("Северная вышка", RoadKind.Dirt, 4.5f, 0.5f, (665, 1222), (662, 1232)),
        };

        static RoadDef R(string n, RoadKind k, float w, float mud, params (float x, float z)[] p)
        {
            var pts = new Vector2[p.Length];
            for (int i = 0; i < p.Length; i++) pts[i] = new Vector2(p[i].x, p[i].z);
            return new RoadDef { name = n, kind = k, width = w, mud = mud, pts = pts };
        }

        // flattened pads (centre, radius)
        public static readonly (Vector2 c, float r)[] Pads =
        {
            (new Vector2(1300, 228), 46f), (new Vector2(1365, 215), 34f), (new Vector2(1205, 245), 26f), (new Vector2(1236, 325), 24f),
            (new Vector2(655, 245), 55f), (new Vector2(372, 1318), 48f), (new Vector2(178, 1514), 26f), (new Vector2(1320, 1290), 34f),
            (new Vector2(1252, 1205), 22f), (new Vector2(818, 1474), 20f), (new Vector2(88, 1152), 18f), (new Vector2(426, 400), 14f),
            (new Vector2(1388, 1246), 18f), (new Vector2(1044, 586), 12f), (new Vector2(1070, 900), 16f),
        };

        public static readonly List<StructDef> Structures = new List<StructDef>
        {
            // Town
            S("Bld_Garage", 1300, 205, 0), S("Bld_FuelStation", 1205, 248, 0), S("Bld_Warehouse", 1365, 205, 0),
            S("Bld_Church", 1236, 340, 180), S("Bld_House1", 1180, 300, 90), S("Bld_House2", 1205, 322, 200),
            S("Bld_House1", 1272, 318, 170), S("Bld_House2", 1148, 262, 80), S("Bld_House1", 1342, 300, 190), S("Bld_House2", 1395, 292, 175),
            S("Prop_Shed", 1328, 196, 0), S("Prop_FuelTank", 1395, 190, 90),
            // Farm
            S("Bld_Farmhouse", 618, 232, 10), S("Bld_Barn", 690, 222, 0), S("Bld_Silo", 716, 252, 0), S("Bld_Silo", 724, 264, 0),
            S("Prop_Shed", 590, 262, 90), S("Prop_FuelTank", 646, 214, 0),
            // Lake cabin
            S("Prop_Shed", 418, 410, 30),
            // Lumber mill
            S("Bld_Sawmill", 360, 1300, 0), S("Bld_FuelStation", 432, 1296, 90), S("Prop_LogPile", 330, 1338, 90), S("Prop_LogPile", 318, 1312, 90),
            S("Prop_LogPile", 395, 1360, 0), S("Prop_Shed", 412, 1360, 0),
            // Logging site
            S("Prop_LogPile", 160, 1530, 30), S("Prop_LogPile", 196, 1528, 10), S("Prop_LogPile", 170, 1498, 60),
            // Quarry
            S("Bld_Crusher", 1305, 1318, 30), S("Bld_FuelStation", 1252, 1212, 40), S("Prop_Shed", 1400, 1260, 200), S("Prop_FuelTank", 1372, 1232, 110),
            // Ridge relay
            S("Bld_Relay", 818, 1488, 0),
            // Dam (spans the river at the west edge)
            S("Bld_Dam", 30, 1175, 95),
            // Watchtowers
            S("Bld_Watchtower", 1462, 392, 20), S("Bld_Watchtower", 582, 742, 0), S("Bld_Watchtower", 662, 1240, 0), S("Bld_Watchtower", 1455, 1052, 0),
        };

        static StructDef S(string m, float x, float z, float yaw) => new StructDef { model = m, pos = new Vector2(x, z), yaw = yaw };

        public static readonly List<ZoneDef> Zones = new List<ZoneDef>
        {
            Z("garage_town", "Гараж «Кедровый Ручей»", PoiType.Garage, 1300, 231, new Vector2(34, 16)),
            Z("fuel_town", "Заправка в городе", PoiType.Fuel, 1205, 248, new Vector2(14, 10)),
            Z("fuel_mill", "Заправка у лесопилки", PoiType.Fuel, 432, 1296, new Vector2(12, 14), region: "tower_north"),
            Z("fuel_quarry", "Заправка у карьера", PoiType.Fuel, 1252, 1212, new Vector2(14, 12), flagRequired: "quarry_fuel", region: "tower_east"),
            Z("repair_mill", "Мастерская лесопилки", PoiType.Repair, 412, 1345, new Vector2(12, 12), region: "tower_north"),
            Z("repair_farm", "Мастерская фермы", PoiType.Repair, 600, 268, new Vector2(12, 12), region: "tower_south"),

            Z("load_warehouse", "Склад стройматериалов", PoiType.Loading, 1365, 228, new Vector2(26, 12),
                cargo: new[] { CargoType.Planks, CargoType.Beams, CargoType.Bricks, CargoType.Parts, CargoType.Barrels, CargoType.Coils }),
            Z("load_sawmill", "Лесопилка «Кедр»: доски", PoiType.Loading, 382, 1318, new Vector2(16, 12), cargo: new[] { CargoType.Planks }, region: "tower_north"),
            Z("load_logging", "Делянка", PoiType.Loading, 178, 1514, new Vector2(20, 14), cargo: new[] { CargoType.Logs }, region: "tower_north"),
            Z("load_quarry", "Карьер «Северный»", PoiType.Loading, 1325, 1290, new Vector2(20, 14), cargo: new[] { CargoType.Concrete }, region: "tower_east"),
            Z("load_lost", "Брошенный груз", PoiType.Loading, 438, 600, new Vector2(12, 12), cargo: new[] { CargoType.Parts },
                contractRequired: "t_lost_cargo", oneShotFlag: "lost_taken", flagBlocked: "lost_taken"),

            new ZoneDef { id = "dlv_bridge", label = "Старый мост", type = PoiType.Delivery, pos = new Vector2(1047, 590), size = new Vector2(14, 18), yaw = 33.5f, flagBlocked = "bridge_repaired" },
            Z("dlv_church", "Церковь", PoiType.Delivery, 1240, 318, new Vector2(14, 10)),
            Z("dlv_farm", "Ферма Миллеров", PoiType.Delivery, 655, 262, new Vector2(18, 14), region: "tower_south"),
            Z("dlv_lake", "Домик у озера", PoiType.Delivery, 426, 398, new Vector2(12, 12), region: "tower_south"),
            Z("dlv_warehouse", "Склад: возврат груза", PoiType.Delivery, 1365, 228, new Vector2(26, 12)),
            Z("dlv_sawmill", "Лесопилка «Кедр»: брёвна", PoiType.Delivery, 336, 1325, new Vector2(16, 14), region: "tower_north"),
            Z("dlv_relay", "Ретранслятор", PoiType.Delivery, 818, 1472, new Vector2(14, 12), region: "tower_north"),
            Z("dlv_dam", "Плотина", PoiType.Delivery, 88, 1152, new Vector2(16, 12), region: "tower_east"),
            Z("dlv_powerline", "Упавшая ЛЭП", PoiType.Delivery, 1070, 900, new Vector2(16, 14), region: "tower_east", flagBlocked: "power_restored"),
            Z("dlv_quarry_fuel", "Пустая заправка", PoiType.Delivery, 1252, 1212, new Vector2(14, 12), region: "tower_east", flagBlocked: "quarry_fuel"),

            Z("tower_south", "Южная вышка", PoiType.Watchtower, 1462, 392, new Vector2(22, 22)),
            Z("tower_swamp", "Болотная вышка", PoiType.Watchtower, 582, 742, new Vector2(22, 22)),
            Z("tower_north", "Северная вышка", PoiType.Watchtower, 662, 1240, new Vector2(22, 22)),
            Z("tower_east", "Восточная вышка", PoiType.Watchtower, 1455, 1052, new Vector2(22, 22)),

            Z("visit_ford", "Брод через Кедровую", PoiType.Visit, 760, 830, new Vector2(24, 24), region: "tower_swamp"),
            Z("visit_lookout", "Смотровая площадка", PoiType.Visit, 898, 1336, new Vector2(16, 16), region: "tower_north"),
            Z("find_magnum", "Старая база карьера", PoiType.Truck, 1388, 1246, new Vector2(20, 20), region: "tower_east"),
        };

        static ZoneDef Z(string id, string label, PoiType t, float x, float z, Vector2 size, CargoType[] cargo = null,
            string region = null, string flagRequired = null, string flagBlocked = null, string contractRequired = null, string oneShotFlag = null)
            => new ZoneDef
            {
                id = id, label = label, type = t, pos = new Vector2(x, z), size = size, cargo = cargo, region = region,
                flagRequired = flagRequired, flagBlocked = flagBlocked, contractRequired = contractRequired, oneShotFlag = oneShotFlag
            };

        public static readonly (string id, Vector2 pos)[] HiddenUpgrades =
        {
            ("hu_bison_diff", new Vector2(905, 140)),
            ("hu_bison_k15_tyre_mud", new Vector2(418, 560)),
            ("hu_magnum_gearbox", new Vector2(1500, 1450)),
            ("hu_atlant_snorkel", new Vector2(206, 905)),
            ("hu_bison_engine", new Vector2(985, 1392)),
            ("hu_atlant_2070_tyre_offroad", new Vector2(1562, 706)),
            ("hu_winch_burlak", new Vector2(655, 1052)),
            ("hu_magnum_engine", new Vector2(1396, 1392)),
            ("hu_atlant_gearbox", new Vector2(300, 702)),
            ("hu_winch_burlak_h", new Vector2(1106, 1152)),
        };

        public static readonly (string name, Vector2 pos)[] Landmarks =
        {
            ("Кедровый Ручей", new Vector2(1280, 270)),
            ("Тихое озеро", Lake),
            ("Клюквенная топь", Swamp),
            ("Медвежий хребет", new Vector2(760, 1480)),
            ("Река Кедровая", new Vector2(940, 735)),
            ("Карьер «Северный»", QuarryPit),
        };

        // Truck parking in front of the garage, trailers, the abandoned heavy truck.
        public static readonly Vector2[] GarageSlots = { new Vector2(1286, 233), new Vector2(1300, 233), new Vector2(1314, 233) };
        public const float GarageSlotYaw = 0f;
        public static readonly (Vector2 pos, float yaw)[] TrailerSpawns =
        {
            (new Vector2(1326, 246), 270f), (new Vector2(1384, 244), 270f), (new Vector2(346, 1352), 90f),
        };
        public static readonly (Vector2 pos, float yaw) MagnumSpawn = (new Vector2(1390, 1244), 205f);
    }
}
