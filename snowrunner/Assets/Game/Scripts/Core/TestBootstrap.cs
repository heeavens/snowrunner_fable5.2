using Offroad.CameraRig;
using Offroad.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Offroad
{
    /// <summary>Minimal driver for the physics test track: control a truck, number keys switch.</summary>
    public class TestBootstrap : MonoBehaviour
    {
        public Truck[] trucks;
        public int active;

        void Start()
        {
            if (trucks == null || trucks.Length == 0) trucks = FindObjectsByType<Truck>();
            Select(active);
        }

        public void Select(int i)
        {
            if (trucks.Length == 0) return;
            active = Mathf.Clamp(i, 0, trucks.Length - 1);
            for (int k = 0; k < trucks.Length; k++) trucks[k].controlled = k == active;
            if (TruckCamera.Instance) TruckCamera.Instance.SetTruck(trucks[active], true);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) Select(0);
            if (kb.digit2Key.wasPressedThisFrame) Select(1);
            if (kb.digit3Key.wasPressedThisFrame) Select(2);
            if (GameInput.Down(GameInput.CameraMode) && TruckCamera.Instance) TruckCamera.Instance.CycleMode();
        }
    }
}
