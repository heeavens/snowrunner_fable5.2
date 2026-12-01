using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Cuts the Freesound field recordings into game assets: seamless loops taken from the steadiest
    /// part of a recording (lowest loudness variance), and one-shots found by transient detection.
    /// Output: Assets/Game/Resources/Audio/*.wav (mono, 16-bit).
    /// </summary>
    public static class AudioPrep
    {
        const string Src = "Assets/Game/Audio/Source";
        const string Dst = "Assets/Game/Resources/Audio";

        enum Pick { Steady, Loud, Onset, Tail, Whole }

        [MenuItem("Offroad/5. Prepare Audio")]
        public static void Run()
        {
            Directory.CreateDirectory(Dst);
            // loops: name, source, length (s), pick, search range (fraction of file), crossfade (s)
            Loop("eng_pickup_idle", "v8_idle_f150", 6f, Pick.Steady, 0.3f, 0.95f);
            Loop("eng_pickup_load", "v8_drive_ram", 5f, Pick.Loud, 0.35f, 1f);
            Loop("eng_medium_idle", "diesel_med_idle_dually", 6f, Pick.Steady, 0.05f, 0.95f);
            Loop("eng_medium_load", "diesel_drive_enginebay", 6f, Pick.Loud, 0.2f, 0.95f);
            Loop("eng_heavy_idle", "diesel_semi_idle_deep", 7f, Pick.Steady, 0.05f, 0.95f);
            Loop("eng_heavy_load", "diesel_heavy_climb", 6f, Pick.Loud, 0f, 0.75f);
            Loop("mud_spin", "mud_car_stuck_spin", 5f, Pick.Loud, 0.1f, 0.95f);
            Loop("mud_squelch", "mud_walk_thick", 6f, Pick.Steady, 0.1f, 0.9f);
            Loop("water_wade", "water_wading", 5f, Pick.Steady, 0.05f, 0.95f);
            Loop("water_ford", "water_jeep_river_ford", 6f, Pick.Loud, 0.1f, 0.9f);
            Loop("gravel_roll", "gravel_tire_roll", 6f, Pick.Steady, 0.1f, 0.9f);
            Loop("rattle", "truck_rattle", 5f, Pick.Steady, 0.05f, 0.95f);
            Loop("winch_motor", "winch_actuator_load", 4f, Pick.Steady, 0.1f, 0.9f);
            Loop("winch_chain", "winch_anchor_chain", 5f, Pick.Steady, 0.1f, 0.9f);
            Loop("rope_creak", "rope_mooring_creak", 7f, Pick.Steady, 0.1f, 0.9f);
            Loop("reverse_whine", "reverse_whine", 3f, Pick.Steady, 0.1f, 0.9f);
            Loop("amb_forest", "amb_forest_birds", 40f, Pick.Steady, 0.05f, 0.95f, 2f);
            Loop("amb_wind", "amb_wind_trees", 30f, Pick.Steady, 0.05f, 0.95f, 2f);
            Loop("amb_stream", "amb_stream", 20f, Pick.Steady, 0.05f, 0.95f, 1.5f);
            Loop("amb_rain", "amb_rain_loop", 20f, Pick.Steady, 0.05f, 0.95f, 1.5f);

            // one-shots
            Shot("start_diesel", "diesel_semi_start_idle", Pick.Onset, 4.2f);
            Shot("start_v8", "v8_idle_f150", Pick.Onset, 3.2f);
            Shot("stop_diesel", "diesel_shutoff", Pick.Tail, 3.5f);
            Shot("airbrake", "airbrake_loud", Pick.Onset, 2.8f);
            Shot("horn_air", "horn_air", Pick.Onset, 1.6f);
            Shot("splash", "water_car_splash", Pick.Loud, 2.2f);
            Shot("crash", "impact_crash", Pick.Whole, 4f);
            Shot("ui_click", "ui_switch_click", Pick.Whole, 0.4f);
            Peaks("clunk", "gear_stick_clunks", 4, 0.32f, 0.45f);
            Peaks("impact", "impact_metal_body", 5, 0.6f, 0.5f);
            Peaks("plank", "cargo_wood_planks", 3, 0.8f, 0.7f);
            Peaks("metal", "cargo_metal_sheet", 4, 0.9f, 0.9f);
            Peaks("honk", "horn_pickup", 2, 0.7f, 0.9f);
            Peaks("tick", "ui_toggle_clicks", 3, 0.12f, 0.25f);
            Peaks("creak", "suspension_creak", 4, 0.7f, 0.9f);
            AssetDatabase.Refresh();
            foreach (var f in Directory.GetFiles(Dst, "*.wav"))
            {
                var imp = (AudioImporter)AssetImporter.GetAtPath(f.Replace('\\', '/'));
                if (imp == null) continue;
                var s = imp.defaultSampleSettings;
                bool longLoop = Path.GetFileName(f).StartsWith("amb_");
                s.loadType = longLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.75f;
                imp.defaultSampleSettings = s;
                imp.forceToMono = true;
                imp.loadInBackground = longLoop;
                imp.SaveAndReimport();
            }
            Debug.Log("[Offroad] Audio prepared.");
        }

        // ---------------------------------------------------------------- reading

        static float[] Mono(string name, out int rate)
        {
            string p = $"{Src}/{name}.ogg";
            var imp = (AudioImporter)AssetImporter.GetAtPath(p);
            var s = imp.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            rate = clip.frequency;
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            if (clip.channels == 1) return data;
            var mono = new float[clip.samples];
            for (int i = 0; i < clip.samples; i++)
            {
                float a = 0f;
                for (int c = 0; c < clip.channels; c++) a += data[i * clip.channels + c];
                mono[i] = a / clip.channels;
            }
            return mono;
        }

        static float[] Rms(float[] s, int frame)
        {
            int n = s.Length / frame;
            var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                double acc = 0;
                for (int k = 0; k < frame; k++) { float v = s[i * frame + k]; acc += v * v; }
                r[i] = (float)Math.Sqrt(acc / frame);
            }
            return r;
        }

        static int FindWindow(float[] rms, int win, int from, int to, Pick pick)
        {
            int best = from;
            float bestScore = float.MaxValue;
            float maxMean = 0f;
            for (int i = from; i + win <= to; i++)
            {
                float m = 0f;
                for (int k = 0; k < win; k++) m += rms[i + k];
                maxMean = Mathf.Max(maxMean, m / win);
            }
            for (int i = from; i + win <= to; i++)
            {
                float m = 0f, v = 0f;
                for (int k = 0; k < win; k++) m += rms[i + k];
                m /= win;
                for (int k = 0; k < win; k++) v += (rms[i + k] - m) * (rms[i + k] - m);
                float cv = Mathf.Sqrt(v / win) / Mathf.Max(1e-5f, m);
                float score = pick == Pick.Loud ? cv - 2.5f * (m / Mathf.Max(1e-5f, maxMean)) : cv + (m < maxMean * 0.35f ? 1f : 0f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        // ---------------------------------------------------------------- writers

        static void Loop(string outName, string src, float seconds, Pick pick, float f0, float f1, float xfade = 0.4f)
        {
            if (!File.Exists($"{Src}/{src}.ogg")) { Debug.LogWarning("missing " + src); return; }
            var s = Mono(src, out int rate);
            int frame = rate / 20;
            var rms = Rms(s, frame);
            float total = s.Length / (float)rate;
            seconds = Mathf.Min(seconds, total * (f1 - f0) - xfade - 0.1f);
            int win = Mathf.CeilToInt((seconds + xfade) * 20f);
            int start = FindWindow(rms, win, Mathf.FloorToInt(rms.Length * f0), Mathf.FloorToInt(rms.Length * f1), pick) * frame;
            int W = Mathf.FloorToInt(seconds * rate), X = Mathf.FloorToInt(xfade * rate);
            if (start + W + X > s.Length) start = Mathf.Max(0, s.Length - W - X);
            var o = new float[W];
            for (int i = 0; i < W; i++) o[i] = s[start + i];
            for (int i = 0; i < X; i++)
            {
                float t = i / (float)X;
                o[i] = s[start + i] * Mathf.Sqrt(t) + s[start + W + i] * Mathf.Sqrt(1f - t);
            }
            Normalize(o, pick == Pick.Loud ? 0.85f : 0.7f);
            WriteWav($"{Dst}/{outName}.wav", o, rate);
        }

        static void Shot(string outName, string src, Pick pick, float seconds)
        {
            if (!File.Exists($"{Src}/{src}.ogg")) { Debug.LogWarning("missing " + src); return; }
            var s = Mono(src, out int rate);
            int frame = rate / 50;
            var rms = Rms(s, frame);
            float max = 0f;
            foreach (var r in rms) max = Mathf.Max(max, r);
            int len = Mathf.Min(s.Length, Mathf.FloorToInt(seconds * rate));
            int start = 0;
            switch (pick)
            {
                case Pick.Onset:
                    for (int i = 0; i < rms.Length; i++) if (rms[i] > max * 0.12f) { start = Mathf.Max(0, i * frame - rate / 50); break; }
                    break;
                case Pick.Tail: start = Mathf.Max(0, s.Length - len); break;
                case Pick.Loud:
                {
                    int win = Mathf.Max(1, len / frame), bi = 0;
                    float best = 0f;
                    for (int i = 0; i + win <= rms.Length; i++)
                    {
                        float m = 0f;
                        for (int k = 0; k < win; k++) m += rms[i + k];
                        if (m > best) { best = m; bi = i; }
                    }
                    start = bi * frame;
                    break;
                }
            }
            len = Mathf.Min(len, s.Length - start);
            var o = new float[len];
            Array.Copy(s, start, o, 0, len);
            Envelope(o, rate, 0.004f, Mathf.Min(0.4f, seconds * 0.25f));
            Normalize(o, 0.9f);
            WriteWav($"{Dst}/{outName}.wav", o, rate);
        }

        static void Peaks(string prefix, string src, int count, float seconds, float minGap)
        {
            if (!File.Exists($"{Src}/{src}.ogg")) { Debug.LogWarning("missing " + src); return; }
            var s = Mono(src, out int rate);
            int frame = rate / 200;
            var rms = Rms(s, frame);
            var picked = new List<int>();
            var order = new List<int>();
            for (int i = 1; i < rms.Length - 1; i++)
                if (rms[i] >= rms[i - 1] && rms[i] >= rms[i + 1]) order.Add(i);
            order.Sort((a, b) => rms[b].CompareTo(rms[a]));
            int gap = Mathf.FloorToInt(minGap * 200f);
            foreach (var p in order)
            {
                if (picked.Count >= count) break;
                bool ok = true;
                foreach (var q in picked) if (Mathf.Abs(q - p) < gap) { ok = false; break; }
                if (ok) picked.Add(p);
            }
            for (int n = 0; n < picked.Count; n++)
            {
                int start = Mathf.Max(0, picked[n] * frame - rate / 40);
                int len = Mathf.Min(Mathf.FloorToInt(seconds * rate), s.Length - start);
                var o = new float[len];
                Array.Copy(s, start, o, 0, len);
                Envelope(o, rate, 0.003f, seconds * 0.5f);
                Normalize(o, 0.9f);
                WriteWav($"{Dst}/{prefix}{n + 1}.wav", o, rate);
            }
        }

        static void Envelope(float[] o, int rate, float fadeIn, float fadeOut)
        {
            int a = Mathf.Max(1, Mathf.FloorToInt(fadeIn * rate)), b = Mathf.Max(1, Mathf.FloorToInt(fadeOut * rate));
            for (int i = 0; i < a && i < o.Length; i++) o[i] *= i / (float)a;
            for (int i = 0; i < b && i < o.Length; i++) o[o.Length - 1 - i] *= i / (float)b;
        }

        static void Normalize(float[] o, float peak)
        {
            float m = 0f;
            foreach (var v in o) m = Mathf.Max(m, Mathf.Abs(v));
            if (m < 1e-5f) return;
            float g = peak / m;
            for (int i = 0; i < o.Length; i++) o[i] *= g;
        }

        static void WriteWav(string path, float[] s, int rate)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = s.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + bytes);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(rate);
                w.Write(rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(bytes);
                foreach (var v in s) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
            }
        }
    }
}
