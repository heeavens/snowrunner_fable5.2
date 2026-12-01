using System.Collections.Generic;
using Offroad.CameraRig;
using Offroad.Gameplay;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Offroad.UI
{
    /// <summary>Driving HUD: fuel and damage, drive toggles and gearbox, tracker, compass, prompts, winch aim.</summary>
    public class HUD
    {
        VisualElement root, card, cardStats, fuelFill, dmgRow, prompts, winchLayer, winchBar, winchFill, depth, compass, hints, tracker;
        Label cardName, fuelValue, fuelCap, fuelRate, speed, speedUnit, gearLabel, depthText, compassDist, trackerTitle, stuckLabel;
        VisualElement rpmFill;
        readonly Dictionary<string, VisualElement> chips = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, (VisualElement root, Label val)> dmg = new Dictionary<string, (VisualElement, Label)>();
        readonly Dictionary<string, VisualElement> gearCells = new Dictionary<string, VisualElement>();
        readonly List<VisualElement> winchPool = new List<VisualElement>();
        readonly List<Label> compassTicks = new List<Label>();
        VisualElement compassMarker;
        Label winchLabel;
        float cardTimer;
        Truck lastTruck;
        UIRoot ui;
        GameManager gm => GameManager.Instance;

        public void Build(UIRoot u, VisualElement parent)
        {
            ui = u;
            root = K.Div(parent, "hud");
            root.pickingMode = PickingMode.Ignore;

            // truck card
            card = K.Div(root, "hud-truck");
            cardName = K.Text(card, "", "hud-truck__name");
            cardStats = K.Div(card);

            // fuel + damage
            var fuel = K.Div(root, "hud-fuel");
            var fr = K.Div(fuel, "fuel-row");
            K.Div(fr, "fuel-icon");
            fuelValue = K.Text(fr, "", "fuel-value");
            fuelCap = K.Text(fr, "", "fuel-cap");
            fuelRate = K.Text(fr, "", "fuel-rate");
            var fb = K.Div(fuel, "fuel-bar");
            fuelFill = K.Div(fb, "fuel-fill");
            dmgRow = K.Div(fuel, "dmg-row");
            foreach (var (key, icon) in new[] { ("tyre", "wheel"), ("susp", "suspension"), ("engine", "engine"), ("gearbox", "gearbox"), ("tank", "tank") })
            {
                var d = K.Div(dmgRow, "dmg");
                K.Icon(d, icon, "dmg__icon");
                var v = K.Text(d, "", "dmg__val");
                dmg[key] = (d, v);
            }

            // drive panel
            var drive = K.Div(root, "hud-drive");
            Chip(drive, "hand", "РУЧНИК", "handbrake", GameInput.Handbrake);
            Chip(drive, "awd", "ПОЛНЫЙ ПРИВОД", "awd", GameInput.Awd);
            Chip(drive, "diff", "БЛОКИРОВКА", "diff", GameInput.DiffLock);
            Chip(drive, "winch", "ЛЕБЁДКА", "winch", GameInput.Winch);
            var gp = K.Div(drive, "gear-panel");
            var sp = K.Div(gp);
            speed = K.Text(sp, "0", "speed");
            speedUnit = K.Text(sp, "км/ч", "speed-unit");
            speedUnit.style.unityTextAlign = TextAnchor.MiddleRight;
            speedUnit.style.marginRight = 18;
            var gateCol = K.Div(gp);
            var gate = K.Div(gateCol, "gear-gate");
            var h = K.Div(gate, "gear-line"); h.style.left = 75; h.style.top = 15; h.style.width = 2; h.style.height = 90;
            var w = K.Div(gate, "gear-line"); w.style.left = 20; w.style.top = 60; w.style.width = 110; w.style.height = 2;
            foreach (var (g, x, y) in new[] { ("H", 75, 15), ("A", 75, 60), ("L", 20, 60), ("N", 130, 60), ("R", 75, 105) })
            {
                var c = K.Text(gate, g, "gear-cell");
                c.style.left = x - 15;
                c.style.top = y - 15;
                gearCells[g] = c;
            }
            gearLabel = K.Text(gateCol, "", "gear-label");
            var rpm = K.Div(gateCol, "rpm-bar");
            rpmFill = K.Div(rpm, "rpm-fill");

            // tracker
            tracker = K.Div(root, "tracker");
            trackerTitle = K.Text(tracker, "", "tracker__title");

            // compass
            compass = K.Div(root, "compass");
            string[] dirs = { "С", "СВ", "В", "ЮВ", "Ю", "ЮЗ", "З", "СЗ" };
            for (int i = 0; i < 8; i++)
            {
                var l = K.Text(compass, dirs[i], "compass__tick");
                l.userData = i * 45f;
                compassTicks.Add(l);
            }
            for (int i = 0; i < 24; i++)
            {
                if (i % 3 == 0) continue;
                var l = K.Text(compass, "·", "compass__tick");
                l.userData = i * 15f;
                compassTicks.Add(l);
            }
            compassMarker = K.Div(compass, "compass__marker");
            compassDist = K.Text(root, "", "compass__dist");

            // prompts, winch, depth, hints
            prompts = K.Div(root, "prompts");
            winchLayer = K.Div(root, "layer");
            winchLayer.pickingMode = PickingMode.Ignore;
            winchLabel = K.Text(winchLayer, "", "winch-label");
            winchBar = K.Div(root, "winch-bar");
            winchFill = K.Div(winchBar, "winch-fill");
            depth = K.Div(root, "depth");
            K.Div(depth, "depth__icon");
            depthText = K.Text(depth, "", "depth__text");
            hints = K.Div(root, "hint-panel");
            stuckLabel = K.Text(root, "", "message");
            stuckLabel.style.bottom = 260;
            stuckLabel.style.fontSize = 22;
            SetVisible(false);
        }

        void Chip(VisualElement parent, string key, string label, string icon, UnityEngine.InputSystem.InputAction action)
        {
            var c = K.Div(parent, "chip");
            K.Text(c, label, "chip__label");
            K.Icon(c, icon, "chip__icon");
            K.Text(c, GameInput.Hint(action), "chip__key");
            chips[key] = c;
        }

        public void SetVisible(bool on) => K.Show(root, on);

        public void ShowTruckCard() => cardTimer = 7f;

        static string Grade(float v)
        {
            string[] g = { "D", "C-", "C", "C+", "B-", "B", "B+", "A-", "A", "S" };
            return g[Mathf.Clamp(Mathf.FloorToInt(v * g.Length), 0, g.Length - 1)];
        }

        void BuildCard(Truck t)
        {
            cardName.text = t.spec.name;
            cardStats.Clear();
            float ptw = Mathf.Clamp01(t.spec.torque * (t.config.engine == 0 ? 1f : t.config.engine == 1 ? 1.18f : 1.34f) / (t.rb.mass / 1000f) / 420f);
            float dur = Mathf.Clamp01((t.spec.durEngine + t.spec.durSuspension) / 450f);
            float eco = 1f - Mathf.Clamp01(t.spec.burnFull / 7f);
            foreach (var (label, v) in new[] { ("МОЩНОСТЬ / ВЕС", ptw), ("ПРОЧНОСТЬ", dur), ("РАСХОД ТОПЛИВА", eco) })
            {
                var row = K.Div(cardStats, "hud-truck__stat");
                K.Text(row, label, "hud-truck__label");
                var bar = K.Div(row, "hud-truck__bar");
                var f = K.Div(bar, "hud-truck__fill");
                f.style.width = Length.Percent(v * 100f);
                K.Text(row, Grade(v), "hud-truck__grade");
            }
        }

        public void Tick()
        {
            var t = gm.Active;
            if (!t) return;
            if (t != lastTruck)
            {
                lastTruck = t;
                BuildCard(t);
                cardTimer = 7f;
            }
            cardTimer -= Time.unscaledDeltaTime;
            card.style.opacity = Mathf.Clamp01(cardTimer);

            // fuel
            fuelValue.text = $"{t.fuel:F0}";
            fuelCap.text = $"/{t.spec.fuel:F0} л";
            fuelRate.text = $"{t.fuelRate:F1} л/мин";
            float ff = t.fuel / t.spec.fuel;
            fuelFill.style.width = Length.Percent(ff * 100f);
            fuelFill.EnableInClassList("fuel-fill--low", ff < 0.2f);
            SetDmg("tyre", null, 0, 0, TyreModel.Name(t.config.tyre).Substring(0, 3).ToUpperInvariant());
            SetDmg("susp", null, t.hpSuspension, t.spec.durSuspension);
            SetDmg("engine", null, t.hpEngine, t.spec.durEngine);
            SetDmg("gearbox", null, t.hpGearbox, t.spec.durGearbox);
            SetDmg("tank", null, t.hpTank, t.spec.durTank);

            // drive toggles
            Toggle("hand", t.handbrake, true);
            Toggle("awd", t.awdOn || t.AwdPermanent, t.HasAwd);
            Toggle("diff", t.diffOn || t.spec.diff == DriveFeature.Permanent, t.HasDiff);
            var winch = t.GetComponent<Offroad.Vehicles.Winch>();
            Toggle("winch", winch && winch.state != Offroad.Vehicles.Winch.State.Idle, true);
            bool kmh = gm.settings.kmh;
            speed.text = $"{(kmh ? t.SpeedKmh : t.SpeedKmh * 0.621f):F0}";
            speedUnit.text = kmh ? "км/ч" : "миль/ч";
            string g = t.GearLabel();
            foreach (var kv in gearCells) kv.Value.EnableInClassList("gear-cell--on", kv.Key == g);
            gearLabel.text = !t.engineOn ? "ДВИГАТЕЛЬ ВЫКЛ" : g == "A" ? $"АВТО · {t.gear}" : g == "L" ? "ПОНИЖЕННАЯ" : g == "H" ? $"ВЫСШАЯ · {t.gear}" : g == "R" ? "ЗАДНИЙ ХОД" : "НЕЙТРАЛЬ";
            rpmFill.style.width = Length.Percent(Mathf.Clamp01(t.rpm / t.spec.redline) * 100f);

            Tracker();
            Compass(t);
            Prompts(t);
            WinchUi(t, winch);

            // water depth
            float wd = 0f;
            foreach (var w in t.wheels) wd = Mathf.Max(wd, w.waterDepth);
            K.Show(depth, wd > 0.15f);
            if (wd > 0.15f)
            {
                float intakeY = t.IntakeHeight;
                depthText.text = $"ГЛУБИНА {wd:F1} м  ·  ВОЗДУХОЗАБОРНИК {intakeY:F1} м";
                depth.EnableInClassList("depth--danger", wd > intakeY * 0.8f);
            }

            // stuck hint
            bool stuck = t.stuckTimer > 6f;
            stuckLabel.text = stuck ? $"Застряли? Полный привод [{GameInput.Hint(GameInput.Awd)}], блокировка [{GameInput.Hint(GameInput.DiffLock)}], пониженная [{GameInput.Hint(GameInput.LowGear)}], лебёдка [{GameInput.Hint(GameInput.Winch)}] — или эвакуация [{GameInput.Hint(GameInput.Recover)}]" : "";
            stuckLabel.EnableInClassList("message--in", stuck);

            Hints(t, winch);
        }

        void SetDmg(string key, string icon, float hp, float max, string text = null)
        {
            var (r, v) = dmg[key];
            if (text != null) { v.text = text; r.RemoveFromClassList("dmg--bad"); return; }
            v.text = $"{hp:F0}";
            r.EnableInClassList("dmg--bad", hp < max * 0.35f);
        }

        void Toggle(string key, bool on, bool available)
        {
            var c = chips[key];
            c.EnableInClassList("chip--on", on);
            c.EnableInClassList("chip--na", !available);
        }

        void Tracker()
        {
            string id = gm.data.tracked;
            var c = ContractCatalog.Get(id);
            if (c == null || gm.contracts.State(id) != ContractState.Active)
            {
                K.Show(tracker, false);
                return;
            }
            K.Show(tracker, true);
            trackerTitle.text = c.title.ToUpperInvariant();
            while (tracker.childCount > 1) tracker.RemoveAt(1);
            for (int i = 0; i < c.objectives.Count; i++)
            {
                var o = c.objectives[i];
                bool done = gm.contracts.ObjectiveDone(c, i);
                var row = K.Div(tracker, "tracker__row");
                string count = o.type == ObjectiveType.Deliver ? $" {gm.contracts.Progress(c.id, i)}/{o.count}" : "";
                var l = K.Text(row, o.text + count, "tracker__text");
                if (done) l.AddToClassList("tracker__done");
                K.Icon(row, done ? "check" : (o.type == ObjectiveType.Deliver ? "cargo" : "visit"), "tracker__icon");
            }
        }

        void Compass(Truck t)
        {
            float heading = TruckCamera.Instance ? TruckCamera.Instance.Heading : t.transform.eulerAngles.y;
            float width = 600f;
            foreach (var l in compassTicks)
            {
                float d = Mathf.DeltaAngle(heading, (float)l.userData);
                bool vis = Mathf.Abs(d) < 90f;
                l.style.display = vis ? DisplayStyle.Flex : DisplayStyle.None;
                l.style.left = width * 0.5f + d / 90f * width * 0.5f;
                l.style.opacity = 1f - Mathf.Abs(d) / 95f;
            }
            string zid = gm.contracts.NextZone(gm.data.tracked);
            var z = zid != null ? Zone.Find(zid) : null;
            if (z != null)
            {
                Vector3 to = z.transform.position - t.transform.position;
                float ang = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float d = Mathf.Clamp(Mathf.DeltaAngle(heading, ang), -88f, 88f);
                compassMarker.style.display = DisplayStyle.Flex;
                compassMarker.style.left = width * 0.5f + d / 90f * width * 0.5f;
                float dist = new Vector2(to.x, to.z).magnitude;
                compassDist.text = $"{z.label} · {(dist > 1000f ? $"{dist / 1000f:F1} км" : $"{dist:F0} м")}";
            }
            else
            {
                compassMarker.style.display = DisplayStyle.None;
                compassDist.text = "";
            }
        }

        void Prompts(Truck t)
        {
            prompts.Clear();
            var pc = PlayerController.Instance;
            if (pc == null) return;
            bool first = true;
            foreach (var p in pc.prompts)
            {
                var row = K.Div(prompts, "prompt");
                if (!p.enabled) row.AddToClassList("prompt--disabled");
                if (p.action != null && p.enabled && first)
                {
                    K.Text(row, GameInput.Hint(GameInput.Interact), "key");
                    first = false;
                }
                K.Text(row, p.text.ToUpperInvariant(), "prompt__text");
            }
            var hitch = t.GetComponent<TrailerHitch>();
            if (hitch && !hitch.attached)
            {
                var cand = hitch.FindCandidate(out _, out string why);
                if (cand != null)
                {
                    var row = K.Div(prompts, "prompt");
                    K.Text(row, GameInput.Hint(GameInput.Trailer), "key");
                    K.Text(row, ("Прицепить: " + cand.displayName).ToUpperInvariant(), "prompt__text");
                }
            }
            if (!t.engineOn)
            {
                var row = K.Div(prompts, "prompt");
                K.Text(row, GameInput.Hint(GameInput.Throttle), "key");
                K.Text(row, "ЗАВЕСТИ ДВИГАТЕЛЬ", "prompt__text");
            }
        }

        void WinchUi(Truck t, Offroad.Vehicles.Winch w)
        {
            int used = 0;
            K.Show(winchBar, w && w.state == Offroad.Vehicles.Winch.State.Attached);
            winchLabel.text = "";
            if (w && w.state == Offroad.Vehicles.Winch.State.Attached)
                winchFill.style.width = Length.Percent(Mathf.Clamp01(w.tension / t.WinchForce) * 100f);
            if (w && w.state == Offroad.Vehicles.Winch.State.Aiming && Camera.main)
            {
                var panel = winchLayer.panel;
                for (int i = 0; i < w.candidates.Count && used < 40; i++)
                {
                    Vector3 sp = Camera.main.WorldToScreenPoint(w.candidates[i].point);
                    if (sp.z <= 0f) continue;
                    Vector2 pp = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y));
                    if (used >= winchPool.Count) winchPool.Add(K.Div(winchLayer, "winch-marker"));
                    var m = winchPool[used++];
                    m.style.display = DisplayStyle.Flex;
                    m.style.left = pp.x;
                    m.style.top = pp.y;
                    bool sel = i == w.selected;
                    m.EnableInClassList("winch-marker--sel", sel);
                    if (sel)
                    {
                        float dist = Vector3.Distance(t.winchPoint.position, w.candidates[i].point);
                        winchLabel.text = $"{w.candidates[i].label.ToUpperInvariant()} · {dist:F0} м";
                        winchLabel.style.left = pp.x + 30;
                        winchLabel.style.top = pp.y - 12;
                    }
                }
            }
            for (int i = used; i < winchPool.Count; i++) winchPool[i].style.display = DisplayStyle.None;
        }

        void Hints(Truck t, Offroad.Vehicles.Winch w)
        {
            bool show = gm.settings.showHints;
            K.Show(hints, show);
            if (!show) return;
            hints.Clear();
            void Line(string k, string l)
            {
                var h = K.Div(hints, "hint-line");
                K.Text(h, k, "key");
                K.Text(h, l, "key-label");
            }
            if (w && w.state == Offroad.Vehicles.Winch.State.Aiming)
            {
                Line("ЛКМ / " + GameInput.Hint(GameInput.Interact), "Зацепить трос");
                Line("Мышь", "Выбрать точку");
                Line(GameInput.Hint(GameInput.Winch), "Отмена");
                if (w.candidates.Count == 0) Line("—", $"Нет опор ближе {t.WinchLength:F0} м");
            }
            else if (w && w.state == Offroad.Vehicles.Winch.State.Attached)
            {
                Line(GameInput.Hint(GameInput.WinchIn), "Подтянуть");
                Line(GameInput.Hint(GameInput.WinchOut), "Отпустить трос");
                Line(GameInput.Hint(GameInput.Winch), "Отцепить");
            }
            else
            {
                Line(GameInput.Hint(GameInput.Awd), "Полный привод");
                Line(GameInput.Hint(GameInput.DiffLock), "Блокировка");
                Line(GameInput.Hint(GameInput.LowGear), "Пониженная");
                Line(GameInput.Hint(GameInput.Winch), "Лебёдка");
                Line(GameInput.Hint(GameInput.Map), "Карта");
            }
        }
    }
}
