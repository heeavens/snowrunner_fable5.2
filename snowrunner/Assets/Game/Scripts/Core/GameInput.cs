using UnityEngine;
using UnityEngine.InputSystem;

namespace Offroad
{
    /// <summary>All bindings live here so menus, HUD hints and the truck agree on keys.</summary>
    public static class GameInput
    {
        static InputActionMap map;

        public static InputAction Throttle, Brake, Steer, Handbrake, Look, Zoom, Awd, DiffLock, LowGear,
            HighGear, Winch, WinchIn, WinchOut, Trailer, Interact, Map, Pause, CameraMode, Horn, Lights,
            Confirm, Back, NavUp, NavDown, NavLeft, NavRight, TabLeft, TabRight, LookHold, Recover;

        public static bool Gamepad => UnityEngine.InputSystem.Gamepad.current != null &&
                                      lastDeviceWasGamepad;
        static bool lastDeviceWasGamepad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            // Keep simulating when the window loses focus (alt-tab, second monitor).
            Application.runInBackground = true;
            if (map != null) return;
            map = new InputActionMap("Offroad");

            Throttle = Axis("Throttle", "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/rightTrigger");
            Brake = Axis("Brake", "<Keyboard>/s", "<Keyboard>/downArrow", "<Gamepad>/leftTrigger");

            Steer = map.AddAction("Steer", InputActionType.Value, expectedControlLayout: "Axis");
            Steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            Steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            Steer.AddBinding("<Gamepad>/leftStick/x");

            Look = map.AddAction("Look", InputActionType.Value, expectedControlLayout: "Vector2");
            Look.AddBinding("<Mouse>/delta");
            Look.AddBinding("<Gamepad>/rightStick").WithProcessor("scaleVector2(x=14,y=10)");

            Zoom = map.AddAction("Zoom", InputActionType.Value, expectedControlLayout: "Axis");
            Zoom.AddBinding("<Mouse>/scroll/y").WithProcessor("scale(factor=0.01)");
            Zoom.AddCompositeBinding("1DAxis").With("Negative", "<Gamepad>/dpad/down").With("Positive", "<Gamepad>/dpad/up");

            Handbrake = Button("Handbrake", "<Keyboard>/space", "<Gamepad>/rightShoulder");
            Awd = Button("AWD", "<Keyboard>/q", "<Gamepad>/leftShoulder");
            DiffLock = Button("DiffLock", "<Keyboard>/x", "<Gamepad>/leftStickPress");
            LowGear = Button("LowGear", "<Keyboard>/z", "<Gamepad>/dpad/left");
            HighGear = Button("HighGear", "<Keyboard>/v", "<Gamepad>/dpad/right");
            Winch = Button("Winch", "<Keyboard>/f", "<Gamepad>/buttonNorth");
            WinchIn = Button("WinchIn", "<Keyboard>/leftShift", "<Gamepad>/rightTrigger");
            WinchOut = Button("WinchOut", "<Keyboard>/leftCtrl", "<Gamepad>/leftTrigger");
            Trailer = Button("Trailer", "<Keyboard>/t", "<Gamepad>/rightStickPress");
            Interact = Button("Interact", "<Keyboard>/e", "<Gamepad>/buttonSouth");
            Map = Button("Map", "<Keyboard>/m", "<Keyboard>/tab", "<Gamepad>/select");
            Pause = Button("Pause", "<Keyboard>/escape", "<Gamepad>/start");
            CameraMode = Button("Camera", "<Keyboard>/c");
            Horn = Button("Horn", "<Keyboard>/h");
            Lights = Button("Lights", "<Keyboard>/l");
            Recover = Button("Recover", "<Keyboard>/backspace");
            LookHold = Button("LookHold", "<Mouse>/rightButton");
            Confirm = Button("Confirm", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/buttonSouth");
            Back = Button("Back", "<Keyboard>/escape", "<Gamepad>/buttonEast");
            NavUp = Button("NavUp", "<Keyboard>/upArrow", "<Gamepad>/dpad/up");
            NavDown = Button("NavDown", "<Keyboard>/downArrow", "<Gamepad>/dpad/down");
            NavLeft = Button("NavLeft", "<Keyboard>/leftArrow", "<Gamepad>/dpad/left");
            NavRight = Button("NavRight", "<Keyboard>/rightArrow", "<Gamepad>/dpad/right");
            TabLeft = Button("TabLeft", "<Keyboard>/q", "<Gamepad>/leftShoulder");
            TabRight = Button("TabRight", "<Keyboard>/e", "<Gamepad>/rightShoulder");

            map.Enable();
            InputSystem.onActionChange += (obj, change) =>
            {
                if (change != InputActionChange.ActionPerformed) return;
                if (obj is InputAction a && a.activeControl != null)
                    lastDeviceWasGamepad = a.activeControl.device is UnityEngine.InputSystem.Gamepad;
            };
        }

        static InputAction Axis(string name, params string[] paths)
        {
            var a = map.AddAction(name, InputActionType.Value, expectedControlLayout: "Axis");
            foreach (var p in paths) a.AddBinding(p);
            return a;
        }

        static InputAction Button(string name, params string[] paths)
        {
            var a = map.AddAction(name, InputActionType.Button);
            foreach (var p in paths) a.AddBinding(p);
            return a;
        }

        public static float Read(InputAction a) => a?.ReadValue<float>() ?? 0f;
        public static bool Down(InputAction a) => a != null && a.WasPressedThisFrame();
        public static bool Held(InputAction a) => a != null && a.IsPressed();

        /// <summary>Key hint shown in HUD prompts.</summary>
        public static string Hint(InputAction a)
        {
            if (a == null) return "";
            bool pad = Gamepad;
            foreach (var b in a.bindings)
            {
                if (b.isComposite || b.isPartOfComposite) continue;
                bool isPad = b.effectivePath.StartsWith("<Gamepad>");
                if (isPad != pad) continue;
                string s = InputControlPath.ToHumanReadableString(b.effectivePath,
                    InputControlPath.HumanReadableStringOptions.OmitDevice);
                return Translate(s);
            }
            return "";
        }

        static string Translate(string s)
        {
            switch (s)
            {
                case "Space": return "Пробел";
                case "Escape": return "Esc";
                case "Left Shift": return "L.Shift";
                case "Left Control": return "L.Ctrl";
                case "Enter": return "Enter";
                case "Backspace": return "Backspace";
                case "Right Button": return "ПКМ";
                default: return s.ToUpperInvariant();
            }
        }
    }
}
