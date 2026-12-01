using Offroad.Vehicles;
using Unity.Cinemachine;
using UnityEngine;

namespace Offroad.CameraRig
{
    /// <summary>
    /// Third-person orbit around the active truck (free look, auto-recentre behind when driving),
    /// a close chase variant and an in-cab view. Built on Cinemachine 3.
    /// </summary>
    public class TruckCamera : MonoBehaviour
    {
        public static TruckCamera Instance { get; private set; }

        public float sensitivity = 0.12f;
        public bool invertY;
        public float recenterDelay = 1.6f;

        CinemachineCamera orbitCam, cabCam, menuCam;
        CinemachineOrbitalFollow orbit;
        CinemachineRotationComposer composer;
        Transform target;          // follow proxy (truck centre, yaw-smoothed)
        Truck truck;
        TrailerHitch hitch;
        float lastLook;
        int mode;                  // 0 orbit, 1 close, 2 cab
        float radius = 11f, radiusTarget = 11f;
        float cabYaw, cabPitch;
        public bool InputEnabled = true;
        public float FieldOfView = 55f;

        // Cinemachine's world-space orbit at 0° already sits on -Z of the target, i.e. behind a +Z-facing truck.
        const float HeadingOffset = 0f;

        public Camera Cam { get; private set; }
        public int Mode => mode;

        void Awake()
        {
            Instance = this;
            Cam = GetComponent<Camera>();
            if (!Cam) Cam = Camera.main;
            if (!Cam.GetComponent<CinemachineBrain>())
            {
                var brain = Cam.gameObject.AddComponent<CinemachineBrain>();
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.6f);
                brain.IgnoreTimeScale = true;
            }

            target = new GameObject("CameraTarget").transform;

            var go = new GameObject("OrbitCam");
            orbitCam = go.AddComponent<CinemachineCamera>();
            orbitCam.Lens = new LensSettings { FieldOfView = FieldOfView, NearClipPlane = 0.2f, FarClipPlane = 2500f };
            orbitCam.Priority.Value = 10;
            orbitCam.Follow = target;
            orbitCam.LookAt = target;
            orbit = go.AddComponent<CinemachineOrbitalFollow>();
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbit.Radius = radius;
            orbit.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
            orbit.TrackerSettings.PositionDamping = new Vector3(0.25f, 0.35f, 0.25f);
            orbit.HorizontalAxis.Wrap = true;
            orbit.HorizontalAxis.Range = new Vector2(-180f, 180f);
            orbit.VerticalAxis.Range = new Vector2(-8f, 70f);
            orbit.VerticalAxis.Value = 17f;
            orbit.RadialAxis.Range = new Vector2(1f, 1f);
            composer = go.AddComponent<CinemachineRotationComposer>();
            composer.Damping = new Vector2(0.25f, 0.25f);
            composer.TargetOffset = new Vector3(0f, 1.2f, 0f);
            var deocc = go.AddComponent<CinemachineDeoccluder>();
            deocc.CollideAgainst = LayerMask.GetMask("Default");
            deocc.MinimumDistanceFromTarget = 2f;
            deocc.AvoidObstacles.Enabled = true;
            deocc.AvoidObstacles.CameraRadius = 0.35f;
            deocc.AvoidObstacles.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
            deocc.AvoidObstacles.SmoothingTime = 0.3f;
            deocc.AvoidObstacles.Damping = 0.4f;

            var cgo = new GameObject("CabCam");
            cabCam = cgo.AddComponent<CinemachineCamera>();
            cabCam.Lens = new LensSettings { FieldOfView = 68f, NearClipPlane = 0.05f, FarClipPlane = 2500f };
            cabCam.Priority.Value = 0;

            var mgo = new GameObject("MenuCam");
            menuCam = mgo.AddComponent<CinemachineCamera>();
            menuCam.Lens = new LensSettings { FieldOfView = 40f, NearClipPlane = 0.3f, FarClipPlane = 2500f };
            menuCam.Priority.Value = 0;
        }

        public void SetTruck(Truck t, bool snap)
        {
            truck = t;
            hitch = t ? t.GetComponent<TrailerHitch>() : null;
            if (!t) return;
            float len = t.spec != null ? t.spec.cabLength : 6f;
            radiusTarget = radius = Mathf.Clamp(len * 1.45f, 8f, 16f);
            composer.TargetOffset = new Vector3(0f, Mathf.Lerp(1.1f, 1.9f, Mathf.InverseLerp(5f, 10f, len)), 0f);
            if (snap)
            {
                target.position = t.rb ? t.rb.worldCenterOfMass : t.transform.position;
                orbit.HorizontalAxis.Value = Mathf.Repeat(t.transform.eulerAngles.y + HeadingOffset + 180f, 360f) - 180f;
                orbitCam.PreviousStateIsValid = false;
            }
            if (t.cabCamera)
            {
                cabCam.transform.SetParent(t.cabCamera, false);
                cabCam.transform.localPosition = Vector3.zero;
                cabCam.transform.localRotation = Quaternion.identity;
            }
            cabYaw = 0f;
            cabPitch = 0f;
        }

