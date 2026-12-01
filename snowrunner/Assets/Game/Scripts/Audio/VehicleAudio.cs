using Offroad.Gameplay;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// Engine (idle + load layers crossfaded by rpm and load, pitch-shifted), drivetrain one-shots and
    /// terrain layers (mud spin, wading, gravel, rattle) for one truck.
    /// </summary>
    public class VehicleAudio : MonoBehaviour
    {
        Truck truck;
        Winch winch;
        AudioSource idle, load, mud, squelch, wade, ford, gravel, rattle, whine, winchMotor, rope;
        string profile;
        bool wasOn;
        float lastSpeed, brakeTimer, splashCooldown, impactCooldown;
        float wasInWater;

        AudioManager M => AudioManager.Instance;

        void Start()
        {
            truck = GetComponent<Truck>();
            winch = GetComponent<Winch>();
            profile = truck.specId == TruckCatalog.Pickup ? "pickup" : truck.specId == TruckCatalog.Medium ? "medium" : "heavy";
            idle = Loop("eng_" + profile + "_idle", 2f, 60f, 1.2f);
            load = Loop("eng_" + profile + "_load", 2f, 70f, 1.2f);
            mud = Loop("mud_spin", 2f, 40f);
            squelch = Loop("mud_squelch", 2f, 30f);
            wade = Loop("water_wade", 2f, 35f);
            ford = Loop("water_ford", 2f, 45f);
            gravel = Loop("gravel_roll", 2f, 30f);
            rattle = Loop("rattle", 2f, 25f);
            whine = Loop("reverse_whine", 2f, 25f);
            winchMotor = Loop("winch_" + (profile == "pickup" ? "motor" : "chain"), 2f, 40f);
            rope = Loop("rope_creak", 2f, 25f);
            truck.OnShift += _ => Shot(M.Random("clunk", 4), profile == "pickup" ? 0.25f : 0.55f, Random.Range(0.85f, 1.0f));
            truck.OnImpact += (v, p) =>
            {
                if (impactCooldown > 0f) return;
                impactCooldown = 0.25f;
                M.At(v > 9f ? M.Clip("crash") : M.Random("impact", 5), p, Mathf.Clamp01(v / 10f), Random.Range(0.85f, 1.05f));
            };
            wasOn = truck.engineOn;
        }

        AudioSource Loop(string clip, float min, float max, float doppler = 0f)
        {
            var c = M ? M.Clip(clip) : null;
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = c;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.minDistance = min * 3f;
            s.maxDistance = max * 2.2f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.dopplerLevel = doppler * 0.3f;
            s.volume = 0f;
            s.time = c ? Random.Range(0f, c.length * 0.9f) : 0f;
            if (c) s.Play();
            return s;
        }

        void Shot(AudioClip c, float vol, float pitch = 1f)
        {
            if (M && c) M.At(c, transform.position + Vector3.up, vol, pitch, 80f);
        }

        void Update()
        {
            if (!truck || !M) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            impactCooldown -= dt;
            splashCooldown -= dt;
            float sfx = AudioManager.Sfx;
            bool active = GameManager.Instance && GameManager.Instance.Active == truck;
            float blend = active ? 0.75f : 1f;   // the driven truck sits slightly "closer"
            foreach (var s in new[] { idle, load, mud, wade, gravel, rattle }) s.spatialBlend = blend;

            // engine start / stop
            if (truck.engineOn && !wasOn) Shot(M.Clip(profile == "pickup" ? "start_v8" : "start_diesel"), 0.9f);
            if (!truck.engineOn && wasOn) Shot(M.Clip("stop_diesel"), profile == "pickup" ? 0.35f : 0.8f, profile == "pickup" ? 1.4f : 1f);
            wasOn = truck.engineOn;

            float rpmN = truck.engineOn ? Mathf.InverseLerp(truck.spec.idleRpm, truck.spec.redline, truck.rpm) : 0f;
            float on = truck.engineOn ? 1f : 0f;
            float loadMix = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(truck.engineLoad * 0.85f + rpmN * 0.55f - 0.12f));
            float baseVol = (profile == "pickup" ? 0.55f : 0.8f) * sfx;
            idle.volume = Mathf.Lerp(idle.volume, on * baseVol * (1f - loadMix * 0.85f), dt * 8f);
            load.volume = Mathf.Lerp(load.volume, on * baseVol * (0.15f + loadMix) * 0.95f, dt * 8f);
            idle.pitch = Mathf.Lerp(0.92f, profile == "pickup" ? 2.2f : 1.75f, rpmN);
            load.pitch = Mathf.Lerp(profile == "pickup" ? 0.7f : 0.78f, profile == "pickup" ? 1.45f : 1.32f, rpmN);

            // terrain layers
            float spin = 0f, softRoll = 0f, water = 0f, hardRoll = 0f, susp = 0f;
            foreach (var w in truck.wheels)
            {
                if (!w.grounded) continue;
                float v = Mathf.Abs(w.vLong);
                if (w.soft != SoftType.None)
                {
                    spin = Mathf.Max(spin, Mathf.Clamp01((Mathf.Abs(w.slip) - 1f) / 6f));
                    softRoll = Mathf.Max(softRoll, Mathf.Clamp01(v / 6f) * Mathf.Clamp01(w.softDepth / 0.2f));
                }
                else if (w.surface != SurfaceType.Asphalt && w.surface != SurfaceType.Concrete)
                    hardRoll = Mathf.Max(hardRoll, Mathf.Clamp01(v / 14f));
                if (w.waterDepth > 0.08f) water = Mathf.Max(water, Mathf.Clamp01(v / 4f) * Mathf.Clamp01(w.waterDepth / 0.6f));
                susp += Mathf.Abs(w.compression - w.lastCompression) / Mathf.Max(0.001f, Time.fixedDeltaTime);
            }
            susp /= Mathf.Max(1, truck.wheels.Count);
            Fade(mud, spin * 0.75f * sfx, 0.85f + spin * 0.3f, dt);
            Fade(squelch, softRoll * 0.55f * sfx, 0.9f + softRoll * 0.2f, dt);
            Fade(wade, water * 0.7f * sfx, 0.9f + water * 0.2f, dt);
            Fade(ford, Mathf.Clamp01(water * 1.4f - 0.5f) * 0.8f * sfx, 1f, dt);
            Fade(gravel, hardRoll * 0.45f * sfx, 0.85f + hardRoll * 0.3f, dt);
            Fade(rattle, Mathf.Clamp01(susp * 0.9f + Mathf.Abs(truck.speed) / 40f) * 0.35f * sfx, 1f, dt);
            bool reversing = truck.reversing && Mathf.Abs(truck.speed) > 0.5f && profile != "pickup";
            Fade(whine, reversing ? 0.35f * sfx : 0f, 0.8f + Mathf.Abs(truck.speed) * 0.08f, dt);

            // winch
            bool reel = winch && winch.Reeling;
            float tension = winch && winch.state == Winch.State.Attached ? Mathf.Clamp01(winch.tension / truck.WinchForce) : 0f;
            Fade(winchMotor, reel ? 0.7f * sfx : 0f, 0.85f + (1f - tension) * 0.3f, dt * 2f);
            Fade(rope, tension > 0.25f ? tension * 0.6f * sfx : 0f, 0.9f + tension * 0.2f, dt);

            // splash on entering water at speed
            if (water > 0.3f && wasInWater < 0.1f && Mathf.Abs(truck.speed) > 3f && splashCooldown <= 0f)
            {
                splashCooldown = 1.5f;
                Shot(M.Clip("splash"), Mathf.Clamp01(Mathf.Abs(truck.speed) / 8f));
            }
            wasInWater = water;

            // air brakes after a stop (diesel trucks)
            if (profile != "pickup")
            {
                if (truck.brakeInput > 0.3f || truck.handbrake) brakeTimer += dt; else brakeTimer = 0f;
                if (lastSpeed > 3f && Mathf.Abs(truck.speed) < 0.3f && brakeTimer > 0.3f) Shot(M.Clip("airbrake"), 0.5f, Random.Range(0.95f, 1.05f));
            }
            if (Mathf.Abs(truck.speed) > 3f || Mathf.Abs(truck.speed) < 0.3f) lastSpeed = Mathf.Abs(truck.speed);
        }

        static void Fade(AudioSource s, float vol, float pitch, float dt)
        {
            if (!s) return;
            s.volume = Mathf.Lerp(s.volume, vol, Mathf.Clamp01(dt * 6f));
            s.pitch = Mathf.Lerp(s.pitch, pitch, Mathf.Clamp01(dt * 4f));
        }
    }
}
