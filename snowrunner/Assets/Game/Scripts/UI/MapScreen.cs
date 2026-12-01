using System.Collections.Generic;
using System.Linq;
using Offroad.Gameplay;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Offroad.UI
{
    public class MapScreen : UIScreen
    {
        VisualElement view, canvas, image, iconLayer, side, list, details, tooltip;
        Label regionStats, money, tooltipText;
        Label[] tabLabels;
        MenuList menu;
        int tab;
        readonly string[] tabs = { "КОНТРАКТЫ", "ЗАДАНИЯ", "АВТОПАРК" };
        Texture2D fogged;
        Color32[] basePx;
        int builtVersion = -1;
        float zoom = 0.5f;
        Vector2 pan;          // canvas offset in view pixels
        bool dragging;
        Vector2 dragStart, panStart;
        const int TexRes = 1024;
        GameManager gm => GameManager.Instance;
        float S => gm.map ? gm.map.size.x : 1600f;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            var scr = K.Div(root, "map-screen");
            view = K.Div(scr, "map-view");
            canvas = K.Div(view, "map-canvas");
            image = K.Div(canvas, "map-image");
            iconLayer = K.Div(canvas, "layer");
            tooltip = K.Div(view, "map-tooltip", "hidden");
            tooltipText = K.Text(tooltip, "", "h2");

            view.RegisterCallback<WheelEvent>(e => { Zoom(-e.delta.y * 0.06f, e.localMousePosition); e.StopPropagation(); });
            view.RegisterCallback<PointerDownEvent>(e => { dragging = true; dragStart = e.localPosition; panStart = pan; view.CapturePointer(e.pointerId); });
            view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragging) return;
                pan = panStart + ((Vector2)e.localPosition - dragStart);
                ApplyTransform();
            });
            view.RegisterCallback<PointerUpEvent>(e => { dragging = false; view.ReleasePointer(e.pointerId); });

            side = K.Div(scr, "map-side");
            K.Div(side, "grunge");
            var hdr = K.Div(side, "hrow");
            K.Text(hdr, gm != null && gm.map ? gm.map.regionName.ToUpperInvariant() : "КЕДРОВЫЙ РУЧЕЙ", "map-region").AddToClassList("grow");
            money = K.Text(hdr, "", "money");
            K.Text(side, "МИЧИГАН, США", "h3");
            regionStats = K.Text(side, "", "body", "muted");
            regionStats.style.marginTop = 6;
            K.Div(side, "sep");
            var tabsRow = K.Div(side, "tabs");
            tabLabels = new Label[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                tabLabels[i] = K.Text(tabsRow, tabs[i], "tab");
                tabLabels[i].RegisterCallback<ClickEvent>(_ => { UIRoot.Click(); SetTab(k); });
            }
            var sv = new ScrollView(ScrollViewMode.Vertical);
            sv.style.flexGrow = 1;
            sv.style.maxHeight = 380;
            side.Add(sv);
            list = sv.contentContainer;
            menu = new MenuList(list) { wrap = false };
            menu.focused = _ => ShowDetails();
            K.Div(side, "sep");
            details = K.Div(side);
            details.style.flexGrow = 1;
            var foot = K.Div(root, "footer-hints");
            K.KeyHint(foot, "↑ ↓", "Выбор");
            K.KeyHint(foot, "Enter", "Действие");
            K.KeyHint(foot, "Q / E", "Вкладка");
            K.KeyHint(foot, "Мышь", "Перетащить, колесо — масштаб");
            K.KeyHint(foot, "M / Esc", "Закрыть");
        }

        // ---------------------------------------------------------------- map image

        void BuildTexture()
        {
            if (gm.map == null || gm.map.mapTexture == null) return;
            if (basePx == null)
            {
                var src = gm.map.mapTexture;
                var px = src.GetPixels32();
                int sr = src.width;
                basePx = new Color32[TexRes * TexRes];
                int k = sr / TexRes;
                for (int y = 0; y < TexRes; y++)
                for (int x = 0; x < TexRes; x++)
                {
                    // flip vertically: UI y down, world z up
                    basePx[(TexRes - 1 - y) * TexRes + x] = px[(y * k) * sr + x * k];
                }
                fogged = new Texture2D(TexRes, TexRes, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }
            if (builtVersion == gm.fog.Version) return;
            builtVersion = gm.fog.Version;
            var outPx = new Color32[basePx.Length];
            var unexplored = new Color32(46, 44, 40, 255);
            for (int y = 0; y < TexRes; y++)
            {
                float wz = (TexRes - 1 - y + 0.5f) / TexRes * S;
                for (int x = 0; x < TexRes; x++)
                {
                    float wx = (x + 0.5f) / TexRes * S;
                    float f = FogBilinear(wx, wz);
                    var c = basePx[y * TexRes + x];
                    // unexplored areas keep a faint hint of relief
                    byte lum = (byte)((c.r + c.g + c.b) / 3);
                    var dark = new Color32((byte)(unexplored.r + lum / 8), (byte)(unexplored.g + lum / 8), (byte)(unexplored.b + lum / 9), 255);
                    outPx[y * TexRes + x] = Color32.Lerp(dark, c, Mathf.SmoothStep(0f, 1f, f));
                }
            }
            fogged.SetPixels32(outPx);
            fogged.Apply(false);
            image.style.backgroundImage = new StyleBackground(fogged);
        }

        float FogBilinear(float wx, float wz)
        {
            float fx = wx / S * FogOfWar.Res - 0.5f, fz = wz / S * FogOfWar.Res - 0.5f;
            int x0 = Mathf.Clamp((int)fx, 0, FogOfWar.Res - 2), z0 = Mathf.Clamp((int)fz, 0, FogOfWar.Res - 2);
            float tx = Mathf.Clamp01(fx - x0), tz = Mathf.Clamp01(fz - z0);
            float a = Mathf.Lerp(gm.fog[x0, z0], gm.fog[x0 + 1, z0], tx), b = Mathf.Lerp(gm.fog[x0, z0 + 1], gm.fog[x0 + 1, z0 + 1], tx);
            return Mathf.Lerp(a, b, tz) / 255f;
        }

        Vector2 ToCanvas(Vector3 w) => new Vector2(w.x / S * 1600f, (1f - w.z / S) * 1600f);

        void Zoom(float d, Vector2 focus)
        {
            float old = zoom;
            zoom = Mathf.Clamp(zoom * (1f + d), FitZoom, 2.4f);
            // keep the point under the cursor fixed
            Vector2 c = (focus - pan) / old;
            pan = focus - c * zoom;
            ApplyTransform();
        }

        float FitZoom
        {
            get
            {
                var r = view.contentRect;
                float w = r.width > 10 ? r.width : 1000f, h = r.height > 10 ? r.height : 840f;
                return Mathf.Min(w, h) / 1600f;
            }
        }

        void ApplyTransform()
        {
            var r = view.contentRect;
            float w = r.width > 10 ? r.width : 1000f, h = r.height > 10 ? r.height : 840f;
            float size = 1600f * zoom;
            // keep the map covering the view (or centred when it is smaller than the view)
            pan.x = size <= w ? (w - size) * 0.5f : Mathf.Clamp(pan.x, w - size, 0f);
            pan.y = size <= h ? (h - size) * 0.5f : Mathf.Clamp(pan.y, h - size, 0f);
            canvas.style.scale = new Scale(new Vector3(zoom, zoom, 1f));
            canvas.style.translate = new Translate(pan.x, pan.y);
        }

        void CenterOn(Vector3 world)
        {
            var r = view.contentRect;
            float w = r.width > 10 ? r.width : 1200f, h = r.height > 10 ? r.height : 1000f;
            pan = new Vector2(w * 0.5f, h * 0.5f) - ToCanvas(world) * zoom;
            ApplyTransform();
        }

        // ---------------------------------------------------------------- icons

        static string IconFor(PoiType t)
        {
            switch (t)
            {
                case PoiType.Garage: return "garage";
                case PoiType.Fuel: return "fuel";
                case PoiType.Repair: return "repair";
                case PoiType.Loading: return "loading";
                case PoiType.Delivery: return "delivery";
                case PoiType.Watchtower: return "tower";
                case PoiType.Upgrade: return "upgrade";
                case PoiType.Truck: return "truck";
                case PoiType.Visit: return "visit";
                default: return "dot";
            }
        }

        void Icons()
        {
            iconLayer.Clear();
            if (gm.map == null) return;
            string trackedZone = gm.contracts.NextZone(gm.data.tracked);
            foreach (var p in gm.map.pois)
            {
                var zone = Zone.Find(p.id);
                if (zone != null && !zone.Active) continue;
                if (p.type == PoiType.Truck) continue;
                bool known;
                if (p.type == PoiType.Landmark) known = gm.fog.At(p.position) > 0.3f;
                else if (p.type == PoiType.Upgrade) known = gm.fog.At(p.position) > 0.5f && !gm.data.foundUpgrades.Contains(p.id);
                else known = gm.IsDiscovered(p) || p.type == PoiType.Watchtower && gm.fog.At(p.position) > 0.2f || string.IsNullOrEmpty(p.region) && gm.fog.At(p.position) > 0.4f;
                if (!known) continue;
                Vector2 c = ToCanvas(p.position);
                if (p.type == PoiType.Landmark)
                {
                    var l = K.Text(iconLayer, p.name.ToUpperInvariant(), "map-label");
                    l.style.left = c.x;
                    l.style.top = c.y - 12;
                    continue;
                }
                // hide delivery points nobody needs right now
                if (p.type == PoiType.Delivery && !ContractCatalog.All.Any(ct => gm.contracts.State(ct.id) != ContractState.Completed && gm.contracts.State(ct.id) != ContractState.Hidden && ct.objectives.Any(o => o.zone == p.id)))
                    continue;
                var col = zone ? zone.ZoneColor : Palette.Amber;
                if (p.type == PoiType.Upgrade) col = Palette.Amber;
                if (p.type == PoiType.Watchtower && gm.data.towers.Contains(p.id)) col = Palette.Moss;
                bool tracked = p.id == trackedZone;
                AddIcon(c, IconFor(p.type), col, p.name, tracked);
            }
            foreach (var tr in gm.trailers)
            {
                if (!tr || tr.IsAttached) continue;
                if (gm.fog.At(tr.transform.position) < 0.4f) continue;
                AddIcon(ToCanvas(tr.transform.position), "trailer", Palette.Ash, tr.displayName, false);
            }
            foreach (var t in gm.trucks)
            {
                if (!t) continue;
                bool owned = gm.IsOwned(t);
                if (!owned && !gm.data.towers.Contains("tower_east") && gm.fog.At(t.transform.position) < 0.5f) continue;
                if (t == gm.Active) continue;
                AddIcon(ToCanvas(t.transform.position), "truck", owned ? Palette.Bone : Palette.Rust, owned ? t.spec.name : $"{t.spec.name} (брошен)", false);
            }
            if (gm.Active)
            {
                var me = AddIcon(ToCanvas(gm.Active.transform.position), "player", Palette.Charcoal, gm.Active.spec.name, false);
                me.AddToClassList("map-icon--player");
                me.style.rotate = new Rotate(gm.Active.transform.eulerAngles.y);
            }
        }

        VisualElement AddIcon(Vector2 c, string icon, Color col, string name, bool tracked)
        {
            var e = K.Div(iconLayer, "map-icon");
            if (tracked) e.AddToClassList("map-icon--tracked");
            e.style.left = c.x;
            e.style.top = c.y;
            e.style.borderLeftColor = col; e.style.borderRightColor = col; e.style.borderTopColor = col; e.style.borderBottomColor = col;
            if (tracked) e.style.backgroundColor = new Color(0.94f, 0.66f, 0.19f, 0.9f);
            var img = K.Icon(e, icon, "map-icon__img");
            img.style.unityBackgroundImageTintColor = tracked ? Palette.Charcoal : col;
            e.RegisterCallback<PointerEnterEvent>(_ =>
            {
                tooltipText.text = name;
                K.Show(tooltip, true);
                var wb = e.worldBound;
                var local = view.WorldToLocal(new Vector2(wb.xMax, wb.yMin));
                tooltip.style.left = local.x + 6;
                tooltip.style.top = local.y - 6;
            });
            e.RegisterCallback<PointerLeaveEvent>(_ => K.Show(tooltip, false));
            return e;
        }

        // ---------------------------------------------------------------- side panel

        void SetTab(int t)
        {
            tab = (t + tabs.Length) % tabs.Length;
            for (int i = 0; i < tabLabels.Length; i++) tabLabels[i].EnableInClassList("tab--active", i == tab);
            Rebuild();
        }

        readonly List<object> rowData = new List<object>();

        void Rebuild()
        {
            int keep = menu.index;
            menu.Clear();
            rowData.Clear();
            if (tab < 2)
            {
                bool tasks = tab == 1;
                var items = ContractCatalog.All.Where(c => c.task == tasks && gm.contracts.State(c.id) != ContractState.Hidden)
                    .OrderBy(c => gm.contracts.State(c.id) == ContractState.Completed ? 2 : gm.contracts.State(c.id) == ContractState.Active ? 0 : 1).ToList();
                foreach (var c in items) AddContractRow(c);
                int hidden = ContractCatalog.All.Count(c => c.task == tasks && gm.contracts.State(c.id) == ContractState.Hidden);
                if (hidden > 0)
                {
                    var l = K.Text(list, $"Ещё {hidden} {(tasks ? "заданий" : "контрактов")} откроются на вышках региона", "body", "muted");
                    l.style.marginTop = 8;
                }
            }
            else
            {
                foreach (var t in gm.trucks.Where(x => x && gm.IsOwned(x))) AddTruckRow(t);
            }
            menu.Focus(Mathf.Min(keep, Mathf.Max(0, menu.items.Count - 1)));
            if (menu.items.Count == 0) details.Clear();
        }

        void AddContractRow(ContractDef c)
        {
            var st = gm.contracts.State(c.id);
            var el = K.Div(list, "row");
            K.Icon(el, st == ContractState.Completed ? "check" : c.task ? "visit" : "delivery", "row__icon");
            var col = K.Div(el, "grow");
            K.Text(col, c.title, "row__title");
            K.Text(col, c.client, "row__meta");
            string badge = st == ContractState.Active ? (gm.data.tracked == c.id ? "ОТСЛЕЖИВАЕТСЯ" : "АКТИВЕН") : st == ContractState.Completed ? "ВЫПОЛНЕН" : "ДОСТУПЕН";
            var b = K.Text(el, badge, "badge");
            if (st == ContractState.Available) b.AddToClassList("badge--amber");
            if (st == ContractState.Completed) b.AddToClassList("badge--ash");
            var it = new MenuItem { el = el, activate = () => ActOnContract(c) };
            menu.AddCustom(it);
            rowData.Add(c);
        }

        void AddTruckRow(Truck t)
        {
            var el = K.Div(list, "row");
            K.Icon(el, "truck", "row__icon");
            var col = K.Div(el, "grow");
            K.Text(col, t.spec.name, "row__title");
            var bed = GameManager.ActiveBed(t);
            K.Text(col, $"{t.spec.classLabel} · топливо {t.fuel:F0}/{t.spec.fuel:F0} л" + (bed ? $" · груз {bed.Used}/{bed.slots}" : ""), "row__meta");
            if (t == gm.Active) K.Text(el, "ЗА РУЛЁМ", "badge");
            var it = new MenuItem { el = el, activate = () => { if (t != gm.Active) { gm.SetActive(t, true); ui.Pop(); } } };
            menu.AddCustom(it);
            rowData.Add(t);
        }

        void ActOnContract(ContractDef c)
        {
            var st = gm.contracts.State(c.id);
            if (st == ContractState.Available) gm.contracts.Accept(c.id);
            else if (st == ContractState.Active) gm.data.tracked = c.id;
            Rebuild();
            Icons();
        }

        void ShowDetails()
        {
            details.Clear();
            if (menu.index < 0 || menu.index >= rowData.Count) return;
            var d = rowData[menu.index];
            if (d is ContractDef c)
            {
                var st = gm.contracts.State(c.id);
                K.Text(details, c.title.ToUpperInvariant(), "h1");
                K.Text(details, c.client, "h3");
                var desc = K.Text(details, c.description, "body");
                desc.style.marginTop = 8;
                desc.style.marginBottom = 8;
                for (int i = 0; i < c.objectives.Count; i++)
                {
                    var o = c.objectives[i];
                    bool done = gm.contracts.ObjectiveDone(c, i);
                    var row = K.Div(details, "objective");
                    if (done) row.AddToClassList("objective--done");
                    K.Icon(row, done ? "check" : o.type == ObjectiveType.Deliver ? "cargo" : "visit", "objective__icon");
                    string extra = o.type == ObjectiveType.Deliver ? $": {gm.contracts.Progress(c.id, i)}/{o.count}" : "";
                    var zn = Zone.Find(o.zone);
                    K.Text(row, o.text + extra + (zn != null ? $"  →  {zn.label}" : ""), "body");
                }
                var rw = K.Div(details, "hrow");
                rw.style.marginTop = 14;
                K.Text(rw, "НАГРАДА", "h3").style.marginRight = 14;
                K.Text(rw, K.Money(c.money), "money");
                K.Text(rw, $"   +{c.xp} опыта", "h2");
                var btns = K.Div(details, "hrow");
                btns.style.marginTop = 16;
                if (st == ContractState.Available) K.Button(btns, "ПРИНЯТЬ  [Enter]", () => ActOnContract(c));
                else if (st == ContractState.Active && gm.data.tracked != c.id) K.Button(btns, "ОТСЛЕЖИВАТЬ  [Enter]", () => ActOnContract(c));
                else if (st == ContractState.Active) K.Text(btns, "Цель отмечена на компасе", "body", "accent");
                string zid = gm.contracts.NextZone(c.id) ?? c.objectives[0].zone;
                var z = Zone.Find(zid);
                if (z != null) K.Button(btns, "ПОКАЗАТЬ НА КАРТЕ", () => CenterOn(z.transform.position), "btn--ghost");
            }
            else if (d is Truck t)
            {
                K.Text(details, t.spec.name.ToUpperInvariant(), "h1");
                K.Text(details, t.spec.classLabel, "h3");
                K.Text(details, t.spec.description, "body").style.marginTop = 8;
                K.Text(details, $"Шины: {TyreModel.Name(t.config.tyre)} · Надстройка: {TruckCatalog.AddonName(t.config.addon)}", "body", "muted").style.marginTop = 8;
                var btns = K.Div(details, "hrow");
                btns.style.marginTop = 16;
                if (t != gm.Active) K.Button(btns, "ПЕРЕКЛЮЧИТЬСЯ  [Enter]", () => { gm.SetActive(t, true); ui.Pop(); });
                K.Button(btns, "ПОКАЗАТЬ", () => CenterOn(t.transform.position), "btn--ghost");
            }
        }

        // ---------------------------------------------------------------- lifecycle

        public override void Show()
        {
            base.Show();
            BuildTexture();
            Icons();
            money.text = K.Money(gm.Money);
            int towers = MapLayoutInfo.Towers;
            int upgrades = gm.map ? gm.map.pois.Count(p => p.type == PoiType.Upgrade) : 0;
            regionStats.text = $"Контракты {ContractCatalog.All.Count(c => !c.task && gm.contracts.State(c.id) == ContractState.Completed)}/{ContractCatalog.All.Count(c => !c.task)}  ·  " +
                               $"Задания {ContractCatalog.All.Count(c => c.task && gm.contracts.State(c.id) == ContractState.Completed)}/{ContractCatalog.All.Count(c => c.task)}  ·  " +
                               $"Вышки {gm.data.towers.Count}/{towers}  ·  Улучшения {gm.data.foundUpgrades.Count}/{upgrades}  ·  Исследовано {gm.fog.Explored * 100f:F0}%  ·  Уровень {gm.Rank}";
            SetTab(tab);
            view.schedule.Execute(() =>
            {
                zoom = Mathf.Max(FitZoom, zoom);
                if (gm.Active) CenterOn(gm.Active.transform.position);
                else ApplyTransform();
            }).StartingIn(1);
        }

        public override void Tick()
        {
            menu.Tick();
            if (GameInput.Down(GameInput.TabLeft)) { UIRoot.Click(); SetTab(tab - 1); }
            if (GameInput.Down(GameInput.TabRight)) { UIRoot.Click(); SetTab(tab + 1); }
            if (GameInput.Down(GameInput.Back) || GameInput.Down(GameInput.Map)) ui.Pop();
        }
    }

    static class MapLayoutInfo
    {
        public static int Towers => Zone.All.Count(z => z.type == PoiType.Watchtower);
    }
}
