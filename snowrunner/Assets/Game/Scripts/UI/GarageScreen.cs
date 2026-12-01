using System.Collections.Generic;
using System.Linq;
using Offroad.CameraRig;
using Offroad.Gameplay;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Offroad.UI
{
    public class GarageScreen : UIScreen
    {
        Label subtitle, money, rank, info;
        VisualElement listHost, statsHost;
        Label[] tabLabels;
        MenuList menu;
        int tab;
        readonly string[] tabs = { "АВТОПАРК", "ШИНЫ", "ДВИГАТЕЛЬ", "КПП", "ПОДВЕСКА", "ЛЕБЁДКА", "НАДСТРОЙКИ", "ПРОЧЕЕ" };
        readonly List<System.Action> previews = new List<System.Action>();
        float orbit;
        GameManager gm => GameManager.Instance;
        Truck T => gm.Active;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            var g = K.Div(root, "garage");
            var left = K.Div(g, "garage-left");
            var hdr = K.Header(left, "ГАРАЖ");
            subtitle = hdr.Q<Label>(className: "screen-sub") ?? K.Text(hdr, "", "screen-sub");
            var tabsRow = K.Div(left, "tabs", "tabs--panel");
            tabsRow.style.flexWrap = Wrap.Wrap;
            tabLabels = new Label[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                tabLabels[i] = K.Text(tabsRow, tabs[i], "tab");
                tabLabels[i].style.fontSize = 21;
                tabLabels[i].style.paddingLeft = 10;
                tabLabels[i].style.paddingRight = 10;
                tabLabels[i].RegisterCallback<ClickEvent>(_ => { UIRoot.Click(); SetTab(k); });
            }
            var lp = K.Div(left, "garage-list");
            K.Div(lp, "grunge");
            var sv = new ScrollView(ScrollViewMode.Vertical);
            sv.style.flexGrow = 1;
            lp.Add(sv);
            listHost = sv.contentContainer;
            menu = new MenuList(listHost) { wrap = false };
            menu.focused = i => { if (i >= 0 && i < previews.Count) previews[i]?.Invoke(); };
            info = K.Text(left, "", "body", "muted");
            info.style.marginTop = 8;

            var right = K.Div(g, "garage-right");
            var mrow = K.Div(right, "hrow");
            money = K.Text(mrow, "", "money");
            money.AddToClassList("grow");
            rank = K.Text(mrow, "", "h2");
            var sp = K.Div(right, "panel");
            sp.style.marginTop = 10;
            statsHost = sp;
            var foot = K.Div(root, "footer-hints");
            K.KeyHint(foot, "↑ ↓", "Выбор");
            K.KeyHint(foot, "Enter", "Купить / установить");
            K.KeyHint(foot, "Q / E", "Раздел");
            K.KeyHint(foot, "Esc", "Выйти из гаража");
        }

        public override void Show()
        {
            base.Show();
            // the garage services the truck for free
            if (T)
            {
                bool needed = T.fuel < T.spec.fuel - 1f || gm.RepairCost(T) > 0;
                gm.Refuel(T, true);
                gm.Repair(T, true);
                T.dirt = 0.05f;
                if (needed) ui.Message("Машина заправлена и отремонтирована");
            }
            SetTab(tab);
        }

        public override void Hide()
        {
            base.Hide();
            TruckCamera.Instance?.ClearMenuShot();
        }

        void Header()
        {
            subtitle.text = T ? $"{T.spec.name.ToUpperInvariant()} · {T.spec.classLabel.ToUpperInvariant()}" : "";
            money.text = K.Money(gm.Money);
            rank.text = $"УРОВЕНЬ {gm.Rank}";
        }

        void SetTab(int t)
        {
            tab = (t + tabs.Length) % tabs.Length;
            for (int i = 0; i < tabLabels.Length; i++) tabLabels[i].EnableInClassList("tab--active", i == tab);
            // the fleet list opens on the truck being serviced
            int focus = tab == 0 ? Mathf.Max(0, gm.trucks.Where(x => x && gm.IsOwned(x)).ToList().IndexOf(T)) : 0;
            Rebuild(focus);
        }

        void Rebuild(int focus)
        {
            Header();
            menu.Clear();
            previews.Clear();
            info.text = "";
            if (!T) return;
            switch (tab)
            {
                case 0: Fleet(); break;
                case 1: Tyres(); break;
                case 2: Category(UpgradeCategory.Engine, "Стандартный двигатель"); break;
                case 3: Category(UpgradeCategory.Gearbox, "Стандартная КПП"); break;
                case 4: Category(UpgradeCategory.Suspension, "Стандартная подвеска"); break;
                case 5: Category(UpgradeCategory.Winch, "Стандартная лебёдка"); break;
                case 6: Addons(); break;
                default:
                    Category(UpgradeCategory.Snorkel, "Без шноркеля");
                    Category(UpgradeCategory.DiffLock, null);
                    break;
            }
            menu.Focus(Mathf.Clamp(focus, 0, Mathf.Max(0, menu.items.Count - 1)));
            if (menu.items.Count > 0) previews[menu.index]?.Invoke();
            else ShowStats(T.config, null);
        }

        // ---------------------------------------------------------------- rows

        MenuItem Row(string icon, string title, string meta, string right, string badge, string badgeCls, bool locked, System.Action act, System.Action preview)
        {
            var el = K.Div(listHost, "row");
            if (locked) el.AddToClassList("row--locked");
            K.Icon(el, icon, "row__icon");
            var col = K.Div(el, "grow");
            K.Text(col, title, "row__title");
            if (!string.IsNullOrEmpty(meta)) K.Text(col, meta, "row__meta");
            if (!string.IsNullOrEmpty(badge))
            {
                var b = K.Text(el, badge, "badge");
                if (badgeCls != null) b.AddToClassList(badgeCls);
            }
            if (!string.IsNullOrEmpty(right)) K.Text(el, right, "row__price");
            var it = new MenuItem { el = el, activate = act };
            menu.AddCustom(it);
            previews.Add(preview);
            return it;
        }

        void Fleet()
        {
            var garageZone = Zone.Find("garage_town");
            foreach (var t in gm.trucks.Where(x => x && gm.IsOwned(x)))
            {
                bool here = garageZone && Vector3.Distance(t.transform.position, garageZone.transform.position) < 45f;
                string badge = t == T ? "ВЫБРАН" : here ? "В ГАРАЖЕ" : "НА КАРТЕ";
                Row("truck", t.spec.name, t.spec.classLabel, null, badge, t == T ? null : here ? "badge--amber" : "badge--ash", false, () =>
                {
                    if (t == T) return;
                    if (!here) { ui.Message("Машина не в гараже — переключитесь на неё через карту"); return; }
                    gm.SetActive(t, false);
                    gm.Refuel(t, true);
                    gm.Repair(t, true);
                    Rebuild(menu.index);
                }, () => ShowStats(t.config, null, t));
            }
            foreach (var s in TruckCatalog.All)
            {
                if (gm.trucks.Any(x => x && x.specId == s.id && gm.IsOwned(x))) continue;
                bool rankOk = gm.Rank >= s.rank;
                Row("truck", "Купить: " + s.name, s.classLabel + (s.id == TruckCatalog.Heavy ? " · или найдите брошенный на карте" : ""),
                    K.Money(s.price), rankOk ? null : $"УРОВЕНЬ {s.rank}", "badge--rust", !rankOk || gm.Money < s.price, () =>
                    {
                        if (!rankOk) { ui.Message($"Нужен уровень {s.rank}"); return; }
                        if (!gm.BuyTruck(s)) ui.Message("Недостаточно денег");
                        Rebuild(menu.index);
                    }, () => { info.text = s.description; ShowStats(TruckConfig.Default(s), null, null, s); });
            }
        }

        void Tyres()
        {
            foreach (var ty in T.spec.tyres)
            {
                var u = UpgradeCatalog.For(T.specId, UpgradeCategory.Tyres).FirstOrDefault(x => x.tyre == ty);
                bool installed = T.config.tyre == ty;
                var preview = T.config.Clone();
                preview.tyre = ty;
                if (u == null)
                    Row("wheel", "Шины: " + TyreModel.Name(ty), TyreModel.Description(ty), null, installed ? "УСТАНОВЛЕНО" : "СТАНДАРТ", installed ? null : "badge--ash", false,
                        () => { gm.ResetUpgrade(T, UpgradeCategory.Tyres); Rebuild(menu.index); }, () => ShowStats(preview, TyreModel.Description(ty)));
                else UpgradeRow(u, "wheel", preview);
            }
        }

        void Category(UpgradeCategory cat, string stockName)
        {
            if (stockName != null)
            {
                bool stock = StockInstalled(cat);
                var pv = T.config.Clone();
                Reset(pv, cat);
                Row(IconFor(cat), stockName, "Заводская комплектация", null, stock ? "УСТАНОВЛЕНО" : "СТАНДАРТ", stock ? null : "badge--ash", false,
                    () => { gm.ResetUpgrade(T, cat); Rebuild(menu.index); }, () => ShowStats(pv, "Заводская комплектация"));
            }
            foreach (var u in UpgradeCatalog.For(T.specId, cat))
            {
                var pv = T.config.Clone();
                pv.Install(u);
                UpgradeRow(u, IconFor(cat), pv);
            }
            if (cat == UpgradeCategory.DiffLock && !UpgradeCatalog.For(T.specId, cat).Any())
                Row("diff", "Блокировка дифференциала", T.HasDiff ? "Штатно установлена" : "Недоступна для этой машины", null, T.HasDiff ? "ЕСТЬ" : "НЕТ", T.HasDiff ? null : "badge--ash", !T.HasDiff, null, () => ShowStats(T.config, null));
        }

        void Addons()
        {
            foreach (var a in T.spec.addons)
            {
                var pv = T.config.Clone();
                pv.addon = a;
                var u = UpgradeCatalog.For(T.specId, UpgradeCategory.Addon).FirstOrDefault(x => x.addon == a);
                if (u == null)
                {
                    bool inst = T.config.addon == a;
                    Row("cargo", TruckCatalog.AddonName(a), $"Мест для груза: {TruckCatalog.AddonSlots(T.spec, a)}", null, inst ? "УСТАНОВЛЕНО" : "СТАНДАРТ", inst ? null : "badge--ash", false,
                        () =>
                        {
                            var bed = GameManager.ActiveBed(T);
                            if (bed && bed.items.Count > 0 && T.config.addon != a) { ui.Message("Сначала разгрузите платформу"); return; }
                            gm.ResetUpgrade(T, UpgradeCategory.Addon);
                            Rebuild(menu.index);
                        }, () => ShowStats(pv, null));
                }
                else UpgradeRow(u, "cargo", pv);
            }
        }

        void UpgradeRow(UpgradeDef u, string icon, TruckConfig preview)
        {
            bool installed = T.config.IsInstalled(u);
            bool owned = gm.data.ownedUpgrades.Contains(u.id);
            bool found = gm.UpgradeAvailable(u);
            bool rankOk = gm.Rank >= u.rank;
            string badge = installed ? "УСТАНОВЛЕНО" : !found ? "НАЙДИТЕ НА КАРТЕ" : !rankOk ? $"УРОВЕНЬ {u.rank}" : owned ? "КУПЛЕНО" : null;
            string cls = installed ? null : !found ? "badge--ash" : !rankOk ? "badge--rust" : "badge--amber";
            string price = installed || owned || !found ? null : K.Money(u.price);
            Row(icon, u.name, u.description, price, badge, cls, !found || !rankOk, () =>
            {
                string err = gm.Install(T, u);
                if (err != null) ui.Message(err);
                else { ui.Message($"Установлено: {u.name}"); UIRoot.Click(); }
                Rebuild(menu.index);
            }, () => ShowStats(preview, !found ? "Это улучшение спрятано где-то в регионе. Найдите его, чтобы купить." : u.description));
        }

        static string IconFor(UpgradeCategory c)
        {
            switch (c)
            {
                case UpgradeCategory.Engine: return "engine";
                case UpgradeCategory.Gearbox: return "gearbox";
                case UpgradeCategory.Suspension: return "suspension";
                case UpgradeCategory.Winch: return "winch";
                case UpgradeCategory.Snorkel: return "water";
                case UpgradeCategory.DiffLock: return "diff";
                default: return "upgrade";
            }
        }

        bool StockInstalled(UpgradeCategory c)
        {
            var cfg = T.config;
            switch (c)
            {
                case UpgradeCategory.Engine: return cfg.engine == 0;
                case UpgradeCategory.Gearbox: return cfg.gearbox == 0;
                case UpgradeCategory.Suspension: return cfg.suspension == 0;
                case UpgradeCategory.Winch: return cfg.winch == 0;
                case UpgradeCategory.Snorkel: return !cfg.snorkel;
                default: return false;
            }
        }

        static void Reset(TruckConfig c, UpgradeCategory cat)
        {
            switch (cat)
            {
                case UpgradeCategory.Engine: c.engine = 0; break;
                case UpgradeCategory.Gearbox: c.gearbox = 0; break;
                case UpgradeCategory.Suspension: c.suspension = 0; break;
                case UpgradeCategory.Winch: c.winch = 0; break;
                case UpgradeCategory.Snorkel: c.snorkel = false; break;
            }
        }

        // ---------------------------------------------------------------- stats

        struct St { public string label, text; public float v, base_; }

        List<St> Compute(TruckSpec s, TruckConfig c)
        {
            float tq = s.torque * (c.engine == 0 ? 1f : c.engine == 1 ? 1.18f : 1.34f);
            float mass = s.mass + TruckCatalog.AddonMass(c.addon);
            float winchL = s.winchLength + (c.winch > 0 ? 6f : 0f), winchF = s.winchForce * (c.winch > 0 ? 1.6f : 1f);
            float intake = s.intakeHeight + (c.snorkel ? 0.9f : 0f) + (c.suspension > 0 ? 0.12f : 0f);
            float clearance = (s.id == TruckCatalog.Pickup ? 0.42f : s.id == TruckCatalog.Medium ? 0.56f : 0.6f) + (c.suspension > 0 ? 0.12f : 0f);
            bool diff = s.diff != DriveFeature.None || (s.diffUpgrade && c.diffUnlocked);
            bool low = s.lowFactor > 0f || c.gearbox > 0;
            return new List<St>
            {
                new St { label = "КРУТЯЩИЙ МОМЕНТ", text = $"{tq:F0} Н·м", v = tq / 2700f },
                new St { label = "МОЩНОСТЬ / ВЕС", text = $"{tq / (mass / 1000f):F0}", v = tq / (mass / 1000f) / 420f },
                new St { label = "СЦЕПЛЕНИЕ: АСФАЛЬТ", text = TyreModel.Name(c.tyre), v = TyreModel.Rating(c.tyre, SurfaceType.Asphalt) },
                new St { label = "СЦЕПЛЕНИЕ: ГРУНТ", text = "", v = TyreModel.Rating(c.tyre, SurfaceType.Dirt) },
                new St { label = "СЦЕПЛЕНИЕ: ГРЯЗЬ", text = "", v = TyreModel.Rating(c.tyre, SurfaceType.Mud) },
                new St { label = "СЦЕПЛЕНИЕ: СНЕГ", text = "", v = TyreModel.Rating(c.tyre, SurfaceType.Snow) },
                new St { label = "КЛИРЕНС", text = $"{clearance:F2} м", v = clearance / 0.8f },
                new St { label = "ГЛУБИНА БРОДА", text = $"{intake:F1} м", v = intake / 3.2f },
                new St { label = "ЛЕБЁДКА", text = $"{winchL:F0} м · {winchF / 1000f:F0} кН", v = winchF / 160000f },
                new St { label = "ПРИВОД", text = (s.awd == DriveFeature.None ? "задний" : s.awd == DriveFeature.Permanent ? "постоянный полный" : "подключаемый полный") + (diff ? " · блокировка" : "") + (low ? " · пониженная" : ""), v = -1f },
                new St { label = "ГРУЗОВЫХ МЕСТ", text = $"{TruckCatalog.AddonSlots(s, c.addon)}", v = TruckCatalog.AddonSlots(s, c.addon) / 6f },
                new St { label = "ТОПЛИВО", text = $"{s.fuel:F0} л · до {s.burnFull * (c.engine == 0 ? 1f : c.engine == 1 ? 1.05f : 1.12f):F1} л/мин", v = s.fuel / 400f },
            };
        }

        void ShowStats(TruckConfig preview, string note, Truck other = null, TruckSpec shopSpec = null)
        {
            statsHost.Clear();
            K.Div(statsHost, "grunge");
            var spec = shopSpec ?? (other ? other.spec : T.spec);
            var cur = Compute(spec, shopSpec != null ? preview : (other ? other.config : T.config));
            var pv = Compute(spec, preview);
            K.Text(statsHost, spec.name.ToUpperInvariant(), "h1");
            K.Text(statsHost, spec.classLabel.ToUpperInvariant(), "h3").style.marginBottom = 12;
            for (int i = 0; i < pv.Count; i++)
            {
                var (rootEl, fill, val) = K.Stat(statsHost, pv[i].label);
                val.text = pv[i].text;
                if (pv[i].v < 0f) { rootEl.Q(className: "stat__bar").style.display = DisplayStyle.None; continue; }
                float a = Mathf.Clamp01(cur[i].v), b = Mathf.Clamp01(pv[i].v);
                fill.style.width = Length.Percent(Mathf.Min(a, b) * 100f);
                if (Mathf.Abs(a - b) > 0.001f)
                {
                    var d = K.Div(fill.parent, "stat__delta");
                    if (b < a) d.AddToClassList("stat__delta--neg");
                    d.style.width = Length.Percent(Mathf.Abs(a - b) * 100f);
                }
            }
            if (!string.IsNullOrEmpty(note)) info.text = note;
        }

        public override void Tick()
        {
            menu.Tick();
            if (GameInput.Down(GameInput.TabLeft)) { UIRoot.Click(); SetTab(tab - 1); }
            if (GameInput.Down(GameInput.TabRight)) { UIRoot.Click(); SetTab(tab + 1); }
            if (GameInput.Down(GameInput.Back)) ui.Pop();
            // slow showroom orbit around the selected truck
            if (T && TruckCamera.Instance)
            {
                orbit += Time.unscaledDeltaTime * 6f;
                float len = T.spec.cabLength;
                Vector3 c = T.transform.position + Vector3.up * 1.4f;
                float a = (T.transform.eulerAngles.y + 35f + Mathf.Sin(orbit * 0.05f) * 30f) * Mathf.Deg2Rad;
                Vector3 p = c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * len * 1.75f + Vector3.up * 2.4f;
                // keep the truck right of centre, menus on the left
                Vector3 right = Vector3.Cross(Vector3.up, (c - p).normalized);
                TruckCamera.Instance.SetMenuShot(p - right * len * 0.25f, c - right * len * 0.25f);
            }
        }
    }

    public class CargoScreen : UIScreen
    {
        public Zone zone;
        Label sub, money;
        VisualElement listHost, bedsHost;
        MenuList menu;
        GameManager gm => GameManager.Instance;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "dim");
            var g = K.Div(root, "garage");
            var left = K.Div(g, "garage-left");
            left.style.width = 760;
            var hdr = K.Header(left, "ПОГРУЗКА", " ");
            sub = hdr.Q<Label>(className: "screen-sub");
            var lp = K.Div(left, "garage-list");
            K.Div(lp, "grunge");
            var sv = new ScrollView(ScrollViewMode.Vertical);
            sv.style.flexGrow = 1;
            lp.Add(sv);
            listHost = sv.contentContainer;
            menu = new MenuList(listHost) { wrap = false };
            var right = K.Div(g, "garage-right");
            money = K.Text(right, "", "money");
            bedsHost = K.Div(right, "panel");
            bedsHost.style.marginTop = 10;
            var foot = K.Div(root, "footer-hints");
            K.KeyHint(foot, "↑ ↓", "Выбор");
            K.KeyHint(foot, "Enter", "Погрузить / выгрузить");
            K.KeyHint(foot, "Esc", "Готово");
        }

        public override void Show()
        {
            base.Show();
            Rebuild(0);
        }

        void Rebuild(int focus)
        {
            var t = gm.Active;
            sub.text = zone ? zone.label.ToUpperInvariant() : "";
            money.text = K.Money(gm.Money);
            menu.Clear();
            listHost.Clear();
            var pc = PlayerController.Instance;
            K.Text(listHost, "ДОСТУПНЫЕ ГРУЗЫ", "h3").style.marginBottom = 6;
            foreach (var c in zone.cargo)
            {
                var d = CargoCatalog.Get(c);
                var needs = ContractCatalog.All.Where(ct => gm.contracts.State(ct.id) == ContractState.Active && ct.objectives.Any(o => o.type == ObjectiveType.Deliver && o.cargo == c)).Select(ct => ct.title).ToList();
                var el = K.Div(listHost, "row");
                K.Icon(el, "cargo", "row__icon");
                var col = K.Div(el, "grow");
                K.Text(col, d.name, "row__title");
                K.Text(col, $"Мест: {d.slots} · {d.mass:F0} кг" + (d.logs ? " · нужен сортиментовоз" : "") + (needs.Count > 0 ? $" · нужно: {string.Join(", ", needs)}" : ""), "row__meta");
                if (needs.Count > 0) K.Text(el, "КОНТРАКТ", "badge", "badge--amber");
                K.Text(el, "ПОГРУЗИТЬ", "row__price");
                menu.AddCustom(new MenuItem
                {
                    el = el,
                    activate = () =>
                    {
                        string err = pc.LoadCargo(t, zone, c);
                        ui.Message(err ?? $"Погружено: {d.name}");
                        Rebuild(menu.index);
                        if (!zone.Active) ui.Pop();
                    }
                });
            }
            var loaded = pc.Beds(t).SelectMany(b => b.items.Select(i => (b, i))).ToList();
            if (loaded.Count > 0)
            {
                K.Text(listHost, "ВЫГРУЗИТЬ ЗДЕСЬ", "h3").style.marginTop = 16;
                foreach (var (b, i) in loaded)
                {
                    var d = CargoCatalog.Get(i);
                    var el = K.Div(listHost, "row");
                    K.Icon(el, "cargo", "row__icon");
                    var col = K.Div(el, "grow");
                    K.Text(col, d.name, "row__title");
                    K.Text(col, b.GetComponentInParent<Trailer>() ? "на прицепе" : "на грузовике", "row__meta");
                    K.Text(el, "ВЫГРУЗИТЬ", "row__price");
                    menu.AddCustom(new MenuItem { el = el, activate = () => { b.Unload(i); Rebuild(menu.index); } });
                }
            }
            menu.Focus(Mathf.Clamp(focus, 0, Mathf.Max(0, menu.items.Count - 1)));
            Beds(t);
        }

        void Beds(Truck t)
        {
            bedsHost.Clear();
            K.Div(bedsHost, "grunge");
            var pc = PlayerController.Instance;
            bool any = false;
            foreach (var b in pc.Beds(t))
            {
                any = true;
                var tr = b.GetComponentInParent<Trailer>();
                K.Text(bedsHost, tr ? tr.displayName.ToUpperInvariant() : t.spec.name.ToUpperInvariant() + " · " + TruckCatalog.AddonName(t.config.addon).ToUpperInvariant(), "h2");
                K.Text(bedsHost, $"Занято {b.Used} из {b.slots} · {b.Mass:F0} кг", "body", "muted");
                var slots = K.Div(bedsHost, "slots");
                for (int i = 0; i < b.slots; i++) K.Div(slots, "slot", i < b.Used ? "slot--filled" : "slot-empty");
                K.Div(bedsHost, "sep");
            }
            if (!any) K.Text(bedsHost, "У этой машины нет грузовой платформы. Установите её в гараже или прицепите прицеп.", "body");
        }

        public override void Tick()
        {
            menu.Tick();
            if (GameInput.Down(GameInput.Back)) ui.Pop();
        }
    }
}
