using System.Collections.Generic;

namespace Offroad.Gameplay
{
    public enum ObjectiveType { Deliver, Visit, FindTruck }

    public enum ContractState { Hidden, Available, Active, Completed }

    public class ObjectiveDef
    {
        public ObjectiveType type;
        public CargoType cargo;
        public int count = 1;
        public string zone;
        public string text;
    }

    public class ContractDef
    {
        public string id, title, client, description;
        public bool task;
        public List<ObjectiveDef> objectives = new List<ObjectiveDef>();
        public int money, xp;
        public string revealTower;       // becomes available when this watchtower is reached
        public bool startAvailable;
        public string setsFlag;          // world change on completion
        public string completionText;
    }

    /// <summary>All contracts and tasks of the Cedar Creek region.</summary>
    public static class ContractCatalog
    {
        public static readonly List<ContractDef> All = new List<ContractDef>();

        static ContractCatalog()
        {
            Add(new ContractDef
            {
                id = "c_old_bridge", title = "Старый мост", client = "Дорожная служба округа",
                description = "Паводок обрушил пролёт старого моста через Кедровую. Без него северный берег отрезан от города. Доставьте материалы бригаде на берегу.",
                objectives =
                {
                    D(CargoType.Beams, 2, "dlv_bridge", "Доставить металлические балки"),
                    D(CargoType.Planks, 1, "dlv_bridge", "Доставить доски"),
                },
                money = 9000, xp = 900, startAvailable = true, setsFlag = "bridge_repaired",
                completionText = "Мост восстановлен. Северный берег снова доступен напрямую.",
            });
            Add(new ContractDef
            {
                id = "t_church", title = "Кирпичи для церкви", client = "Приход Кедрового Ручья", task = true,
                description = "Буря разрушила часть ограды у церкви. Привезите кирпичи для ремонта.",
                objectives = { D(CargoType.Bricks, 2, "dlv_church", "Доставить кирпичи") },
                money = 4000, xp = 400, startAvailable = true,
            });
            Add(new ContractDef
            {
                id = "c_farm", title = "Посевная на ферме", client = "Ферма Миллеров",
                description = "Трактора Миллеров стоят без запчастей, а цистерна пуста. Помогите ферме подготовиться к весне.",
                objectives =
                {
                    D(CargoType.Parts, 2, "dlv_farm", "Доставить запчасти"),
                    D(CargoType.Barrels, 1, "dlv_farm", "Доставить бочки с топливом"),
                },
                money = 6500, xp = 650, revealTower = "tower_south",
            });
            Add(new ContractDef
            {
                id = "t_lake_cabin", title = "Домик у озера", client = "Рыбак Эрл", task = true,
                description = "Старый причал у Тихого озера сгнил. Эрлу нужны доски.",
                objectives = { D(CargoType.Planks, 1, "dlv_lake", "Доставить доски") },
                money = 3000, xp = 300, revealTower = "tower_south",
            });
            Add(new ContractDef
            {
                id = "t_lost_cargo", title = "Пропавший груз", client = "Склад стройматериалов", task = true,
                description = "Водитель бросил ящик с запчастями где-то в Клюквенной топи. Найдите его и верните на склад.",
                objectives = { D(CargoType.Parts, 1, "dlv_warehouse", "Вернуть ящик с запчастями на склад") },
                money = 4500, xp = 450, revealTower = "tower_swamp",
            });
            Add(new ContractDef
            {
                id = "t_ford", title = "Разведка брода", client = "Дорожная служба округа", task = true,
                description = "Проверьте, можно ли пересечь Кедровую вброд ниже по течению.",
                objectives = { V("visit_ford", "Проехать к броду") },
                money = 1500, xp = 150, revealTower = "tower_swamp",
            });
            Add(new ContractDef
            {
                id = "c_sawmill", title = "Лесопилка снова в деле", client = "Лесопилка «Кедр»",
                description = "Пилы простаивают без сырья. Привезите брёвна с делянки — для этого понадобится сортиментовоз.",
                objectives = { D(CargoType.Logs, 2, "dlv_sawmill", "Доставить брёвна на лесопилку") },
                money = 12000, xp = 1200, revealTower = "tower_north",
            });
            Add(new ContractDef
            {
                id = "c_relay", title = "Связь с внешним миром", client = "Окружная связь",
                description = "Ретранслятор на Медвежьем хребте вышел из строя. Дорога наверх засыпана снегом.",
                objectives = { D(CargoType.Parts, 2, "dlv_relay", "Доставить запчасти к ретранслятору") },
                money = 11000, xp = 1100, revealTower = "tower_north", setsFlag = "relay_fixed",
            });
            Add(new ContractDef
            {
                id = "t_lookout", title = "Смотровая площадка", client = "Лесничество", task = true,
                description = "Лесничеству нужен отчёт о состоянии дороги на хребет. Доберитесь до смотровой площадки.",
                objectives = { V("visit_lookout", "Добраться до смотровой площадки") },
                money = 2500, xp = 250, revealTower = "tower_north",
            });
            Add(new ContractDef
            {
                id = "c_dam", title = "Плотина", client = "Энергокомпания «Великие Озёра»",
                description = "Плотина в верховьях даёт трещины. Нужны бетонные блоки из карьера, пока весенний паводок не смыл всё ниже по реке.",
                objectives = { D(CargoType.Concrete, 3, "dlv_dam", "Доставить бетонные блоки на плотину") },
                money = 14000, xp = 1400, revealTower = "tower_east",
            });
            Add(new ContractDef
            {
                id = "c_power", title = "Свет для Кедрового Ручья", client = "Энергокомпания «Великие Озёра»",
                description = "Упавшие опоры оставили город без света. Привезите металлопрокат для новой линии.",
                objectives = { D(CargoType.Coils, 2, "dlv_powerline", "Доставить металлопрокат к ЛЭП") },
                money = 10000, xp = 1000, revealTower = "tower_east", setsFlag = "power_restored",
                completionText = "Линия восстановлена — в городе снова горят фонари.",
            });
            Add(new ContractDef
            {
                id = "t_quarry_fuel", title = "Топливо для карьера", client = "Карьер «Северный»", task = true,
                description = "Заправка у карьера пуста. Привезите бочки с топливом — после этого там можно будет заправляться.",
                objectives = { D(CargoType.Barrels, 2, "dlv_quarry_fuel", "Доставить бочки с топливом") },
                money = 5000, xp = 500, revealTower = "tower_east", setsFlag = "quarry_fuel",
            });
            Add(new ContractDef
            {
                id = "t_find_truck", title = "Брошенный тягач", client = "Механик Сэм", task = true,
                description = "Говорят, у старой базы карьера бросили тяжёлый тягач. Найдите его — он ещё на ходу.",
                objectives = { new ObjectiveDef { type = ObjectiveType.FindTruck, zone = "find_magnum", text = "Найти тягач" } },
                money = 2000, xp = 300, revealTower = "tower_east",
            });
        }

        static ObjectiveDef D(CargoType c, int n, string zone, string text) =>
            new ObjectiveDef { type = ObjectiveType.Deliver, cargo = c, count = n, zone = zone, text = text };

        static ObjectiveDef V(string zone, string text) =>
            new ObjectiveDef { type = ObjectiveType.Visit, zone = zone, text = text };

        static void Add(ContractDef d) => All.Add(d);

        public static ContractDef Get(string id) => All.Find(c => c.id == id);
    }
}
