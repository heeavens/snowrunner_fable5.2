using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Gameplay
{
    public enum CargoType { Planks, Beams, Bricks, Concrete, Parts, Barrels, Coils, Logs }

    public class CargoDef
    {
        public CargoType type;
        public string name, model;
        public int slots;
        public float mass;
        public bool logs;   // needs a log carrier
    }

    public static class CargoCatalog
    {
        static readonly Dictionary<CargoType, CargoDef> defs = new Dictionary<CargoType, CargoDef>
        {
            { CargoType.Planks, new CargoDef { type = CargoType.Planks, name = "Доски", model = "Cargo_Planks", slots = 2, mass = 1200f } },
            { CargoType.Beams, new CargoDef { type = CargoType.Beams, name = "Металлические балки", model = "Cargo_Beams", slots = 2, mass = 1800f } },
            { CargoType.Bricks, new CargoDef { type = CargoType.Bricks, name = "Кирпичи", model = "Cargo_Bricks", slots = 1, mass = 1100f } },
            { CargoType.Concrete, new CargoDef { type = CargoType.Concrete, name = "Бетонные блоки", model = "Cargo_Concrete", slots = 2, mass = 2400f } },
            { CargoType.Parts, new CargoDef { type = CargoType.Parts, name = "Запчасти для техники", model = "Cargo_Parts", slots = 1, mass = 500f } },
            { CargoType.Barrels, new CargoDef { type = CargoType.Barrels, name = "Бочки с топливом", model = "Cargo_Barrels", slots = 1, mass = 800f } },
            { CargoType.Coils, new CargoDef { type = CargoType.Coils, name = "Металлопрокат", model = "Cargo_Coils", slots = 2, mass = 2600f } },
            { CargoType.Logs, new CargoDef { type = CargoType.Logs, name = "Брёвна", model = "Cargo_Logs", slots = 4, mass = 3600f, logs = true } },
        };

        public static CargoDef Get(CargoType t) => defs[t];
        public static IEnumerable<CargoDef> All => defs.Values;
    }
}
