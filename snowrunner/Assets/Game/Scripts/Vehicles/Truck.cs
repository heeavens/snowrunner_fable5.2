using System;
using System.Collections.Generic;
using Offroad.World;
using UnityEngine;

namespace Offroad.Vehicles
{
    public enum GearMode { Reverse, Neutral, Auto, Low, High }

    /// <summary>
    /// Player-driven truck: engine, torque converter, gearbox (A / L / H / R), AWD and diff lock
    /// grouping of wheels, steering, fuel, damage and engine flooding.
    /// </summary>
    public class Truck : VehicleBody
    {
        public string specId;
        [NonSerialized] public TruckConfig config;   // set from the catalogue or the save, never from the prefab
        public Transform winchPoint, hitchPoint, saddlePoint, cargoRoot, cabCamera, exhaust;
        public Light[] headlights;

        [NonSerialized] public TruckSpec spec;

        // controls
        [NonSerialized] public bool controlled;
        [NonSerialized] public float throttleInput, brakePedal, steerInput;
        [NonSerialized] public bool awdOn, diffOn;
        [NonSerialized] public GearMode mode = GearMode.Auto;
        [NonSerialized] public int gear = 1;              // 1-based forward gear for Auto/High
        [NonSerialized] public bool reversing;
        [NonSerialized] public bool engineOn = true;
        [NonSerialized] public bool lightsOn;

        // state
        [NonSerialized] public float rpm, engineLoad, fuel, fuelRate;
        [NonSerialized] public float steerAngle;
        [NonSerialized] public float hpEngine, hpGearbox, hpSuspension, hpTank;
        [NonSerialized] public float shiftTimer;
        [NonSerialized] public bool flooded;
        [NonSerialized] public float stuckTimer;

        float torqueMul = 1f, burnMul = 1f, lowMul = 1f, intake;
        float timeSinceShift;
        float reverseHold;

        public event Action<int> OnShift;
        public event Action OnEngineStall;

        public float MaxEngine => spec.durEngine;
        public float SpeedKmh => Mathf.Abs(speed) * 3.6f;
        public bool HasAwd => spec.awd != DriveFeature.None;
        public bool AwdPermanent => spec.awd == DriveFeature.Permanent;
        public bool HasDiff => spec.diff != DriveFeature.None || (spec.diffUpgrade && config.diffUnlocked);
        public bool HasLow => spec.lowFactor > 0f || config.gearbox > 0;
        public float WinchLength => spec.winchLength + (config.winch > 0 ? 6f : 0f);
        public float WinchForce => spec.winchForce * (config.winch > 0 ? 1.6f : 1f);
        public float IntakeHeight => intake;

        protected override void Awake()
        {
            spec = TruckCatalog.Get(specId);
            if (wheels.Count == 0) BuildWheels();
            base.Awake();
            if (config == null) config = TruckConfig.Default(spec);
            ApplyConfig();
            fuel = spec.fuel;
            hpEngine = spec.durEngine;
            hpGearbox = spec.durGearbox;
            hpSuspension = spec.durSuspension;
            hpTank = spec.durTank;
            rpm = spec.idleRpm;
            OnImpact += HandleImpact;
        }

