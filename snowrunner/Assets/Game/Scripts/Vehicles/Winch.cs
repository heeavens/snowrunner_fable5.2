using System.Collections.Generic;
using Offroad.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Offroad.Vehicles
{
    /// <summary>
    /// Truck winch: aim at trees, poles, rocks or other vehicles within cable range, attach, then reel
    /// in. The cable is a one-sided spring capped at the winch's pulling force (the drum slips beyond).
    /// </summary>
    public class Winch : MonoBehaviour
    {
        public enum State { Idle, Aiming, Attached }

        public struct Candidate
        {
            public Vector3 point;
            public Rigidbody body;
            public Vector3 local;
            public string label;
        }

        public State state;
        public float tension;
        public float ropeLength;
        public readonly List<Candidate> candidates = new List<Candidate>();
        public int selected = -1;

        Truck truck;
        LineRenderer line;
        Candidate anchor;
        float nextScan;
        static readonly List<Vector3> treeBuf = new List<Vector3>();
        static readonly Collider[] colBuf = new Collider[64];

        public static System.Action<Winch> OnAttached, OnDetached, OnSnap;
        public bool Reeling { get; private set; }
        [System.NonSerialized] public int externalReel;   // automated tests: +1 reel in, -1 pay out

        void Awake()
        {
            truck = GetComponent<Truck>();
            var go = new GameObject("WinchRope");
            go.transform.SetParent(transform, false);
            line = go.AddComponent<LineRenderer>();
            line.positionCount = 24;
            line.widthMultiplier = 0.035f;
            line.numCapVertices = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var sh = Shader.Find("Offroad/Vehicle");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", new Color(0.16f, 0.16f, 0.17f));
                m.SetFloat("_Metallic", 0.8f);
                m.SetFloat("_Smoothness", 0.35f);
                m.SetFloat("_Dirt", 0.4f);
                line.sharedMaterial = m;
            }
            line.enabled = false;
        }

        Vector3 WinchPos => truck.winchPoint ? truck.winchPoint.position : transform.TransformPoint(truck.spec.winchPoint);

        public void Toggle()
        {
            if (state == State.Idle) BeginAim();
            else if (state == State.Aiming) state = State.Idle;
            else Detach();
        }

        public void BeginAim()
        {
            state = State.Aiming;
            Scan();
        }

        void Scan()
        {
            candidates.Clear();
            Vector3 wp = WinchPos;
            float range = truck.WinchLength;

            // terrain trees
            TreeIndex.Query(wp, range, treeBuf);
            foreach (var t in treeBuf)
                candidates.Add(new Candidate { point = t + Vector3.up * 0.9f, label = "Дерево" });

            // static anchors and vehicles
            int n = Physics.OverlapSphereNonAlloc(wp, range, colBuf, ~0, QueryTriggerInteraction.Ignore);
            var seen = new HashSet<Object>();
            for (int i = 0; i < n; i++)
            {
                var c = colBuf[i];
                var a = c.GetComponentInParent<WinchAnchor>();
                if (a && seen.Add(a))
                {
                    var p = a.transform.TransformPoint(a.localPoint);
                    if ((p - wp).magnitude <= range)
                        candidates.Add(new Candidate { point = p, body = a.GetComponentInParent<Rigidbody>(), local = a.localPoint, label = a.label });
                    continue;
                }
                var vb = c.GetComponentInParent<VehicleBody>();
                if (vb && vb != truck && seen.Add(vb))
                {
                    Vector3 p;
                    if (vb is Truck ot)
                    {
                        Vector3 f = ot.transform.TransformPoint(ot.spec.winchPoint);
                        Vector3 r = ot.transform.TransformPoint(ot.spec.hitchPoint);
                        p = (f - wp).sqrMagnitude < (r - wp).sqrMagnitude ? f : r;
                    }
                    else p = vb.rb.worldCenterOfMass;
                    if ((p - wp).magnitude <= range)
                        candidates.Add(new Candidate { point = p, body = vb.rb, local = vb.transform.InverseTransformPoint(p), label = vb is Truck ? "Машина" : "Прицеп" });
                }
            }
        }

        public void AttachSelected()
        {
            if (selected < 0 || selected >= candidates.Count) return;
            anchor = candidates[selected];
            if (anchor.body) anchor.local = anchor.body.transform.InverseTransformPoint(anchor.point);
            ropeLength = Vector3.Distance(WinchPos, anchor.point) + 0.2f;
            state = State.Attached;
            line.enabled = true;
            OnAttached?.Invoke(this);
        }

        public void Detach()
        {
            state = State.Idle;
            line.enabled = false;
            tension = 0f;
            Reeling = false;
            OnDetached?.Invoke(this);
        }

        Vector3 AnchorPos => anchor.body ? anchor.body.transform.TransformPoint(anchor.local) : anchor.point;

        void Update()
        {
            if (!truck.controlled)
            {
                if (state == State.Aiming) state = State.Idle;
                return;
            }
            if (GameInput.Down(GameInput.Winch)) Toggle();

            if (state == State.Aiming)
            {
                if (Time.time >= nextScan) { Scan(); nextScan = Time.time + 0.3f; }
                PickByView();
                bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
                if (selected >= 0 && (GameInput.Down(GameInput.Interact) || GameInput.Down(GameInput.Confirm) || click))
                    AttachSelected();
                if (GameInput.Down(GameInput.Back)) state = State.Idle;
            }
        }

        void PickByView()
        {
            selected = -1;
            var cam = Camera.main;
            if (!cam || candidates.Count == 0) return;
            float best = 0.2f;
            for (int i = 0; i < candidates.Count; i++)
            {
                Vector3 vp = cam.WorldToViewportPoint(candidates[i].point);
                if (vp.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(vp.x, vp.y), new Vector2(0.5f, 0.5f));
                if (d < best) { best = d; selected = i; }
            }
            if (selected < 0)
            {
                // fall back to the nearest anchor in front of the camera
                float bd = float.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    Vector3 vp = cam.WorldToViewportPoint(candidates[i].point);
                    if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) continue;
                    float d = (candidates[i].point - WinchPos).sqrMagnitude;
                    if (d < bd) { bd = d; selected = i; }
                }
            }
        }

        void FixedUpdate()
        {
            if (state != State.Attached) return;
            float dt = Time.fixedDeltaTime;
            Vector3 wp = WinchPos, ap = AnchorPos;
            Vector3 d = ap - wp;
            float dist = d.magnitude;
            if (dist < 0.01f) return;
            Vector3 dir = d / dist;

            bool inHeld = externalReel > 0 || (truck.controlled && GameInput.Held(GameInput.WinchIn));
            bool outHeld = externalReel < 0 || (truck.controlled && GameInput.Held(GameInput.WinchOut));
            float force = truck.WinchForce;
            bool powered = truck.engineOn;
            Reeling = false;
            if (inHeld && powered)
            {
                float load = Mathf.Clamp01(tension / force);
                float speed = Mathf.Lerp(1.1f, 0.15f, load);
                ropeLength = Mathf.Max(1.2f, ropeLength - speed * dt);
                Reeling = true;
            }
            else if (outHeld)
            {
                ropeLength = Mathf.Min(truck.WinchLength + 2f, ropeLength + 1.2f * dt);
            }

            tension = 0f;
            if (dist > ropeLength)
            {
                float mass = truck.rb.mass;
                float k = mass * 55f, c = mass * 7f;
                Vector3 rel = truck.rb.GetPointVelocity(wp) - (anchor.body ? anchor.body.GetPointVelocity(ap) : Vector3.zero);
                float vAway = -Vector3.Dot(rel, dir);
                float f = k * (dist - ropeLength) + c * vAway;
                float cap = force * 1.15f;
                if (f > cap)
                {
                    // drum slips: pay out rope so tension stays at the cap
                    ropeLength = Mathf.Min(dist, ropeLength + (f - cap) / k);
                    f = cap;
                }
                f = Mathf.Max(0f, f);
                tension = f;
                truck.rb.AddForceAtPosition(dir * f, wp);
                if (anchor.body && !anchor.body.isKinematic) anchor.body.AddForceAtPosition(-dir * f, ap);
            }

            if (dist > truck.WinchLength + 6f)
            {
                OnSnap?.Invoke(this);
                Detach();
            }
        }

        void LateUpdate()
        {
            if (state != State.Attached) return;
            Vector3 a = WinchPos, b = AnchorPos;
            float dist = Vector3.Distance(a, b);
            float slack = Mathf.Max(0f, ropeLength - dist);
            float sag = Mathf.Sqrt(slack * Mathf.Max(dist, 0.1f)) * 0.5f + 0.004f * dist;
            int n = line.positionCount;
            var ter = Terrain.activeTerrain;
            var soft = SoftGround.Instance;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                Vector3 p = Vector3.Lerp(a, b, t);
                p.y -= 4f * sag * t * (1f - t);
                if (ter && i > 0 && i < n - 1)
                {
                    // slack rope lies on the mud instead of sagging through it
                    float ground = ter.SampleHeight(p) + ter.transform.position.y;
                    if (soft) ground += soft.Sample(p, out _, out _, out _);
                    p.y = Mathf.Max(p.y, ground + 0.04f);
                }
                line.SetPosition(i, p);
            }
        }

        public Vector3 AnchorPoint => AnchorPos;
    }
}
