using System;
using System.Collections.Generic;
using Offroad.World;
using UnityEngine;

namespace Offroad.Vehicles
{
    [Serializable]
    public class Wheel
    {
        public string name;
        public Vector3 mount;          // local, top of suspension travel
        public float radius = 0.45f, width = 0.32f, mass = 60f;
        public float travel = 0.3f, spring = 60000f, damper = 6000f;
        public bool steer, drivenRear, awdFront;
        public int axle, side;          // side: -1 left, +1 right
        public Transform visual;
        [NonSerialized] public Quaternion visualBase;

        // runtime state
        [NonSerialized] public bool grounded;
        [NonSerialized] public float compression, lastCompression, hubDist;
        [NonSerialized] public float omega, spin, steerAngle;
        [NonSerialized] public float Fz, Fx, Fy, mShare;
        [NonSerialized] public float vLong, vLat, slip;
        [NonSerialized] public Vector3 contact, normal, fwd, right;
        [NonSerialized] public Rigidbody groundBody;
        [NonSerialized] public SurfaceType surface;
        [NonSerialized] public SoftType soft;
        [NonSerialized] public float softDepth, softBase, rut, wet, waterDepth;
        [NonSerialized] public float mu;
        [NonSerialized] public bool powered;
        [NonSerialized] public float brake;      // brake torque this step
        [NonSerialized] public float driveShare; // drive torque routed to this wheel this step
        [NonSerialized] public bool slideLock;

        public float Inertia => 0.5f * mass * radius * radius * 1.3f;
    }

    /// <summary>
    /// Raycast-wheel vehicle with soft-soil interaction, water buoyancy and an implicit stick/slip
    /// traction solver. Trucks add a drivetrain on top; trailers use it as is.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleBody : MonoBehaviour
    {
        public List<Wheel> wheels = new List<Wheel>();
        public TyreType tyre = TyreType.AllTerrain;
        public Vector3[] bellyPoints = Array.Empty<Vector3>();
        public Vector3[] floatPoints = Array.Empty<Vector3>();
        public float bodyVolume = 3f;      // m³ of displaced water when fully submerged
        public float extraMass;            // cargo, add-ons
        public float baseMass = 2000f;
        public Vector3 baseCom;
        public float dirt;                 // 0..1 mud on the bodywork

        [NonSerialized] public Rigidbody rb;
        [NonSerialized] public float submerged;       // 0..1 portion of float points under water
        [NonSerialized] public float waterLevelAtBody = float.NegativeInfinity;
        [NonSerialized] public float speed;           // signed forward m/s
        [NonSerialized] public float suspensionHealth = 1f;
        [NonSerialized] public bool handbrake;
        [NonSerialized] public float brakeInput;
        [NonSerialized] public float maxBrakeTorque = 3000f;
        [NonSerialized] public float bellyDrag;        // for HUD / audio
        [NonSerialized] public float mudContact;        // 0..1 how much the wheels are in soft soil

        static readonly RaycastHit[] hits = new RaycastHit[12];
        static readonly float[] rayOffsets = { 0f, -0.45f, 0.45f, -0.78f, 0.78f };
        protected int groundMask;
        readonly HashSet<Rigidbody> ignoreBodies = new HashSet<Rigidbody>();
        MaterialPropertyBlock mpb;
        Renderer[] dirtRenderers;
        static readonly int DirtId = Shader.PropertyToID("_Dirt");

        public event Action<float, Vector3> OnImpact;     // speed, point
        public event Action<Wheel, float> OnWheelSplash;   // wheel, intensity

        protected virtual void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.maxAngularVelocity = 12f;
            groundMask = ~(LayerMask.GetMask("Ignore Raycast", "UI") | (1 << 2));
            foreach (var w in wheels)
                if (w.visual) w.visualBase = w.visual.localRotation;
            ignoreBodies.Add(rb);
            mpb = new MaterialPropertyBlock();
            RefreshRenderers();
        }

        public void RefreshRenderers()
        {
            dirtRenderers = GetComponentsInChildren<Renderer>(true);
        }

