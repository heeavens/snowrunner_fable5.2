using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Offroad.Gameplay;
using Offroad.UI;
using Offroad.Vehicles;
using UnityEngine;

namespace Offroad
{
    /// <summary>
    /// Player-build benchmark, enabled with the -benchmark command-line flag (optional -benchOut dir).
    /// Plays a throwaway session without touching the save or settings files: drives scripted scenes,
    /// records frame-time statistics, screenshots and logged errors, writes bench_report.txt and quits.
    /// </summary>
    public class Benchmark : MonoBehaviour
    {
        string outDir;
        readonly StringBuilder report = new StringBuilder();
        readonly List<string> errors = new List<string>();
        int errorCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeScene()
        {
            if (!HasArg("-benchmark")) return;
            SaveSystem.ReadOnly = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AfterScene()
        {
            if (!HasArg("-benchmark")) return;
            // settings were loaded in GameManager.Awake; override them before UIRoot applies them
            var gm = GameManager.Instance;
            if (gm != null)
            {
                gm.settings.fullscreen = false;
                gm.settings.resWidth = 1920;
                gm.settings.resHeight = 1080;
                gm.settings.vsync = false;
            }
            var go = new GameObject("Benchmark");
            DontDestroyOnLoad(go);
            go.AddComponent<Benchmark>();
        }

        static bool HasArg(string a) => Environment.GetCommandLineArgs().Contains(a);

        static string ArgValue(string a)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, a);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        void OnEnable() => Application.logMessageReceivedThreaded += OnLog;
        void OnDisable() => Application.logMessageReceivedThreaded -= OnLog;

        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            lock (errors)
            {
                errorCount++;
                string line = $"{type}: {msg} | {stack?.Split('\n').FirstOrDefault()}";
                if (errors.Count < 12 && !errors.Contains(line)) errors.Add(line);
            }
        }