        /// <summary>Create wheels from the spec; visuals are children named Wheel_{axle}_{L|R}.</summary>
        public void BuildWheels()
        {
            wheels.Clear();
            for (int a = 0; a < spec.axles.Length; a++)
            {
                var ax = spec.axles[a];
                for (int s = -1; s <= 1; s += 2)
                {
                    var w = new Wheel
                    {
                        name = $"Wheel_{a}_{(s < 0 ? "L" : "R")}",
                        axle = a, side = s, steer = ax.steer, drivenRear = ax.drivenRear, awdFront = ax.awdFront,
                        radius = ax.radius, width = ax.width, travel = ax.travel,
                    };
                    w.visual = FindDeep(transform, w.name);
                    wheels.Add(w);
                }
            }
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), n);
                if (r) return r;
            }
            return null;
        }

        /// <summary>Recompute everything that depends on installed upgrades.</summary>
        public void ApplyConfig()
        {
            spec = spec ?? TruckCatalog.Get(specId);
            tyre = config.tyre;
            torqueMul = config.engine == 0 ? 1f : config.engine == 1 ? 1.18f : 1.34f;
            burnMul = config.engine == 0 ? 1f : config.engine == 1 ? 1.05f : 1.12f;
            lowMul = config.gearbox > 0 ? 1.15f : 1f;
            intake = spec.intakeHeight + (config.snorkel ? 0.9f : 0f) + (config.suspension > 0 ? 0.12f : 0f);
            float lift = config.suspension > 0 ? 0.12f : 0f;

            baseMass = spec.mass + TruckCatalog.AddonMass(config.addon);
            baseCom = spec.com + Vector3.up * lift;
            int wheelCount = Mathf.Max(1, wheels.Count);
            float totalMass = baseMass + extraMass;
            foreach (var w in wheels)
            {
                var ax = spec.axles[Mathf.Clamp(w.axle, 0, spec.axles.Length - 1)];
                float travel = ax.travel + (config.suspension > 0 ? 0.06f : 0f);
                w.travel = travel;
                w.mount = new Vector3(w.side * ax.track * 0.5f, ax.radius + travel * 0.62f + lift, ax.z);
                float share = totalMass * 9.81f / wheelCount;
                w.spring = share / (travel * 0.38f) * (config.suspension > 0 ? 0.9f : 1f);
                w.damper = 2f * 0.38f * Mathf.Sqrt(w.spring * share / 9.81f);
                w.radius = ax.radius;
                w.width = ax.width;
                w.mass = ax.dual ? 140f : (ax.radius > 0.5f ? 95f : 45f);
            }
            maxBrakeTorque = spec.brakeTorque;
            ApplyMass();
        }

        public void SetCargoMass(float m)
        {
            extraMass = m;
            ApplyMass();
        }

        // ------------------------------------------------------------------ input

        [NonSerialized] public bool externalInput;   // automated tests / AI drive the pedals directly

        void Update()
        {
            if (!controlled || externalInput) return;
            throttleInput = GameInput.Read(GameInput.Throttle);
            brakePedal = GameInput.Read(GameInput.Brake);
            steerInput = GameInput.Read(GameInput.Steer);
            handbrake = GameInput.Held(GameInput.Handbrake);
            if (GameInput.Down(GameInput.Awd)) ToggleAwd();
            if (GameInput.Down(GameInput.DiffLock)) ToggleDiff();
            if (GameInput.Down(GameInput.LowGear)) ToggleLow();
            if (GameInput.Down(GameInput.HighGear)) ToggleHigh();
            if (GameInput.Down(GameInput.Lights)) SetLights(!lightsOn);
        }

        public string ToggleAwd()
        {
            if (!HasAwd) return "Полный привод недоступен";
            if (AwdPermanent) return "Полный привод постоянный";
            awdOn = !awdOn;
            return null;
        }

        public string ToggleDiff()
        {
            if (!HasDiff) return spec.diffUpgrade ? "Нужна блокировка дифференциала (улучшение)" : "Блокировка недоступна";
            if (spec.diff == DriveFeature.Permanent) return "Блокировка постоянная";
            diffOn = !diffOn;
            return null;
        }

        public string ToggleLow()
        {
            if (!HasLow) return "Нужна КПП с понижающим рядом";
            mode = mode == GearMode.Low ? GearMode.Auto : GearMode.Low;
            reversing = false;
            return null;
        }

        public void ToggleHigh()
        {
            mode = mode == GearMode.High ? GearMode.Auto : GearMode.High;
            if (mode == GearMode.High) gear = spec.gears.Length;
            reversing = false;
        }

        public void SetLights(bool on)
        {
            lightsOn = on;
            if (headlights != null)
                foreach (var l in headlights) if (l) l.enabled = on;
        }

        // ------------------------------------------------------------------ physics

        protected override void PreStep(float dt)
        {
            if (!controlled && !externalInput)
            {
                throttleInput = 0f;
                brakePedal = 0f;
                steerInput = 0f;
                handbrake = true;
            }

            // Steering with speed-sensitive lock and Ackermann geometry.
            float speedFactor = Mathf.Lerp(1f, 0.42f, Mathf.Clamp01(Mathf.Abs(speed) / 22f));
            float target = steerInput * spec.maxSteer * speedFactor;
            steerAngle = Mathf.MoveTowards(steerAngle, target, spec.steerSpeed * dt);
            foreach (var w in wheels)
            {
                if (!w.steer) { w.steerAngle = 0f; continue; }
                float inner = Mathf.Sign(steerAngle) == w.side ? 1.12f : 0.92f;
                w.steerAngle = steerAngle * inner;
            }

            // Pedals: in Auto, holding brake at a standstill engages reverse.
            float throttle = throttleInput, brakeIn = brakePedal;
            if (mode == GearMode.Auto || mode == GearMode.Low || mode == GearMode.High)
            {
                if (!reversing && brakePedal > 0.2f && throttleInput < 0.1f && Mathf.Abs(speed) < 0.6f)
                {
                    reverseHold += dt;
                    if (reverseHold > 0.25f) { reversing = true; reverseHold = 0f; }
                }
                else if (reversing && throttleInput > 0.2f && brakePedal < 0.1f && Mathf.Abs(speed) < 0.6f)
                {
                    reverseHold += dt;
                    if (reverseHold > 0.2f) { reversing = false; reverseHold = 0f; }
                }
                else reverseHold = 0f;
            }
            if (reversing)
            {
                throttle = brakePedal;
                brakeIn = throttleInput;
            }
            currentThrottle = throttle;
            brakeInput = brakeIn;
        }

        float currentThrottle;

        protected override void DriveStep(float dt)
        {
            bool awd = HasAwd && (awdOn || AwdPermanent);
            bool locked = HasDiff && (diffOn || spec.diff == DriveFeature.Permanent);
            awdNow = awd;

            powered.Clear();
            foreach (var w in wheels)
            {
                w.powered = w.drivenRear || (w.awdFront && awd);
                if (w.powered) powered.Add(w);
                w.brake = handbrake ? maxBrakeTorque * 1.4f : maxBrakeTorque * brakeInput;
            }

            float ratio = Ratio();
            float drive = EngineStep(dt, ratio);

            // Unpowered wheels roll freely.
            foreach (var w in wheels)
                if (!w.powered) SolveGroup(Single(w), 0f, dt);

            if (powered.Count == 0) return;
            if (locked)
            {
                SolveGroup(powered, drive, dt);
            }
            else
            {
                // Open differentials with a mild limited-slip bias: equal torque, minus a transfer
                // from the faster wheel of each pair to the slower one (about 3:1 at most), so one
                // wheel in the air doesn't kill all drive, but the diff lock still matters a lot.
                float per = drive / powered.Count;
                foreach (var w in powered) w.driveShare = per;
                foreach (var a in powered)
                foreach (var b in powered)
                {
                    if (a == b || a.axle != b.axle || a.side >= b.side) continue;
                    Bias(a, b, per * 0.5f);
                }
                if (awdNow)
                {
                    // centre coupling between axle groups
                    float fw = 0f, rw = 0f;
                    int fn = 0, rn = 0;
                    foreach (var w in powered)
                    {
                        if (w.awdFront) { fw += w.omega; fn++; }
                        else { rw += w.omega; rn++; }
                    }
                    if (fn > 0 && rn > 0)
                    {
                        float d = rw / rn - fw / fn;
                        float transfer = Mathf.Clamp(d * Mathf.Abs(per) / 5f, -Mathf.Abs(per) * 0.6f, Mathf.Abs(per) * 0.6f) * Mathf.Sign(per);
                        foreach (var w in powered)
                            w.driveShare += w.awdFront ? transfer : -transfer * fn / rn;
                    }
                }
                foreach (var w in powered) SolveGroup(Single(w), w.driveShare, dt);
                // an open differential can't spin one wheel faster than twice the axle's speed
                float mean = 0f;
                foreach (var w in powered) mean += w.omega;
                mean /= powered.Count;
                float lim = Mathf.Abs(mean) * 2f + 3f;
                foreach (var w in powered) w.omega = Mathf.Clamp(w.omega, -lim, lim);
            }
        }

        bool awdNow;

        static void Bias(Wheel a, Wheel b, float maxTransfer)
        {
            float d = a.omega - b.omega;
            float m = Mathf.Abs(maxTransfer);
            float t = Mathf.Clamp(d * m / 6f, -m, m) * Mathf.Sign(maxTransfer == 0 ? 1 : maxTransfer);
            a.driveShare -= t;
            b.driveShare += t;
        }

        readonly List<Wheel> powered = new List<Wheel>(8);

        float Ratio()
        {
            if (shiftTimer > 0f) return 0f;
            if (mode == GearMode.Neutral) return 0f;
            if (reversing) return -spec.reverse * spec.final;
            if (mode == GearMode.Low)
            {
                float low = spec.lowFactor > 0f ? spec.lowFactor : 1.9f;
                return spec.gears[0] * low * lowMul * spec.final;
            }
            return spec.gears[Mathf.Clamp(gear - 1, 0, spec.gears.Length - 1)] * spec.final;
        }

        float EngineStep(float dt, float ratio)
        {
            timeSinceShift += dt;
            if (shiftTimer > 0f) shiftTimer -= dt;

            // Driveline speed seen by the engine: mean of powered wheel speeds.
            float wheelOmega = 0f;
            foreach (var w in powered) wheelOmega += w.omega;
            wheelOmega = powered.Count > 0 ? wheelOmega / powered.Count : 0f;
            float gearRatio = ratio;
            if (Mathf.Abs(gearRatio) < 0.01f && shiftTimer > 0f) gearRatio = LastRatio;
            float shaftRpm = Mathf.Abs(wheelOmega * gearRatio) * 60f / (2f * Mathf.PI);

            bool canRun = engineOn && fuel > 0f && !flooded;
            float thr = canRun ? Mathf.Clamp01(currentThrottle) : 0f;
            // road-speed governor
            float vmax = spec.maxSpeedKmh / 3.6f;
            if (Mathf.Abs(speed) > vmax * 0.92f) thr *= Mathf.Clamp01((vmax - Mathf.Abs(speed)) / (vmax * 0.08f));
            // gentle wheelspin limiter on hard surfaces only; in mud and snow spinning is the game
            float hardSlip = 0f;
            foreach (var w in powered)
                if (w.grounded && w.soft == SoftType.None) hardSlip = Mathf.Max(hardSlip, Mathf.Abs(w.slip));
            if (hardSlip > 2.5f) thr *= Mathf.Clamp(1f - (hardSlip - 2.5f) / 5f, 0.4f, 1f);

            // Torque converter: the engine can rev to stall speed against a stopped driveline.
            float freeRpm = spec.idleRpm + thr * (spec.stallRpm - spec.idleRpm);
            float target;
            if (shiftTimer > 0f)
                target = Mathf.Max(spec.idleRpm, Mathf.Abs(wheelOmega * GearRatio(gear)) * 60f / (2f * Mathf.PI)); // rev-match
            else if (Mathf.Abs(ratio) > 0.01f)
                target = Mathf.Max(freeRpm, shaftRpm);
            else
                target = spec.idleRpm + thr * (spec.redline - spec.idleRpm);
            if (!canRun) target = 0f;
            float rate = target > rpm ? 2200f + spec.redline * 0.8f : 1800f + spec.redline * 0.4f;
            rpm = Mathf.MoveTowards(rpm, Mathf.Min(target, spec.redline * 1.06f), rate * dt);

            float curve = TorqueCurve(rpm);
            float health = hpEngine / Mathf.Max(1f, spec.durEngine);
            float engineTorque = spec.torque * torqueMul * curve * thr * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(health * 1.5f));
            if (rpm > spec.redline) engineTorque = 0f; // governor
            engineLoad = Mathf.Lerp(engineLoad, thr * Mathf.Clamp01(curve), dt * 6f);

            float speedRatio = Mathf.Clamp01(shaftRpm / Mathf.Max(1f, rpm));
            float conv = Mathf.Lerp(spec.converterRatio, 1f, Mathf.SmoothStep(0f, 0.9f, speedRatio));
            float gearboxEff = Mathf.Lerp(0.7f, 0.9f, hpGearbox / Mathf.Max(1f, spec.durGearbox));
            float drive = engineTorque * conv * ratio * gearboxEff;

            // engine braking when off throttle in gear
            if (thr < 0.05f && Mathf.Abs(ratio) > 0.01f && canRun)
            {
                float eb = spec.torque * 0.18f * Mathf.Clamp01(shaftRpm / spec.redline) * Mathf.Abs(ratio);
                drive -= Mathf.Sign(wheelOmega) * eb;
            }

            if (Mathf.Abs(ratio) > 0.01f) LastRatio = ratio;
            AutoShift(dt, shaftRpm, thr);

            // fuel
            float burn = Mathf.Lerp(spec.burnIdle, spec.burnFull, engineLoad * Mathf.Sqrt(Mathf.Clamp01(rpm / spec.redline))) * burnMul;
            bool awd = HasAwd && (awdOn || AwdPermanent);
            if (awd) burn *= 1.18f;
            if (diffOn) burn *= 1.1f;
            fuelRate = canRun ? burn : 0f;
            if (hpTank < spec.durTank * 0.3f) fuelRate += 0.25f;
            fuel = Mathf.Max(0f, fuel - fuelRate / 60f * dt);
            if (fuel <= 0f && engineOn)
            {
                engineOn = false;
                OnEngineStall?.Invoke();
            }
            return drive;
        }

        float LastRatio = 1f;

        float GearRatio(int g) => spec.gears[Mathf.Clamp(g - 1, 0, spec.gears.Length - 1)] * spec.final;

        float TorqueCurve(float r)
        {
            if (r < spec.peakRpm)
                return 0.58f + 0.42f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(spec.idleRpm * 0.6f, spec.peakRpm, r));
            float t = Mathf.InverseLerp(spec.peakRpm, spec.redline, r);
            return 1f - 0.38f * t * t;
        }

        void AutoShift(float dt, float shaftRpm, float thr)
        {
            if (mode != GearMode.Auto || reversing || shiftTimer > 0f) return;
            int n = spec.gears.Length;
            float slip = 0f;
            foreach (var w in powered) slip = Mathf.Max(slip, Mathf.Abs(w.slip));
            float shiftTime = spec.id == TruckCatalog.Pickup ? 0.22f : 0.45f;
            if (config.gearbox > 0) shiftTime *= 0.75f;

            // Shift on ground speed, not wheel speed: spinning tyres never push the box up a gear.
            float r = 0f;
            foreach (var w in powered) r += w.radius;
            r = powered.Count > 0 ? r / powered.Count : 0.5f;
            float groundRpm = Mathf.Abs(speed) / r * GearRatio(gear) * 60f / (2f * Mathf.PI);
            float rpmPerGear = groundRpm;
            if (gear < n && rpmPerGear > spec.redline * 0.82f && timeSinceShift > 0.9f && thr > 0.05f)
            {
                gear++;
                shiftTimer = shiftTime;
                timeSinceShift = 0f;
                OnShift?.Invoke(gear);
            }
            else if (gear > 1 && timeSinceShift > 0.9f)
            {
                float lowerShaft = groundRpm * spec.gears[gear - 2] / spec.gears[gear - 1];
                bool lugging = groundRpm < spec.peakRpm * 0.8f && thr > 0.3f;
                bool coasting = groundRpm < spec.idleRpm * 1.2f;
                if ((lugging || coasting) && lowerShaft < spec.redline * 0.75f)
                {
                    gear--;
                    shiftTimer = shiftTime * 0.8f;
                    timeSinceShift = 0f;
                    OnShift?.Invoke(gear);
                }
            }
        }

        protected override void PostStep(float dt)
        {
            // aerodynamic drag
            Vector3 v = rb.linearVelocity;
            float cda = spec.mass < 4000f ? 1.7f : spec.mass < 8000f ? 4.2f : 5.2f;
            rb.AddForce(-v * v.magnitude * 0.5f * 1.2f * cda);

            // Engine flooding when the air intake goes under water.
            if (engineOn && WaterSystem.Level(transform.TransformPoint(new Vector3(0f, intake, spec.axles[0].z * 0.6f)), out float lv, out _))
            {
                float intakeY = transform.TransformPoint(new Vector3(0f, intake, spec.axles[0].z * 0.6f)).y;
                if (lv > intakeY)
                {
                    hpEngine = Mathf.Max(0f, hpEngine - spec.durEngine * 0.18f * dt);
                    if (hpEngine <= spec.durEngine * 0.05f || lv > intakeY + 0.15f)
                    {
                        engineOn = false;
                        flooded = true;
                        OnEngineStall?.Invoke();
                    }
                }
            }

            // Stuck detection for the "recover" hint.
            if (controlled && currentThrottle > 0.5f && Mathf.Abs(speed) < 0.4f) stuckTimer += dt;
            else stuckTimer = Mathf.Max(0f, stuckTimer - dt * 2f);
        }

        public bool TryStartEngine()
        {
            if (fuel <= 0f) return false;
            float intakeY = transform.TransformPoint(new Vector3(0f, intake, spec.axles[0].z * 0.6f)).y;
            if (WaterSystem.Level(transform.position, out float lv, out _) && lv > intakeY) return false;
            if (hpEngine <= spec.durEngine * 0.05f) return false;
            flooded = false;
            engineOn = true;
            return true;
        }

        void HandleImpact(float v, Vector3 point)
        {
            float dmg = Mathf.Max(0f, v - 4f) * 3.2f * (spec.mass / 4000f + 0.6f);
            if (dmg <= 0f) return;
            hpSuspension = Mathf.Max(0f, hpSuspension - dmg * 0.55f);
            hpEngine = Mathf.Max(0f, hpEngine - dmg * 0.25f);
            hpTank = Mathf.Max(0f, hpTank - dmg * 0.2f);
            suspensionHealth = hpSuspension / Mathf.Max(1f, spec.durSuspension);
        }

        public void RepairAll()
        {
            hpEngine = spec.durEngine;
            hpGearbox = spec.durGearbox;
            hpSuspension = spec.durSuspension;
            hpTank = spec.durTank;
            suspensionHealth = 1f;
            if (flooded) flooded = false;
        }

        public float DamageFraction =>
            1f - (hpEngine + hpGearbox + hpSuspension + hpTank) /
            Mathf.Max(1f, spec.durEngine + spec.durGearbox + spec.durSuspension + spec.durTank);

        public string GearLabel()
        {
            if (!engineOn) return "—";
            if (reversing) return "R";
            switch (mode)
            {
                case GearMode.Neutral: return "N";
                case GearMode.Low: return "L";
                case GearMode.High: return "H";
                default: return "A";
            }
        }

        /// <summary>Snap a truck to a pose (recovery / spawning).</summary>
        public void Teleport(Vector3 pos, Quaternion rot)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = pos;
            rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            ResetWheels();
            reversing = false;
            stuckTimer = 0f;
            Physics.SyncTransforms();
        }
    }
}