        public void IgnoreBody(Rigidbody other, bool ignore)
        {
            if (!other) return;
            if (ignore) ignoreBodies.Add(other);
            else ignoreBodies.Remove(other);
        }

        public void ApplyMass()
        {
            rb.mass = baseMass + extraMass;
            rb.centerOfMass = baseCom;
        }

        protected virtual void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            speed = Vector3.Dot(rb.linearVelocity, transform.forward);
            PreStep(dt);
            mudContact = 0f;
            for (int i = 0; i < wheels.Count; i++) Probe(wheels[i], dt);
            for (int i = 0; i < wheels.Count; i++) Suspension(wheels[i], dt);
            AntiRoll();
            Water(dt);
            Belly(dt);
            for (int i = 0; i < wheels.Count; i++) Lateral(wheels[i], dt);
            DriveStep(dt);
            for (int i = 0; i < wheels.Count; i++) ApplyTyre(wheels[i], dt);
            for (int i = 0; i < wheels.Count; i++) SoilStep(wheels[i], dt);
            if (wheels.Count > 0) mudContact /= wheels.Count;
            PostStep(dt);
        }

        protected virtual void PreStep(float dt) { }
        protected virtual void PostStep(float dt) { }

        /// <summary>Default drive: no engine, brakes only (trailers).</summary>
        protected virtual void DriveStep(float dt)
        {
            foreach (var w in wheels)
            {
                w.powered = false;
                w.brake = (handbrake ? maxBrakeTorque * 1.5f : maxBrakeTorque * brakeInput);
                SolveGroup(Single(w), 0f, dt);
            }
        }

        readonly List<Wheel> single = new List<Wheel>(1);
        protected List<Wheel> Single(Wheel w)
        {
            single.Clear();
            single.Add(w);
            return single;
        }

        // ------------------------------------------------------------------ ground probe

        void Probe(Wheel w, float dt)
        {
            Vector3 up = transform.up;
            Quaternion steerRot = Quaternion.AngleAxis(w.steerAngle, up);
            Vector3 fwd = steerRot * transform.forward;
            Vector3 mount = transform.TransformPoint(w.mount);
            float r = w.radius;
            float maxDist = w.travel + r;
            float best = float.MaxValue;
            RaycastHit bestHit = default;
            bool any = false;

            int nRays = r > 0.5f ? 5 : 3;
            for (int k = 0; k < nRays; k++)
            {
                float off = rayOffsets[k] * r;
                Vector3 origin = mount + fwd * off + up * 0.25f;
                int n = Physics.RaycastNonAlloc(origin, -up, hits, maxDist + 0.25f + 0.6f, groundMask, QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue;
                int ni = -1;
                for (int h = 0; h < n; h++)
                {
                    var hr = hits[h];
                    if (hr.rigidbody && ignoreBodies.Contains(hr.rigidbody)) continue;
                    if (hr.distance < nearest) { nearest = hr.distance; ni = h; }
                }
                if (ni < 0) continue;
                float hub = nearest - 0.25f - Mathf.Sqrt(Mathf.Max(0f, r * r - off * off));
                if (hub < best)
                {
                    best = hub;
                    bestHit = hits[ni];
                    any = true;
                }
                if (k == 0 && any) w.contact = hits[ni].point;
            }

            w.soft = SoftType.None;
            w.softDepth = w.softBase = w.rut = 0f;
            w.waterDepth = 0f;
            if (!any)
            {
                w.grounded = false;
                w.hubDist = w.travel;
                return;
            }

            Vector3 contactPt = mount - up * (best + r);
            // Soft layer raises the effective surface above the hard ground.
            if (bestHit.collider is TerrainCollider && SoftGround.Instance)
            {
                float d = SoftGround.Instance.Sample(contactPt, out var st, out float b, out float wet);
                if (d > 0.002f || b > 0.002f)
                {
                    w.soft = st == SoftType.None ? SoftType.Mud : st;
                    w.softDepth = d;
                    w.softBase = b;
                    w.wet = wet;
                    w.rut = Mathf.Max(0f, b - d);
                    float upY = Mathf.Max(0.3f, Vector3.Dot(up, Vector3.up));
                    float hard = best;
                    best -= d / upY;
                    // soft soil can lift the wheel to full compression but never into the bump stop:
                    // whatever is higher than that just gets squeezed out by the tyre
                    if (best < 0f) best = Mathf.Min(hard, 0f);
                }
            }

            w.grounded = best <= w.travel + 0.02f;
            w.hubDist = Mathf.Clamp(best, -0.2f, w.travel);
            w.normal = bestHit.normal;
            w.contact = mount - up * (w.hubDist + r);
            w.groundBody = bestHit.rigidbody;
            w.surface = TerrainSurface.Of(bestHit.collider, w.contact);
            if (w.soft != SoftType.None && w.softDepth > 0.03f) w.surface = SoftSoil.Surface(w.soft);

            if (WaterSystem.Level(w.contact, out float lv, out _))
                w.waterDepth = Mathf.Max(0f, lv - w.contact.y);
        }

        // ------------------------------------------------------------------ suspension

        void Suspension(Wheel w, float dt)
        {
            w.lastCompression = w.compression;
            w.compression = w.grounded ? w.travel - w.hubDist : 0f;
            if (!w.grounded)
            {
                w.Fz = 0f;
                w.mShare = 0f;
                return;
            }
            float cv = (w.compression - w.lastCompression) / dt;
            float k = w.spring * Mathf.Lerp(0.65f, 1f, suspensionHealth);
            float f = k * w.compression + w.damper * cv;
            // bump stop when the hard ground pushes the hub past full compression
            if (w.hubDist < 0f) f += k * 6f * -w.hubDist + w.damper * 2f * Mathf.Max(0f, cv);
            f = Mathf.Max(0f, f);
            Vector3 up = transform.up;
            rb.AddForceAtPosition(up * f, w.contact);
            if (w.groundBody && !w.groundBody.isKinematic) w.groundBody.AddForceAtPosition(-up * f, w.contact);
            w.Fz = f * Mathf.Max(0.1f, Vector3.Dot(up, w.normal));
            w.mShare = Mathf.Min(rb.mass, w.Fz / 9.81f);

            Vector3 fwd = Quaternion.AngleAxis(w.steerAngle, up) * transform.forward;
            w.right = Vector3.Cross(w.normal, fwd).normalized;
            w.fwd = Vector3.Cross(w.right, w.normal).normalized;
            Vector3 vel = rb.GetPointVelocity(w.contact);
            if (w.groundBody) vel -= w.groundBody.GetPointVelocity(w.contact);
            w.vLong = Vector3.Dot(vel, w.fwd);
            w.vLat = Vector3.Dot(vel, w.right);

            // friction coefficient for this contact
            float mu = TyreModel.Grip(w.surface, tyre);
            if (w.soft != SoftType.None)
            {
                float blend = Mathf.Clamp01(w.softDepth / 0.06f);
                mu = Mathf.Lerp(TyreModel.Grip(SurfaceType.Dirt, tyre), TyreModel.Grip(SoftSoil.Surface(w.soft), tyre), blend);
                float sunk = Mathf.Clamp01((w.rut / w.radius - 0.25f) / 0.8f);
                mu *= Mathf.Lerp(1f, TyreModel.SunkGripKeep(tyre), sunk);
                mu *= Mathf.Lerp(1f, 0.88f, w.wet);
                mudContact += Mathf.Clamp01(w.softDepth / 0.2f);
            }
            if (w.waterDepth > 0.05f) mu *= 0.88f;
            w.mu = mu;
        }

        /// <summary>Stabiliser bar per axle: resists the body leaning onto one side.</summary>
        void AntiRoll()
        {
            Vector3 up = transform.up;
            for (int i = 0; i < wheels.Count; i++)
            {
                var l = wheels[i];
                if (l.side >= 0) continue;
                for (int j = 0; j < wheels.Count; j++)
                {
                    var r = wheels[j];
                    if (r.axle != l.axle || r.side <= 0) continue;
                    float d = l.compression - r.compression;
                    float k = antiRollStiffness * (l.spring + r.spring) * 0.5f;
                    float f = Mathf.Clamp(d * k, -l.spring * l.travel, l.spring * l.travel);
                    if (l.grounded) rb.AddForceAtPosition(up * f, l.contact);
                    if (r.grounded) rb.AddForceAtPosition(-up * f, r.contact);
                    if (l.grounded) l.Fz = Mathf.Max(0f, l.Fz + f);
                    if (r.grounded) r.Fz = Mathf.Max(0f, r.Fz - f);
                }
            }
        }

        public float antiRollStiffness = 0.85f;

        // ------------------------------------------------------------------ tyre forces

        void Lateral(Wheel w, float dt)
        {
            if (!w.grounded) { w.Fy = 0f; return; }
            float alpha = Mathf.Atan2(Mathf.Abs(w.vLat), Mathf.Max(Mathf.Abs(w.vLong), 0.6f));
            const float alphaPeak = 0.12f;
            float curve = alpha < alphaPeak ? alpha / alphaPeak : Mathf.Lerp(1f, 0.82f, Mathf.Clamp01((alpha - alphaPeak) / 0.6f));
            float maxF = w.mu * 1.02f * w.Fz * curve;
            float stick = Mathf.Abs(w.vLat) * w.mShare / dt * 0.55f;
            w.Fy = -Mathf.Sign(w.vLat) * Mathf.Min(maxF, stick);
        }

        /// <summary>
        /// Solve a set of wheels that share one angular velocity (locked diff / single wheel).
        /// Wheels stick to the ground if friction allows, otherwise slide with kinetic friction.
        /// </summary>
        protected void SolveGroup(List<Wheel> g, float driveTorque, float dt)
        {
            float I = 0f, omega = 0f, r = 0f, brake = 0f, roll = 0f;
            foreach (var w in g)
            {
                I += w.Inertia;
                omega += w.omega;
                r += w.radius;
                brake += w.brake;
                if (w.grounded) roll += TyreModel.Rolling(tyre) * w.Fz * w.radius;
                // a tyre spinning in soft soil has to throw mud: torque loss grows with slip
                if (w.grounded && w.soft != SoftType.None)
                    roll += Mathf.Min(1.1f, 0.16f * Mathf.Abs(w.slip)) * w.Fz * w.radius * Mathf.Clamp01(w.softDepth / 0.1f + 0.3f);
                if (w.waterDepth > 0.2f)
                    roll += Mathf.Min(0.6f, 0.05f * Mathf.Abs(w.omega * w.radius)) * w.Fz * w.radius;
                w.slideLock = false;
                w.Fx = 0f;
            }
            omega /= g.Count;
            r /= g.Count;

            float slideTorque = 0f;
            float newOmega = omega;
            for (int iter = 0; iter < g.Count + 1; iter++)
            {
                float sumM = 0f, sumMv = 0f;
                foreach (var w in g)
                {
                    if (!w.grounded || w.slideLock) continue;
                    sumM += w.mShare;
                    sumMv += w.mShare * w.vLong;
                }
                float D = 1f + r * r * sumM / I;
                float free = (omega + (driveTorque - slideTorque) * dt / I + r * sumMv / I) / D;
                // brake + rolling resistance oppose rotation but never reverse it
                float decel = (brake + roll) * dt / (I * D);
                if (Mathf.Abs(free) <= decel) newOmega = 0f;
                else newOmega = free - Mathf.Sign(free) * decel;

                bool changed = false;
                foreach (var w in g)
                {
                    if (!w.grounded || w.slideLock) continue;
                    float need = w.mShare * (newOmega * w.radius - w.vLong) / dt;
                    float cap = w.mu * w.Fz;
                    float latUse = Mathf.Abs(w.Fy) / Mathf.Max(1f, cap);
                    cap *= Mathf.Sqrt(Mathf.Max(0.25f, 1f - latUse * latUse * 0.6f));
                    if (Mathf.Abs(need) > cap)
                    {
                        w.slideLock = true;
                        float kinetic = w.mu * 0.82f * w.Fz;
                        if (w.soft != SoftType.None)
                            kinetic *= Mathf.Lerp(1f, 0.85f, Mathf.Clamp01(Mathf.Abs(need) / (cap * 4f)));
                        w.Fx = Mathf.Sign(need) * kinetic;
                        slideTorque += w.Fx * w.radius;
                        changed = true;
                    }
                    else w.Fx = need;
                }
                if (!changed) break;
            }

            foreach (var w in g)
            {
                w.omega = newOmega;
                w.slip = newOmega * w.radius - w.vLong;
                if (!w.grounded) w.Fx = 0f;
            }
        }

        void ApplyTyre(Wheel w, float dt)
        {
            w.spin += w.omega * dt * Mathf.Rad2Deg;
            if (w.spin > 360f || w.spin < -360f) w.spin %= 360f;
            if (!w.grounded) return;

            // lateral force loses capacity when the tyre is spinning hard
            float cap = w.mu * w.Fz;
            float fy = w.Fy;
            float total = Mathf.Sqrt(w.Fx * w.Fx + fy * fy);
            if (total > cap * 1.05f && total > 1f)
            {
                float keepY = Mathf.Sqrt(Mathf.Max(0f, cap * cap - w.Fx * w.Fx));
                fy = Mathf.Sign(fy) * Mathf.Max(Mathf.Min(Mathf.Abs(fy), keepY), Mathf.Abs(fy) * 0.3f);
            }
            Vector3 f = w.fwd * w.Fx + w.right * fy;

            // soft soil: viscous drag plus the effort of climbing out of the wheel's own rut
            if (w.soft != SoftType.None)
            {
                float sink = Mathf.Min(w.radius, w.rut + w.softDepth * 0.25f);
                float visc = SoftSoil.Viscosity(w.soft) * sink * w.width;
                float rutK = Mathf.Clamp(w.rut / w.radius, 0f, 0.8f) * 0.2f;
                float resist = visc * Mathf.Abs(w.vLong) + rutK * w.Fz;
                float stopCap = Mathf.Abs(w.vLong) * w.mShare / dt * 0.9f;
                f -= w.fwd * Mathf.Sign(w.vLong) * Mathf.Min(resist, stopCap);
            }
            if (w.waterDepth > 0.1f)
            {
                float wd = Mathf.Min(w.waterDepth, w.radius * 2f);
                float drag = 600f * wd * w.width * w.vLong * Mathf.Abs(w.vLong) + 900f * wd * w.vLong;
                f -= w.fwd * Mathf.Min(Mathf.Abs(drag), Mathf.Abs(w.vLong) * w.mShare / dt * 0.9f) * Mathf.Sign(w.vLong);
            }

            rb.AddForceAtPosition(f, w.contact);
            if (w.groundBody && !w.groundBody.isKinematic) w.groundBody.AddForceAtPosition(-f, w.contact);
        }

        void SoilStep(Wheel w, float dt)
        {
            if (!w.grounded || w.soft == SoftType.None || !SoftGround.Instance) return;
            float d = Mathf.Min(w.rut + 0.03f, w.radius);
            float len = 0.12f + 2f * Mathf.Sqrt(Mathf.Max(0f, 2f * w.radius * d - d * d));
            float pressure = w.Fz / Mathf.Max(0.02f, w.width * len);
            float slip = Mathf.Abs(w.slip);
            w.rut = SoftGround.Instance.Press(w.contact, w.fwd, w.width, len, pressure, slip, TyreModel.Dig(tyre), dt);
            // mud builds up gradually: ~30 s of hard wheelspin to cake a truck, rolling adds a little
            if (slip > 2f) dirt = Mathf.Min(1f, dirt + dt * 0.004f * Mathf.Min(slip, 8f) / wheels.Count);
            else if (Mathf.Abs(w.vLong) > 1f) dirt = Mathf.Min(1f, dirt + dt * 0.0015f / wheels.Count);
        }

        // ------------------------------------------------------------------ chassis

        void Belly(float dt)
        {
            bellyDrag = 0f;
            if (bellyPoints.Length == 0 || !SoftGround.Instance) return;
            var terrain = Terrain.activeTerrain;
            if (!terrain) return;
            float ty = terrain.transform.position.y;
            float perPoint = rb.mass * 9.81f * 3.5f / bellyPoints.Length;
            foreach (var lp in bellyPoints)
            {
                Vector3 p = transform.TransformPoint(lp);
                float soft = SoftGround.Instance.Sample(p, out var st, out _, out _);
                if (soft < 0.02f) continue;
                float ground = terrain.SampleHeight(p) + ty;
                float surf = ground + soft;
                float pen = surf - p.y;
                if (pen <= 0f) continue;
                pen = Mathf.Min(pen, 0.6f);
                Vector3 v = rb.GetPointVelocity(p);
                float up = perPoint * pen - v.y * perPoint * 0.08f;
                Vector3 horiz = new Vector3(v.x, 0f, v.z);
                float visc = SoftSoil.Viscosity(st == SoftType.None ? SoftType.Mud : st) * 0.9f * pen;
                Vector3 drag = -horiz * visc;
                float cap = horiz.magnitude * rb.mass / bellyPoints.Length / dt * 0.8f;
                if (drag.magnitude > cap) drag = drag.normalized * cap;
                rb.AddForceAtPosition(Vector3.up * Mathf.Max(0f, up) + drag, p);
                bellyDrag += pen;
                // the frame ploughs a channel as it is dragged
                if (horiz.magnitude > 0.3f)
                    SoftGround.Instance.Press(p, horiz, 0.6f, 0.5f, 60000f, 0f, 0f, dt * 0.5f);
            }
        }

        void Water(float dt)
        {
            submerged = 0f;
            waterLevelAtBody = float.NegativeInfinity;
            if (floatPoints.Length == 0) return;
            float perVol = bodyVolume / floatPoints.Length;
            int under = 0;
            foreach (var lp in floatPoints)
            {
                Vector3 p = transform.TransformPoint(lp);
                if (!WaterSystem.Level(p, out float lv, out Vector2 cur)) continue;
                waterLevelAtBody = Mathf.Max(waterLevelAtBody, lv);
                float depth = lv - p.y;
                if (depth <= 0f) continue;
                under++;
                float frac = Mathf.Clamp01(depth / 0.8f);
                Vector3 v = rb.GetPointVelocity(p) - new Vector3(cur.x, 0f, cur.y);
                Vector3 buoy = Vector3.up * WaterSystem.Density * 9.81f * perVol * frac;
                Vector3 drag = -v * (rb.mass / floatPoints.Length) * 0.9f * frac - v * v.magnitude * 120f * frac;
                float cap = v.magnitude * rb.mass / floatPoints.Length / dt * 0.7f;
                if (drag.magnitude > cap) drag = drag.normalized * cap;
                rb.AddForceAtPosition(buoy + drag, p);
            }
            submerged = (float)under / floatPoints.Length;
            if (submerged > 0.2f) dirt = Mathf.Max(0f, dirt - dt * 0.06f * submerged);
        }

        // ------------------------------------------------------------------ visuals

        protected virtual void LateUpdate()
        {
            foreach (var w in wheels)
            {
                if (!w.visual) continue;
                w.visual.localPosition = w.mount - Vector3.up * w.hubDistVisual();
                w.visual.localRotation = Quaternion.Euler(0f, w.steerAngle, 0f) * Quaternion.Euler(w.spin, 0f, 0f) * w.visualBase;
            }
            if (dirtRenderers != null)
            {
                foreach (var r in dirtRenderers)
                {
                    if (!r) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat(DirtId, dirt);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        protected virtual void OnCollisionEnter(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v > 2.5f) OnImpact?.Invoke(v, c.GetContact(0).point);
        }

        public void RaiseSplash(Wheel w, float k) => OnWheelSplash?.Invoke(w, k);

        protected void ResetWheels()
        {
            foreach (var w in wheels)
            {
                w.omega = 0f;
                w.compression = w.lastCompression = 0f;
                w.Fx = w.Fy = 0f;
            }
        }
    }

    static class WheelExt
    {
        public static float hubDistVisual(this Wheel w) => Mathf.Clamp(w.grounded ? w.hubDist : w.travel, 0f, w.travel);
    }
}
