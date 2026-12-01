using System.Collections.Generic;
using Offroad.Gameplay;
using Offroad.UI;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// Static gain layer (master / music+UI / sfx / ambient), ambience beds, UI and gameplay one-shots,
    /// and per-vehicle audio attachment.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }
        public static float Master = 0.9f, Music = 0.6f, Sfx = 0.9f, Ambient = 0.8f;

        AudioSource ui, forest, wind, stream, rain;
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        float scan;

        public static void ApplyVolumes(SettingsData s)
        {
            Master = s.master;
            Music = s.music;
            Sfx = s.sfx;
            Ambient = s.ambient;
            AudioListener.volume = Master;
        }

        public AudioClip Clip(string name)
        {
            if (!cache.TryGetValue(name, out var c))
            {
                c = Resources.Load<AudioClip>("Audio/" + name);
                cache[name] = c;
            }
            return c;
        }

        public AudioClip Random(string prefix, int count) => Clip(prefix + UnityEngine.Random.Range(1, count + 1));

        void Awake()
        {
            Instance = this;
            ui = Src("UI", false);
            ui.ignoreListenerPause = true;
            forest = Loop("Forest", "amb_forest");
            wind = Loop("Wind", "amb_wind");
            stream = Loop("Stream", "amb_stream");
            stream.spatialBlend = 1f;
            stream.minDistance = 8f;
            stream.maxDistance = 90f;
            stream.rolloffMode = AudioRolloffMode.Linear;
            rain = Loop("Rain", "amb_rain");
            rain.volume = 0f;
        }

        AudioSource Src(string n, bool loop)
        {
            var go = new GameObject("Audio_" + n);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            return s;
        }

        AudioSource Loop(string n, string clip)
        {
            var s = Src(n, true);
            s.clip = Clip(clip);
            s.ignoreListenerPause = true;
            if (s.clip) s.Play();
            return s;
        }

        void OnEnable()
        {
            UIRoot.OnClick += UiClick;
            UIRoot.OnHover += UiHover;
            UIRoot.OnConfirmSound += UiNotify;
            PlayerController.Loaded += Cargo;
            PlayerController.Unloaded += Cargo;
            PlayerController.Refuelled += UiNotify;
            PlayerController.Repaired += Repaired;
            PlayerController.Horn += Horn;
            TrailerHitch.OnCoupled += Hitch;
            TrailerHitch.OnUncoupled += Hitch;
            Winch.OnAttached += WinchClank;
            Winch.OnDetached += WinchClank;
            Winch.OnSnap += WinchSnap;
        }

        void OnDisable()
        {
            UIRoot.OnClick -= UiClick;
            UIRoot.OnHover -= UiHover;
            UIRoot.OnConfirmSound -= UiNotify;
            PlayerController.Loaded -= Cargo;
            PlayerController.Unloaded -= Cargo;
            PlayerController.Refuelled -= UiNotify;
            PlayerController.Repaired -= Repaired;
            PlayerController.Horn -= Horn;
            TrailerHitch.OnCoupled -= Hitch;
            TrailerHitch.OnUncoupled -= Hitch;
            Winch.OnAttached -= WinchClank;
            Winch.OnDetached -= WinchClank;
            Winch.OnSnap -= WinchSnap;
        }

        void UiClick() => ui.PlayOneShot(Clip("ui_click"), 0.55f * Music);
        void UiHover() => ui.PlayOneShot(Random("tick", 3), 0.18f * Music);
        void UiNotify() => ui.PlayOneShot(Random("tick", 3), 0.4f * Music);

        public void At(AudioClip c, Vector3 p, float vol, float pitch = 1f, float maxDist = 60f)
        {
            if (!c) return;
            var go = new GameObject("OneShot");
            go.transform.position = p;
            var s = go.AddComponent<AudioSource>();
            s.clip = c;
            s.volume = vol * Sfx;
            s.pitch = pitch;
            s.spatialBlend = 1f;
            s.minDistance = 4f;
            s.maxDistance = maxDist;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.Play();
            Destroy(go, c.length / Mathf.Max(0.1f, pitch) + 0.2f);
        }

        Vector3 ActivePos => GameManager.Instance && GameManager.Instance.Active ? GameManager.Instance.Active.transform.position : Camera.main ? Camera.main.transform.position : Vector3.zero;

        void Cargo() => At(UnityEngine.Random.value < 0.5f ? Random("plank", 3) : Random("metal", 4), ActivePos + Vector3.up, 0.8f, UnityEngine.Random.Range(0.9f, 1.05f));
        void Repaired() { At(Random("metal", 4), ActivePos, 0.5f, 1.1f); UiNotify(); }
        void Hitch(Truck t, Trailer tr) => At(Random("clunk", 4), t.hitchPoint ? t.hitchPoint.position : t.transform.position, 1f, 0.7f);
        void WinchClank(Winch w) => At(Random("metal", 4), w.transform.position + w.transform.forward * 3f, 0.55f, 1.3f);
        void WinchSnap(Winch w) => At(Random("impact", 5), w.transform.position, 1f, 0.8f);

        void Horn()
        {
            var t = GameManager.Instance ? GameManager.Instance.Active : null;
            if (!t) return;
            bool pickup = t.specId == TruckCatalog.Pickup;
            At(pickup ? Random("honk", 2) : Clip("horn_air"), t.transform.position + t.transform.forward * 2f, 1f, 1f, 200f);
        }

        void Update()
        {
            var gm = GameManager.Instance;
            bool paused = gm && (gm.State == GameState.Paused || gm.State == GameState.Menu);
            AudioListener.pause = paused;
            float amb = Ambient * (paused ? 0.5f : 1f);
            var cam = Camera.main ? Camera.main.transform : null;
            float height = cam ? cam.position.y : 30f;
            float snowy = Mathf.InverseLerp(90f, 120f, height);
            forest.volume = Mathf.Lerp(forest.volume, amb * 0.42f * (1f - snowy * 0.8f), Time.unscaledDeltaTime);
            wind.volume = Mathf.Lerp(wind.volume, amb * (0.22f + snowy * 0.4f), Time.unscaledDeltaTime);
            rain.volume = 0f;

            scan -= Time.unscaledDeltaTime;
            if (scan <= 0f)
            {
                scan = 0.5f;
                if (cam) PlaceStream(cam.position);
                if (gm)
                {
                    foreach (var t in gm.trucks)
                        if (t && !t.GetComponent<VehicleAudio>()) t.gameObject.AddComponent<VehicleAudio>();
                }
            }
            stream.volume = amb * 0.8f;
        }

        void PlaceStream(Vector3 p)
        {
            // nearest water within 120 m, sampled on a ring pattern
            var t = Terrain.activeTerrain;
            if (!t || !WaterSystem.Level(p, out float lv, out _)) { stream.volume = 0f; return; }
            Vector3 best = p + Vector3.down * 1000f;
            float bd = float.MaxValue;
            for (float r = 10f; r <= 120f; r += 22f)
                for (int k = 0; k < 16; k++)
                {
                    float a = k / 16f * Mathf.PI * 2f;
                    Vector3 q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                    if (t.SampleHeight(q) + t.transform.position.y < lv - 0.3f && r < bd) { bd = r; best = new Vector3(q.x, lv, q.z); }
                }
            stream.transform.position = best;
        }
    }
}
