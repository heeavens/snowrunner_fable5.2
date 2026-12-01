using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Offroad.CameraRig;
using Offroad.Gameplay;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Offroad.UI
{
    /// <summary>
    /// Owns the UI Toolkit document, every screen, the HUD, toasts and fades, and routes input
    /// between them. All text is Russian.
    /// </summary>
    public class UIRoot : MonoBehaviour
    {
        public static UIRoot Instance { get; private set; }
        public static event Action OnClick, OnHover, OnConfirmSound;

        public static void Click() => OnClick?.Invoke();
        public static void Hover() => OnHover?.Invoke();

        UIDocument doc;
        public VisualElement Root { get; private set; }
        VisualElement fade, toastStack, screens;
        Label message;
        float messageTimer;

        public HUD hud;
        public TitleScreen title;
        public PauseScreen pause;
        public SettingsScreen settings;
        public CreditsScreen credits;
        public MapScreen map;
        public GarageScreen garage;
        public CargoScreen cargo;
        public DialogScreen dialog;
        public EndingScreen ending;
        readonly Stack<UIScreen> stack = new Stack<UIScreen>();

        GameManager gm => GameManager.Instance;

        void Awake()
        {
            Instance = this;
            GameBootstrap.ShowTitle = ShowTitle;
            doc = gameObject.AddComponent<UIDocument>();
            doc.panelSettings = Resources.Load<PanelSettings>("UI/PanelSettings");
            doc.sortingOrder = 10;
        }

        void OnEnable()
        {
            GameManager.Notify += Toast;
            GameManager.RankUp += RankUp;
            GameManager.RegionComplete += RegionComplete;
            PlayerController.Message += Message;
            PlayerController.OpenGarage += OpenGarage;
            PlayerController.OpenMap += OpenMap;
            PlayerController.OpenPause += OpenPause;
            PlayerController.OpenCargo += OpenCargo;
            PlayerController.AskRecover += AskRecover;
            TrailerHitch.OnMessage += Message;
            TrailerHitch.OnCoupled += (t, tr) => Message($"Прицеплено: {tr.displayName}");
            TrailerHitch.OnUncoupled += (t, tr) => Message($"Отцеплено: {tr.displayName}");
        }

        void OnDisable()
        {
            GameManager.Notify -= Toast;
            GameManager.RankUp -= RankUp;
            GameManager.RegionComplete -= RegionComplete;
            PlayerController.Message -= Message;
            PlayerController.OpenGarage -= OpenGarage;
            PlayerController.OpenMap -= OpenMap;
            PlayerController.OpenPause -= OpenPause;
            PlayerController.OpenCargo -= OpenCargo;
            PlayerController.AskRecover -= AskRecover;
            TrailerHitch.OnMessage -= Message;
        }

        void Start()
        {
            Root = doc.rootVisualElement;
            Root.AddToClassList("root");
            Root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Game"));
            Root.pickingMode = PickingMode.Ignore;

            hud = new HUD();
            hud.Build(this, Root);
            screens = K.Div(Root, "layer");
            screens.pickingMode = PickingMode.Ignore;
            map = Add(new MapScreen());
            garage = Add(new GarageScreen());
            cargo = Add(new CargoScreen());
            pause = Add(new PauseScreen());
            title = Add(new TitleScreen());
            settings = Add(new SettingsScreen());
            credits = Add(new CreditsScreen());
            ending = Add(new EndingScreen());
            dialog = Add(new DialogScreen());

            toastStack = K.Div(Root, "toasts");
            toastStack.pickingMode = PickingMode.Ignore;
            message = K.Text(Root, "", "message");
            message.pickingMode = PickingMode.Ignore;
            fade = K.Div(Root, "fade");
            fade.pickingMode = PickingMode.Ignore;
            SettingsApplier.Apply(gm.settings);
        }

        T Add<T>(T s) where T : UIScreen
        {
            s.Build(this, screens);
            return s;
        }

        // ---------------------------------------------------------------- screen stack

        public UIScreen Top => stack.Count > 0 ? stack.Peek() : null;

        public void Push(UIScreen s)
        {
            if (Top != null) Top.Hide();
            stack.Push(s);
            s.Show();
            hud.SetVisible(false);
        }

        public void Pop()
        {
            if (stack.Count == 0) return;
            stack.Pop().Hide();
            if (Top != null) Top.Show();
            else if (gm.State != GameState.Title)
            {
                gm.SetState(GameState.Playing);
                hud.SetVisible(true);
                TruckCamera.Instance?.ClearMenuShot();
            }
        }

        public void ClearStack()
        {
            while (stack.Count > 0) stack.Pop().Hide();
        }

        void Update()
        {
            if (Root == null) return;
            var top = Top;
            if (top != null) top.Tick();
            if (gm != null && gm.State == GameState.Playing && top == null) hud.Tick();
            if (messageTimer > 0f)
            {
                messageTimer -= Time.unscaledDeltaTime;
                if (messageTimer <= 0f) message.RemoveFromClassList("message--in");
            }
            if (gm != null && gm.State == GameState.Title && TruckCamera.Instance && gm.titleCameraLook)
            {
                // slow drift across the parked fleet, looking up the road towards the hills
                float a = (Mathf.Sin(Time.unscaledTime * 0.035f) * 26f + 18f) * Mathf.Deg2Rad;
                Vector3 c = gm.titleCameraLook.position + new Vector3(0f, 0f, 2f);
                Vector3 p = c + new Vector3(Mathf.Sin(a) * 19f, 4.2f, Mathf.Cos(a) * 19f);
                // aim past the trucks so they sit in the right third, menu on the left
                Vector3 right = Vector3.Cross(Vector3.up, (c - p).normalized);
                TruckCamera.Instance.SetMenuShot(p, c + Vector3.up * 1.6f - right * 6.5f);
            }
        }

        // ---------------------------------------------------------------- flows

        public void ShowTitle()
        {
            gm.SetState(GameState.Title);
            gm.PreviewFleet();
            ClearStack();
            hud.SetVisible(false);
            Push(title);
            FadeIn(1.2f);
        }

        public void StartGame(bool load)
        {
            StartCoroutine(FadeThen(() =>
            {
                ClearStack();
                TruckCamera.Instance?.ClearMenuShot();
                bool ok = load && gm.LoadGame();
                if (!ok) { SaveSystem.Delete(); gm.NewGame(); }
                hud.SetVisible(true);
                hud.ShowTruckCard();
            }));
        }

        public void QuitToTitle()
        {
            gm.SaveGame();
            StartCoroutine(FadeThen(() => ShowTitle()));
        }

        void OpenPause()
        {
            if (Top != null) return;
            gm.SetState(GameState.Paused);
            Push(pause);
        }

        void OpenMap()
        {
            if (Top != null) return;
            gm.SetState(GameState.Menu);
            Push(map);
        }

        void OpenGarage()
        {
            if (Top != null) return;
            gm.SetState(GameState.Menu);
            Push(garage);
        }

        void OpenCargo(Zone z)
        {
            if (Top != null) return;
            gm.SetState(GameState.Menu);
            cargo.zone = z;
            Push(cargo);
        }

        void AskRecover()
        {
            if (Top != null || !gm.Active) return;
            gm.SetState(GameState.Paused);
            dialog.Open("Эвакуация", $"Доставить {gm.Active.spec.name} в гараж за {K.Money(GameManager.RecoverPrice)}?\nПрицеп будет отцеплен и останется на месте.",
                "Эвакуировать", () =>
                {
                    if (!gm.Recover(gm.Active)) Message("Недостаточно денег");
                    Pop();
                }, "Отмена", Pop);
            Push(dialog);
        }

        public void RecoverFromPause()
        {
            Pop();
            AskRecover();
        }

        void RegionComplete()
        {
            StartCoroutine(EndingSoon());
        }

        IEnumerator EndingSoon()
        {
            yield return new WaitForSecondsRealtime(4f);
            while (Top != null) yield return null;
            gm.SetState(GameState.Menu);
            Push(ending);
        }

        void RankUp(int rank)
        {
            Toast($"Новый уровень: {rank}", "Открыты новые машины и улучшения в гараже.", Palette.Amber);
        }

        // ---------------------------------------------------------------- feedback

        public void Toast(string title, string body, Color c)
        {
            var t = K.Div(toastStack, "toast");
            t.style.borderTopColor = c;
            var tl = K.Text(t, title.ToUpperInvariant(), "toast__title");
            tl.style.color = c;
            K.Text(t, body, "toast__body");
            t.schedule.Execute(() => t.AddToClassList("toast--in")).StartingIn(30);
            t.schedule.Execute(() => t.RemoveFromClassList("toast--in")).StartingIn(5200);
            t.schedule.Execute(() => t.RemoveFromHierarchy()).StartingIn(5600);
            while (toastStack.childCount > 4) toastStack.RemoveAt(0);
            OnConfirmSound?.Invoke();
        }

        public void Message(string text)
        {
            if (message == null) return;
            message.text = text;
            message.AddToClassList("message--in");
            messageTimer = 2.4f;
        }

        public void FadeIn(float t) => StartCoroutine(FadeTo(1f, 0f, t));

        IEnumerator FadeTo(float from, float to, float t)
        {
            fade.style.opacity = from;
            yield return Ease.Tween(t, k => fade.style.opacity = Mathf.Lerp(from, to, k), Ease.OutCubic);
        }

        IEnumerator FadeThen(Action a)
        {
            yield return FadeTo(0f, 1f, 0.45f);
            a();
            yield return null;
            yield return FadeTo(1f, 0f, 0.6f);
        }
    }

    // ==================================================================== title

    public class TitleScreen : UIScreen
    {
        MenuList menu;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "title-bottom");
            var strip = K.Div(root, "title-strip");
            K.Text(strip, "БЕЗДОРОЖЬЕ", "logo");
            var bar = K.Div(strip, "logo-bar");
            var stroke = K.Div(bar, "logo-stroke");
            K.Text(stroke, "ВЕЛИКИЕ ОЗЁРА", "logo-sub");
            K.Text(bar, "КЕДРОВЫЙ РУЧЕЙ · МИЧИГАН", "logo-region");
            menu = new MenuList(K.Div(strip, "menu"));
            menu.Add("ПРОДОЛЖИТЬ", () => ui.StartGame(true), () => SaveSystem.HasSave);
            menu.Add("НОВАЯ ИГРА", NewGame);
            menu.Add("НАСТРОЙКИ", () => ui.Push(ui.settings));
            menu.Add("АВТОРЫ", () => ui.Push(ui.credits));
            menu.Add("ВЫХОД", Quit);
            var foot = K.Div(root, "title-footer");
            K.KeyHint(foot, "Enter", "Выбрать");
            K.KeyHint(foot, "↑ ↓", "Навигация");
            K.Text(root, "Оригинальная игра на Unity 6 · v1.0", "version");
        }

        void NewGame()
        {
            if (SaveSystem.HasSave)
            {
                ui.dialog.Open("Новая игра", "Текущее сохранение будет удалено. Продолжить?", "Начать заново", () => { ui.Pop(); ui.StartGame(false); }, "Отмена", () => ui.Pop());
                ui.Push(ui.dialog);
            }
            else ui.StartGame(false);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public override void Show()
        {
            base.Show();
            menu.RefreshAll();
            menu.Focus(SaveSystem.HasSave ? 0 : 1);
        }

        public override void Tick() => menu.Tick();
    }

    // ==================================================================== pause

    public class PauseScreen : UIScreen
    {
        MenuList menu;
        Label money, rank, stats;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "dim");
            var strip = K.Div(root, "title-strip");
            K.Header(strip, "ПАУЗА");
            var info = K.Div(strip, "hrow");
            money = K.Text(info, "", "money");
            rank = K.Text(info, "", "h2");
            rank.style.marginLeft = 30;
            stats = K.Text(strip, "", "body", "muted");
            stats.style.marginBottom = 30;
            menu = new MenuList(K.Div(strip, "menu"));
            menu.Add("ПРОДОЛЖИТЬ", () => ui.Pop());
            menu.Add("КАРТА И КОНТРАКТЫ", () => { ui.Pop(); GameManager.Instance.SetState(GameState.Menu); ui.Push(ui.map); });
            menu.Add($"ЭВАКУАЦИЯ В ГАРАЖ ({K.Money(GameManager.RecoverPrice)})", () => ui.RecoverFromPause());
            menu.Add("СОХРАНИТЬ ИГРУ", () => { GameManager.Instance.SaveGame(); ui.Message("Игра сохранена"); });
            menu.Add("НАСТРОЙКИ", () => ui.Push(ui.settings));
            menu.Add("ГЛАВНОЕ МЕНЮ", () => ui.QuitToTitle());
            var foot = K.Div(root, "title-footer");
            K.KeyHint(foot, "Enter", "Выбрать");
            K.KeyHint(foot, "Esc", "Продолжить");
        }

        public override void Show()
        {
            base.Show();
            var gm = GameManager.Instance;
            money.text = K.Money(gm.Money);
            rank.text = $"УРОВЕНЬ {gm.Rank}";
            int c = gm.contracts.CompletedCount, n = ContractCatalog.All.Count;
            var t = TimeSpan.FromSeconds(gm.data.playTime);
            stats.text = $"Выполнено: {c} из {n}   ·   Исследовано: {gm.fog.Explored * 100f:F0}%   ·   В пути: {(int)t.TotalHours} ч {t.Minutes:00} мин";
            menu.Focus(0);
        }

        public override void Tick()
        {
            menu.Tick();
            if (GameInput.Down(GameInput.Back)) ui.Pop();
        }
    }

    // ==================================================================== settings

    public static class SettingsApplier
    {
        static readonly string[] qualityNames = { "Низкое", "Высокое", "Ультра" };
        public static string QualityName(int q) => qualityNames[Mathf.Clamp(q, 0, 2)];

        // Standard sizes instead of Screen.resolutions: that list is one entry in the editor and a long,
        // refresh-rate-duplicated mode list on macOS displays.
        static readonly (int w, int h, string tag)[] resolutionList =
        {
            (1280, 720, "HD"), (1440, 900, null), (1600, 900, null), (1920, 1080, "Full HD"),
            (1920, 1200, null), (2560, 1440, "QHD"), (2560, 1600, null), (3840, 2160, "4K"),
        };
        static int appliedW = -1, appliedH = -1;
        static FullScreenMode appliedMode;

        /// <summary>Sizes that fit the current display; index -1 stands for the display's own resolution.</summary>
        public static List<(int w, int h, string tag)> Resolutions()
        {
            int maxW = Display.main.systemWidth, maxH = Display.main.systemHeight;
            return resolutionList.Where(r => r.w <= maxW && r.h <= maxH).ToList();
        }

        static int ResolutionIndex(SettingsData s) => Resolutions().FindIndex(r => r.w == s.resWidth && r.h == s.resHeight);

        public static string ResolutionName(SettingsData s)
        {
            var list = Resolutions();
            int i = ResolutionIndex(s);
            if (i < 0) return $"Как у экрана ({Display.main.systemWidth}×{Display.main.systemHeight})";
            return $"{list[i].w}×{list[i].h}" + (list[i].tag != null ? $" ({list[i].tag})" : "");
        }

        public static void StepResolution(SettingsData s, int d)
        {
            var list = Resolutions();
            int i = Mathf.Clamp(ResolutionIndex(s) + d, -1, list.Count - 1);
            s.resWidth = i < 0 ? 0 : list[i].w;
            s.resHeight = i < 0 ? 0 : list[i].h;
        }

        static void ApplyDisplay(SettingsData s)
        {
            var mode = s.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            int w = s.resWidth, h = s.resHeight;
            if (ResolutionIndex(s) < 0)
            {
                w = Display.main.systemWidth;
                h = Display.main.systemHeight;
                if (!s.fullscreen)
                {
                    // a display-sized window would sit under the menu bar: take the largest size that fits
                    var fit = Resolutions().LastOrDefault(r => r.w <= w * 0.9f && r.h <= h * 0.9f);
                    if (fit.w > 0) { w = fit.w; h = fit.h; }
                }
            }
            if (w == appliedW && h == appliedH && mode == appliedMode) return;
            appliedW = w;
            appliedH = h;
            appliedMode = mode;
            Screen.SetResolution(w, h, mode);
        }

        public static void Apply(SettingsData s)
        {
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (rp)
            {
                rp.shadowDistance = s.quality == 0 ? 110f : s.quality == 1 ? 220f : 320f;
                rp.msaaSampleCount = s.quality == 0 ? 1 : 4;
                rp.renderScale = s.quality == 0 ? 0.85f : 1f;
            }
            var t = Terrain.activeTerrain;
            if (t)
            {
                t.treeDistance = Mathf.Lerp(500f, 1300f, s.drawDistance);
                t.detailObjectDistance = s.quality == 0 ? 60f : Mathf.Lerp(80f, 160f, s.drawDistance);
                t.heightmapPixelError = s.quality == 0 ? 8f : 4f;
            }
            QualitySettings.lodBias = Mathf.Lerp(1f, 2.6f, s.drawDistance) * (s.quality == 0 ? 0.7f : 1f);
            QualitySettings.vSyncCount = s.vsync ? 1 : 0;
            ApplyDisplay(s);
            if (TruckCamera.Instance)
            {
                TruckCamera.Instance.sensitivity = s.sensitivity;
                TruckCamera.Instance.invertY = s.invertY;
                TruckCamera.Instance.SetFov(s.fov);
            }
            Audio.AudioManager.ApplyVolumes(s);
        }
    }

    public class SettingsScreen : UIScreen
    {
        MenuList menu;
        VisualElement tabsRow, listHost, keysHost;
        int tab;
        readonly string[] tabs = { "ГРАФИКА", "ЗВУК", "УПРАВЛЕНИЕ" };
        Label[] tabLabels;
        SettingsData S => GameManager.Instance.settings;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "dim");
            var strip = K.Div(root, "title-strip");
            strip.style.width = 1100;
            K.Header(strip, "НАСТРОЙКИ");
            tabsRow = K.Div(strip, "tabs");
            tabLabels = new Label[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                tabLabels[i] = K.Text(tabsRow, tabs[i], "tab");
                tabLabels[i].RegisterCallback<ClickEvent>(_ => { UIRoot.Click(); SetTab(k); });
            }
            listHost = K.Div(strip, "menu", "menu-small");
            listHost.style.width = 820;
            menu = new MenuList(listHost) { wrap = false };
            keysHost = K.Div(strip);
            var foot = K.Div(root, "title-footer");
            K.KeyHint(foot, "← →", "Изменить");
            K.KeyHint(foot, "Q / E", "Вкладка");
            K.KeyHint(foot, "Esc", "Назад");
        }

        void SetTab(int t)
        {
            tab = (t + tabs.Length) % tabs.Length;
            for (int i = 0; i < tabLabels.Length; i++) tabLabels[i].EnableInClassList("tab--active", i == tab);
            menu.Clear();
            keysHost.Clear();
            var s = S;
            void Apply() => SettingsApplier.Apply(s);
            switch (tab)
            {
                case 0:
                    menu.AddOption("Качество графики", () => SettingsApplier.QualityName(s.quality), d => { s.quality = Mathf.Clamp(s.quality + d, 0, 2); Apply(); });
                    menu.AddOption("Режим экрана", () => s.fullscreen ? "Полный экран" : "В окне", d => { s.fullscreen = !s.fullscreen; Apply(); });
                    menu.AddOption("Разрешение", () => SettingsApplier.ResolutionName(s), d => { SettingsApplier.StepResolution(s, d); Apply(); });
                    menu.AddOption("Вертикальная синхронизация", () => s.vsync ? "Вкл" : "Выкл", d => { s.vsync = !s.vsync; Apply(); });
                    menu.AddOption("Дальность прорисовки", () => $"{s.drawDistance * 100f:F0}%", d => { s.drawDistance = Mathf.Clamp01(s.drawDistance + d * 0.1f); Apply(); });
                    menu.AddOption("Поле зрения", () => $"{s.fov:F0}°", d => { s.fov = Mathf.Clamp(s.fov + d * 5f, 40f, 80f); Apply(); });
                    break;
                case 1:
                    menu.AddOption("Общая громкость", () => $"{s.master * 100f:F0}%", d => { s.master = Mathf.Clamp01(s.master + d * 0.1f); Apply(); });
                    menu.AddOption("Музыка и меню", () => $"{s.music * 100f:F0}%", d => { s.music = Mathf.Clamp01(s.music + d * 0.1f); Apply(); });
                    menu.AddOption("Двигатель и эффекты", () => $"{s.sfx * 100f:F0}%", d => { s.sfx = Mathf.Clamp01(s.sfx + d * 0.1f); Apply(); });
                    menu.AddOption("Окружение", () => $"{s.ambient * 100f:F0}%", d => { s.ambient = Mathf.Clamp01(s.ambient + d * 0.1f); Apply(); });
                    break;
                default:
                    menu.AddOption("Чувствительность камеры", () => $"{s.sensitivity * 1000f:F0}", d => { s.sensitivity = Mathf.Clamp(s.sensitivity + d * 0.02f, 0.04f, 0.4f); Apply(); });
                    menu.AddOption("Инверсия оси Y", () => s.invertY ? "Вкл" : "Выкл", d => { s.invertY = !s.invertY; Apply(); });
                    menu.AddOption("Единицы скорости", () => s.kmh ? "км/ч" : "миль/ч", d => s.kmh = !s.kmh);
                    menu.AddOption("Подсказки управления", () => s.showHints ? "Вкл" : "Выкл", d => s.showHints = !s.showHints);
                    var grid = K.Div(keysHost);
                    grid.style.marginTop = 24;
                    grid.style.flexDirection = FlexDirection.Row;
                    grid.style.flexWrap = Wrap.Wrap;
                    grid.style.width = 900;
                    foreach (var (k, l) in Bindings)
                    {
                        var h = K.Div(grid, "hint-line");
                        h.style.width = 440;
                        K.Text(h, k, "key");
                        K.Text(h, l, "key-label");
                    }
                    break;
            }
            menu.Focus(0);
        }

        public static readonly (string, string)[] Bindings =
        {
            ("W / S", "Газ / тормоз, задний ход"), ("A / D", "Руль"), ("Пробел", "Ручной тормоз"), ("Q", "Полный привод"),
            ("X", "Блокировка дифференциала"), ("Z", "Пониженная передача"), ("V", "Высшая передача"), ("F", "Лебёдка"),
            ("Shift / Ctrl", "Лебёдка: тянуть / отпустить"), ("T", "Прицеп"), ("E", "Действие в зоне"), ("M / Tab", "Карта"),
            ("C", "Камера"), ("L", "Фары"), ("H", "Сигнал"), ("Backspace", "Эвакуация"), ("Мышь", "Обзор, колесо — зум"), ("Esc", "Пауза"),
        };

        public override void Show()
        {
            base.Show();
            SetTab(tab);
        }

        public override void Hide()
        {
            base.Hide();
            SaveSystem.SaveSettings(S);
        }

        public override void Tick()
        {
            menu.Tick();
            if (GameInput.Down(GameInput.TabLeft)) { UIRoot.Click(); SetTab(tab - 1); }
            if (GameInput.Down(GameInput.TabRight)) { UIRoot.Click(); SetTab(tab + 1); }
            if (GameInput.Down(GameInput.Back)) ui.Pop();
        }
    }

    // ==================================================================== credits

    public class CreditsScreen : UIScreen
    {
        VisualElement scroll;
        float y;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "dim");
            var host = K.Div(root, "layer");
            host.style.overflow = Overflow.Hidden;
            scroll = K.Div(host, "credits-scroll");
            K.Text(scroll, "БЕЗДОРОЖЬЕ: ВЕЛИКИЕ ОЗЁРА", "ending-title").style.fontSize = 64;
            void H(string t) => K.Text(scroll, t, "credit-head");
            void L(string t) => K.Text(scroll, t, "credit-line");
            H("ИГРА");
            L("Оригинальная игра о грузоперевозках по бездорожью. Регион «Кедровый Ручей», Мичиган.");
            L("Дизайн, программирование, физика, модели и уровень — создано с помощью Claude (Anthropic)");
            H("ТЕХНОЛОГИИ");
            L("Unity 6 · Universal Render Pipeline · Cinemachine · UI Toolkit · Input System");
            L("Blender 5 — модели грузовиков, прицепов, грузов и построек");
            H("ТЕКСТУРЫ И НЕБО");
            L("Poly Haven (polyhaven.com) — CC0. Грунт, грязь, снег, кора, камень, асфальт, металл, дерево, кирпич; HDRI «Kloofendal Overcast».");
            H("ЗВУК");
            L("Freesound (freesound.org). Записи CC0 авторов: Therancher01, jackthemurray, holderall, ibirdfilm, C-V, fastson, kyles, conleec, Mullumbimby, YellowJacketStudios, mincedbeats, rodrigocswm, rabbydaw, buzkill, mpuffenbarger, Rmutt, craigsmith, walthamstow_walker, bengomori, ryansitz, TRP, felix.blume, harrisonlace, squareal, TheLittleCrow, Villehardt, gluckose, richwise, jmbphilmes, tbrook, adamdavidsmith, nmscher, martinimeniscus, goose278.");
            L("CC BY 4.0: «V8 Dodge RAM 1500 Engine Starting, Idling, then Driving» — sketchy.dog; «Anchor chain» — byjoshberry; «A car, jeep… drive over a river» — YleArkisto (Yle Archive).");
            L("CC BY 3.0: «Car_ReverseWhine_1» — jessepash.");
            H("ШРИФТ");
            L("PT Sans / PT Sans Narrow — ParaType, SIL Open Font License 1.1");
            H("СПАСИБО");
            L("Всем, кто хоть раз застревал в грязи по самые оси и всё равно доехал.");
        }

        public override void Show()
        {
            base.Show();
            y = 1080f;
        }

        public override void Tick()
        {
            y -= Time.unscaledDeltaTime * 55f;
            if (y < -1900f) y = 1080f;
            scroll.style.top = y;
            if (GameInput.Down(GameInput.Back) || GameInput.Down(GameInput.Confirm)) ui.Pop();
        }
    }

    // ==================================================================== dialog

    public class DialogScreen : UIScreen
    {
        Label title, body;
        MenuList menu;
        Action no;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "dim");
            var d = K.Div(root, "dialog");
            title = K.Text(d, "", "h1");
            body = K.Text(d, "", "body");
            body.style.marginTop = 10;
            body.style.marginBottom = 20;
            menu = new MenuList(K.Div(d, "menu", "menu-small"));
        }

        public void Open(string t, string b, string yesText, Action yes, string noText, Action no)
        {
            title.text = t.ToUpperInvariant();
            body.text = b;
            this.no = no;
            menu.Clear();
            menu.Add(yesText.ToUpperInvariant(), yes);
            menu.Add(noText.ToUpperInvariant(), no);
            menu.Focus(0);
        }

        public override void Tick()
        {
            menu.Tick();
            if (GameInput.Down(GameInput.Back)) no?.Invoke();
        }
    }

    // ==================================================================== ending

    public class EndingScreen : UIScreen
    {
        Label stats;
        MenuList menu;

        public override void Build(UIRoot u, VisualElement parent)
        {
            base.Build(u, parent);
            K.Div(root, "dim");
            var c = K.Div(root, "layer");
            c.style.alignItems = Align.Center;
            c.style.justifyContent = Justify.Center;
            K.Text(c, "РЕГИОН ПРОЙДЕН", "ending-title");
            K.Text(c, "Кедровый Ручей снова на связи: мост стоит, свет горит, лесопилка работает.", "body").style.marginBottom = 20;
            stats = K.Text(c, "", "h2");
            stats.style.marginBottom = 40;
            stats.style.unityTextAlign = TextAnchor.MiddleCenter;
            var m = K.Div(c, "menu", "menu-small");
            menu = new MenuList(m);
            menu.Add("ПРОДОЛЖИТЬ ИССЛЕДОВАНИЕ", () => ui.Pop());
            menu.Add("ГЛАВНОЕ МЕНЮ", () => { ui.Pop(); ui.QuitToTitle(); });
        }

        public override void Show()
        {
            base.Show();
            var gm = GameManager.Instance;
            var t = TimeSpan.FromSeconds(gm.data.playTime);
            stats.text = $"Контрактов и заданий: {gm.contracts.CompletedCount}   ·   Уровень {gm.Rank}   ·   {K.Money(gm.Money)}   ·   {(int)t.TotalHours} ч {t.Minutes:00} мин";
            menu.Focus(0);
        }

        public override void Tick() => menu.Tick();
    }
}
