using System.Collections;
using System.Text;
using Offroad.Vehicles;
using Offroad.World;
using UnityEngine;

namespace Offroad
{
    /// <summary>
    /// Automated drive script for verifying vehicle behaviour from the editor: runs timed phases of
    /// pedal / toggle input and logs speed, rpm, gear, sink depth and wheel slip at each phase end.
    /// A phase can teleport the truck to a start pose and reset the soft ground first.
    /// </summary>
    public class DriveTest : MonoBehaviour
    {
        public struct Phase
        {
            public string name;
            public float time, throttle, brake, steer;
            public bool awd, diff, low;
            public bool teleport;
            public Vector3 start;
            public float yaw;
        }

        public Phase[] phases;
        public string label = "test";
        public readonly StringBuilder report = new StringBuilder();
        public bool done;
        Truck truck;

        IEnumerator Start()
        {
            truck = GetComponent<Truck>();
            truck.externalInput = true;
            truck.controlled = true;
            yield return new WaitForSeconds(0.3f);
            foreach (var p in phases)
            {
                if (p.teleport)
                {
                    if (SoftGround.Instance) SoftGround.Instance.ResetAll();
                    var t = Terrain.activeTerrain;
                    Vector3 pos = p.start;
                    pos.y = (t ? t.SampleHeight(pos) + t.transform.position.y : 0f) + 1.2f;
                    truck.Teleport(pos, Quaternion.Euler(0f, p.yaw, 0f));
                    truck.throttleInput = 0f;
                    truck.handbrake = true;
                    yield return new WaitForSeconds(1.2f);   // settle into the soil
                }
                truck.awdOn = p.awd;
                truck.diffOn = p.diff;
                truck.mode = p.low ? GearMode.Low : GearMode.Auto;
                truck.gear = 1;
                float t0 = 0f, maxSpeed = 0f;
                Vector3 from = truck.transform.position;
                while (t0 < p.time)
                {
                    truck.throttleInput = p.throttle;
                    truck.brakePedal = p.brake;
                    truck.steerInput = p.steer;
                    truck.handbrake = false;
                    maxSpeed = Mathf.Max(maxSpeed, truck.SpeedKmh);
                    t0 += Time.deltaTime;
                    yield return null;
                }
                float rut = 0f, slip = 0f, soft = 0f;
                foreach (var w in truck.wheels) { rut = Mathf.Max(rut, w.rut); slip = Mathf.Max(slip, Mathf.Abs(w.slip)); soft = Mathf.Max(soft, w.softDepth); }
                report.AppendLine($"[{label}] {p.name}: dist={Vector3.Distance(from, truck.transform.position):F1} m v={truck.SpeedKmh:F1} (max {maxSpeed:F1}) km/h rpm={truck.rpm:F0} gear={truck.GearLabel()}{truck.gear} rut={rut:F2} slip={slip:F1} soft={soft:F2} belly={truck.bellyDrag:F2}");
            }
            truck.throttleInput = 0f;
            truck.brakePedal = 1f;
            done = true;
            Debug.Log(report.ToString());
        }
    }
}