        IEnumerator Start()
        {
            outDir = ArgValue("-benchOut") ?? Application.persistentDataPath;
            Directory.CreateDirectory(outDir);
            // scripted run: keystrokes that land in the window must not open menus or steer
            UnityEngine.InputSystem.InputSystem.DisableAllEnabledActions();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            UIRoot ui = null;
            while ((ui = FindFirstObjectByType<UIRoot>()) == null || GameManager.Instance == null || GameManager.Instance.State != GameState.Title)
                yield return null;
            yield return new WaitForSecondsRealtime(2f);

            report.AppendLine($"Benchmark {DateTime.Now:yyyy-MM-dd HH:mm}");
            report.AppendLine($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), CPU: {SystemInfo.processorType} x{SystemInfo.processorCount}, RAM {SystemInfo.systemMemorySize} MB");
            report.AppendLine($"Backbuffer: {Screen.width}x{Screen.height}, quality level {GameManager.Instance.settings.quality}, vsync off");
            report.AppendLine("scene        avg fps   1% low   median ms   worst ms   >33ms frames   gc0");

            yield return Phase("title", 6f, 3f, null);

            ui.StartGame(false);
            while (GameManager.Instance.State != GameState.Playing) yield return null;
            yield return new WaitForSecondsRealtime(2f);
            var gm = GameManager.Instance;
            Truck bison = gm.trucks.FirstOrDefault(t => t && t.specId == TruckCatalog.Pickup);
            Truck atlant = gm.trucks.FirstOrDefault(t => t && t.specId == TruckCatalog.Medium);

            yield return Phase("town", 8f, 4f, () => Drive(bison, null, 0f, 0f, 0f, false, false));
            yield return Phase("swamp", 16f, 7f, () => Drive(bison, new Vector3(498f, 0f, 543f), 39f, 0.8f, 0.1f, true, true));
            yield return Phase("tow", 14f, 6f, () =>
            {
                Park(bison);
                Drive(atlant, new Vector3(1374.33f, 0f, 244f), -90f, 0f, 0f, true, false);
                var hitch = atlant.GetComponent<TrailerHitch>();
                if (hitch && !hitch.attached) hitch.Toggle();
                atlant.throttleInput = 0.7f;
            });
            yield return Phase("forest", 14f, 6f, () =>
            {
                Park(atlant);
                Drive(bison, new Vector3(1110f, 0f, 970f), Yaw(1110, 970, 1170, 1060), 0.6f, 0f, true, false);
            });
            yield return Phase("ridge", 14f, 6f, () => Drive(bison, new Vector3(900f, 0f, 1222f), Yaw(900, 1222, 862, 1300), 0.6f, 0f, true, true));
            yield return Phase("map", 4f, 2f, () =>
            {
                Park(bison);
                gm.SetState(GameState.Menu);
                ui.Push(ui.map);
            });

            // resolution switching through the same path the settings menu uses
            ui.Pop();
            var st = gm.settings;
            report.AppendLine();
            foreach (var size in new[] { (1280, 720), (1920, 1080) })
            {
                st.resWidth = size.Item1;
                st.resHeight = size.Item2;
                SettingsApplier.Apply(st);
                yield return new WaitForSecondsRealtime(1.5f);
                report.AppendLine($"Resolution {size.Item1}x{size.Item2} windowed -> backbuffer {Screen.width}x{Screen.height}, offered: {string.Join(", ", SettingsApplier.Resolutions().Select(r => $"{r.w}x{r.h}"))}");
            }
            gm.SetState(GameState.Menu);
            ui.Push(ui.settings);
            yield return new WaitForSecondsRealtime(1f);
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "bench_settings.png"));
            yield return new WaitForSecondsRealtime(0.5f);

            report.AppendLine();
            report.AppendLine($"Logged errors/exceptions: {errorCount}");
            lock (errors) foreach (var e in errors) report.AppendLine("  " + e);
            string text = report.ToString();
            File.WriteAllText(Path.Combine(outDir, "bench_report.txt"), text);
            Debug.Log("[bench]\n" + text);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        static float Yaw(float x0, float z0, float x1, float z1) => Mathf.Atan2(x1 - x0, z1 - z0) * Mathf.Rad2Deg;

        static void Park(Truck t)
        {
            if (!t) return;
            t.throttleInput = 0f;
            t.steerInput = 0f;
            t.handbrake = true;
        }

        void Drive(Truck t, Vector3? at, float yaw, float throttle, float steer, bool awd, bool low)
        {
            if (!t) return;
            if (at.HasValue)
            {
                var ter = Terrain.activeTerrain;
                Vector3 p = at.Value;
                p.y = (ter ? ter.SampleHeight(p) + ter.transform.position.y : 0f) + 1.2f;
                t.Teleport(p, Quaternion.Euler(0f, yaw, 0f));
            }
            GameManager.Instance.SetActive(t, true);
            t.externalInput = true;
            t.handbrake = false;
            t.brakePedal = 0f;
            t.awdOn = awd && t.HasAwd;
            t.mode = low && t.HasLow ? GearMode.Low : GearMode.Auto;
            t.throttleInput = throttle;
            t.steerInput = steer;
        }

        IEnumerator Phase(string name, float seconds, float shotAt, Action setup)
        {
            setup?.Invoke();
            yield return new WaitForSecondsRealtime(1f);   // let physics, streaming and the camera settle
            var frames = new List<float>(4096);
            int gc0 = GC.CollectionCount(0);
            float t = 0f;
            bool shot = false;
            while (t < seconds)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                frames.Add(dt);
                t += dt;
                if (!shot && t >= shotAt)
                {
                    shot = true;
                    ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"bench_{name}.png"));
                }
            }
            frames.Sort();
            float sum = frames.Sum();
            float avg = frames.Count / Mathf.Max(sum, 1e-4f);
            float p99 = frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))];
            float med = frames[frames.Count / 2];
            float worst = frames[frames.Count - 1];
            int hitches = frames.Count(f => f > 1f / 30f);
            report.AppendLine($"{name,-10} {avg,9:F1} {1f / p99,8:F1} {med * 1000f,11:F1} {worst * 1000f,10:F1} {hitches,14} {GC.CollectionCount(0) - gc0,5}");
        }
    }
}