        /// <summary>Slow cinematic framing for the title screen.</summary>
        public void SetMenuShot(Vector3 pos, Vector3 lookAt)
        {
            menuCam.transform.position = pos;
            menuCam.transform.rotation = Quaternion.LookRotation(lookAt - pos);
            menuCam.Priority.Value = 50;
        }

        public void ClearMenuShot() => menuCam.Priority.Value = 0;

        public void SetFov(float fov)
        {
            FieldOfView = fov;
            var l = orbitCam.Lens;
            l.FieldOfView = fov;
            orbitCam.Lens = l;
        }

        public float Heading => Cam ? Cam.transform.eulerAngles.y : 0f;
        public Transform MenuCamTransform => menuCam.transform;

        public void CycleMode()
        {
            mode = (mode + 1) % 3;
            cabCam.Priority.Value = mode == 2 ? 20 : 0;
            radiusTarget = mode == 1 ? radius * 0.62f : radius;
        }

        void LateUpdate()
        {
            if (!truck) return;
            float dt = Time.unscaledDeltaTime;

            // Follow the centre of mass, smoothing vertical bounce so ruts don't shake the frame.
            Vector3 p = truck.rb ? truck.rb.worldCenterOfMass : truck.transform.position;
            Vector3 tp = target.position;
            tp.x = p.x;
            tp.z = p.z;
            tp.y = Mathf.Lerp(tp.y, p.y, 1f - Mathf.Exp(-dt * 8f));
            target.position = tp;

            Vector2 look = InputEnabled ? GameInput.Look.ReadValue<Vector2>() : Vector2.zero;
            if (UnityEngine.InputSystem.Mouse.current != null && !GameInput.Gamepad)
                look *= sensitivity;
            else look *= dt * 10f;
            if (invertY) look.y = -look.y;

            if (mode == 2)
            {
                cabYaw = Mathf.Clamp(cabYaw + look.x, -140f, 140f);
                cabPitch = Mathf.Clamp(cabPitch - look.y, -35f, 45f);
                if (look.sqrMagnitude < 0.0001f && Time.unscaledTime - lastLook > recenterDelay)
                {
                    cabYaw = Mathf.Lerp(cabYaw, truck.steerAngle * 0.6f, dt * 2f);
                    cabPitch = Mathf.Lerp(cabPitch, 4f, dt * 2f);
                }
                if (look.sqrMagnitude > 0.0001f) lastLook = Time.unscaledTime;
                cabCam.transform.localRotation = Quaternion.Euler(cabPitch, cabYaw, 0f);
                return;
            }

            if (look.sqrMagnitude > 0.0001f)
            {
                lastLook = Time.unscaledTime;
                orbit.HorizontalAxis.Value = Mathf.Repeat(orbit.HorizontalAxis.Value + look.x + 180f, 360f) - 180f;
                orbit.VerticalAxis.Value = Mathf.Clamp(orbit.VerticalAxis.Value - look.y * 0.7f, -8f, 70f);
            }
            else if (Time.unscaledTime - lastLook > recenterDelay && Mathf.Abs(truck.speed) > 1.2f)
            {
                // ease back behind the direction of travel
                float heading = truck.transform.eulerAngles.y + HeadingOffset + (truck.speed < -0.5f ? 180f : 0f);
                float cur = orbit.HorizontalAxis.Value;
                float delta = Mathf.DeltaAngle(cur, heading);
                float k = Mathf.Clamp01(Mathf.Abs(truck.speed) / 8f) * 1.4f;
                orbit.HorizontalAxis.Value = cur + delta * (1f - Mathf.Exp(-dt * k));
                orbit.VerticalAxis.Value = Mathf.Lerp(orbit.VerticalAxis.Value, 15f, 1f - Mathf.Exp(-dt * 0.5f));
            }

            float zoom = InputEnabled ? GameInput.Read(GameInput.Zoom) : 0f;
            if (Mathf.Abs(zoom) > 0.001f) radiusTarget = Mathf.Clamp(radiusTarget - zoom * 2.5f, 4.5f, 26f);
            // pull back while towing so the trailer does not fill the frame
            float tow = 0f;
            if (mode == 0 && hitch && hitch.attached && hitch.attached.couplingPoint)
                tow = Vector3.Distance(hitch.attached.couplingPoint.position, hitch.attached.rb.worldCenterOfMass) * 1.3f;
            orbit.Radius = Mathf.Lerp(orbit.Radius, radiusTarget + tow, 1f - Mathf.Exp(-dt * 6f));
        }
    }
}
