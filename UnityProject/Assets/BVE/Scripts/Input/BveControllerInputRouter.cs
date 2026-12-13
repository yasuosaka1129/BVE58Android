using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BVE.Unity.Input
{
    /// <summary>
    /// Converts Unity Input System devices into normalized train controls.
    /// Device-specific mappings are configurable so adapters such as ELECOM JC-PS101U
    /// can be calibrated without changing the simulation engine.
    /// </summary>
    public sealed class BveControllerInputRouter : MonoBehaviour
    {
        [Header("Controller control paths")]
        [SerializeField] private string gamepadPowerPath = "<Gamepad>/leftStick/y";
        [SerializeField] private string gamepadBrakePath = "<Gamepad>/rightTrigger";
        [SerializeField] private string joystickPowerPath = "<Joystick>/stick/y";
        [SerializeField] private string joystickBrakePath = "<Joystick>/trigger";
        // JC-PS201U adapters commonly expose the four analog axes separately
        // (X, Y, Z, Rz). These alternatives allow the HID layout to expose the
        // left/right stick vertical axes without requiring a hard-coded device ID.
        [SerializeField] private string joystickPowerAlternatePath = "<Joystick>/y";
        [SerializeField] private string joystickBrakeAlternatePath = "<Joystick>/rz";
        [SerializeField] private string joystickBrakeSecondAlternatePath = "<Joystick>/z";
        private string customPowerAxisPath = "";
        private string customBrakeAxisPath = "";
        [SerializeField] private string emergencyBrakeButtonPath = "";

        [Header("Axis calibration")]
        [SerializeField] private float powerAxisMin = -1f;
        [SerializeField] private float powerAxisMax = 1f;
        [SerializeField] private bool invertPowerAxis;
        [SerializeField] private float brakeAxisMin = 0f;
        [SerializeField] private float brakeAxisMax = 1f;
        [SerializeField] private bool invertBrakeAxis;
        [SerializeField, Range(0f, 0.3f)] private float deadZone = 0.06f;

        [Header("Notch mapping")]
        [SerializeField, Min(1)] private int powerNotches = 5;
        [SerializeField, Min(1)] private int brakeNotches = 8;

        public BveTrainInputState CurrentState { get; private set; } = BveTrainInputState.Neutral;
        public string ActiveDeviceName { get; private set; } = "Touch / no controller";
        public bool HasConnectedController => !string.IsNullOrEmpty(resolvedDeviceId);
        public bool HasUsableAxes => powerControl != null && brakeControl != null;

        public void ConfigureNotches(int powerCount, int brakeCount)
        {
            powerNotches = Mathf.Clamp(powerCount, 1, 32);
            brakeNotches = Mathf.Clamp(brakeCount, 1, 32);
        }

        /// <summary>Applies user calibration options for generic HID axes.</summary>
        public void ConfigureAxisCalibration(
            bool invertPower, bool invertBrake, float axisDeadZone)
        {
            invertPowerAxis = invertPower;
            invertBrakeAxis = invertBrake;
            deadZone = Mathf.Clamp(axisDeadZone, 0f, 0.3f);
        }

        /// <summary>
        /// Configures the raw input range reported by a particular controller.
        /// Values are clamped to the common HID range and invalid ranges fall
        /// back to safe defaults instead of producing unstable notch commands.
        /// </summary>
        public void ConfigureAxisRanges(
            float powerMinimum, float powerMaximum,
            float brakeMinimum, float brakeMaximum)
        {
            ConfigureRange(powerMinimum, powerMaximum, -1f, 1f,
                out powerAxisMin, out powerAxisMax);
            ConfigureRange(brakeMinimum, brakeMaximum, 0f, 1f,
                out brakeAxisMin, out brakeAxisMax);
        }

        private void ConfigureRange(
            float requestedMinimum, float requestedMaximum,
            float fallbackMinimum, float fallbackMaximum,
            out float minimum, out float maximum)
        {
            float low = Mathf.Clamp(Mathf.Min(requestedMinimum, requestedMaximum), -1f, 1f);
            float high = Mathf.Clamp(Mathf.Max(requestedMinimum, requestedMaximum), -1f, 1f);
            if (high - low < 0.05f)
            {
                minimum = fallbackMinimum;
                maximum = fallbackMaximum;
                return;
            }

            minimum = low;
            maximum = high;
        }

        private InputControl<float> powerControl;
        private InputControl<float> brakeControl;
        private ButtonControl emergencyButton;
        private string resolvedDeviceId = "";
        private BveTrainInputState touchState = BveTrainInputState.Neutral;

        /// <summary>Called by the touch cab UI. Values are normalized from 0 to 1.</summary>
        public void SetTouchInput(float power, float brake, bool emergencyBrake = false)
        {
            touchState.Power = Mathf.Clamp01(power);
            touchState.Brake = Mathf.Clamp01(brake);
            touchState.EmergencyBrake = emergencyBrake;
        }

        /// <summary>Reset touch controls when a pointer is released or the cab UI closes.</summary>
        public void ClearTouchInput()
        {
            touchState = BveTrainInputState.Neutral;
            if (powerControl == null || brakeControl == null)
                CurrentState = BveTrainInputState.Neutral;
        }

        /// <summary>
        /// Never retain a held power/brake command when the app loses focus or is paused.
        /// Mobile operating systems may suspend Unity without delivering a pointer-up event.
        /// </summary>
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetInputState();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ResetInputState();
        }

        private void OnDisable()
        {
            ResetInputState();
        }

        private void ResetInputState()
        {
            touchState = BveTrainInputState.Neutral;
            CurrentState = BveTrainInputState.Neutral;
        }

        private void Update()
        {
            ResolveDeviceIfNeeded();

            // A non-neutral touch lever takes priority over a connected HID device.
            // This lets the on-screen cab controls remain usable even when a USB
            // controller is connected. Returning both touch handles to neutral
            // hands control back to the physical device.
            bool touchHasCommand = touchState.EmergencyBrake ||
                touchState.Power > 0.001f || touchState.Brake > 0.001f;
            if (touchHasCommand || powerControl == null || brakeControl == null)
            {
                CurrentState = touchState;
            }
            else
            {
                CurrentState = new BveTrainInputState
                {
                    // Stick-style axes are centred at zero. Mapping -1..1
                    // directly to 0..1 would produce half power at the released
                    // centre position on common gamepads and HID adapters.
                    Power = ReadCenteredPowerAxis(
                        powerControl.ReadValue(), powerAxisMin, powerAxisMax, invertPowerAxis),
                    Brake = Mathf.Clamp01(ReadAxis(brakeControl.ReadValue(), brakeAxisMin, brakeAxisMax, invertBrakeAxis)),
                    EmergencyBrake = emergencyButton != null && emergencyButton.isPressed
                };
            }
        }

        private void ResolveDeviceIfNeeded()
        {
            InputDevice device = null;
            string powerPath = null;
            string brakePath = null;

            // Prefer a generic HID joystick: many PS/PS2-to-USB adapters enumerate this way.
            if (Joystick.current != null)
            {
                device = Joystick.current;
                powerPath = string.IsNullOrWhiteSpace(customPowerAxisPath)
                    ? joystickPowerPath : customPowerAxisPath;
                brakePath = string.IsNullOrWhiteSpace(customBrakeAxisPath)
                    ? joystickBrakePath : customBrakeAxisPath;
            }
            else if (Gamepad.current != null)
            {
                device = Gamepad.current;
                powerPath = gamepadPowerPath;
                brakePath = gamepadBrakePath;
            }

            // If a generic HID joystick is connected but does not expose the
            // configured axes, do not let it block a usable gamepad mapping.
            if (device is Joystick && Gamepad.current != null)
            {
                InputControl<float> gamepadPower =
                    InputSystem.FindControl(gamepadPowerPath) as InputControl<float>;
                InputControl<float> gamepadBrake =
                    InputSystem.FindControl(gamepadBrakePath) as InputControl<float>;
                if (gamepadPower != null && gamepadBrake != null &&
                    gamepadPower.device == Gamepad.current &&
                    gamepadBrake.device == Gamepad.current)
                {
                    device = Gamepad.current;
                    powerPath = gamepadPowerPath;
                    brakePath = gamepadBrakePath;
                }
            }

            string deviceId = device == null ? "" : device.deviceId.ToString();
            if (deviceId == resolvedDeviceId) return;

            resolvedDeviceId = deviceId;
            // Drop the previous device's held command immediately on disconnect/switch.
            CurrentState = touchState;
            powerControl = null;
            brakeControl = null;
            emergencyButton = null;
            ActiveDeviceName = device == null ? "Touch / no controller" : device.displayName;

            if (device == null) return;

            powerControl = FindDeviceAxis(device, powerPath, joystickPowerAlternatePath);
            brakeControl = FindDeviceAxis(device, brakePath, joystickBrakeAlternatePath);
            if (brakeControl == null)
                brakeControl = FindDeviceAxis(device, joystickBrakeSecondAlternatePath, null);
            if (!string.IsNullOrWhiteSpace(emergencyBrakeButtonPath))
                emergencyButton = InputSystem.FindControl(emergencyBrakeButtonPath) as ButtonControl;

            // A path can be valid on another device. Reject controls that belong to a different device.
            if (powerControl != null && powerControl.device != device) powerControl = null;
            if (brakeControl != null && brakeControl.device != device) brakeControl = null;
            if (emergencyButton != null && emergencyButton.device != device) emergencyButton = null;
        }

        /// <summary>
        /// Overrides the generic joystick paths after the user identifies the correct
        /// controls in the controller diagnostic view. Empty values restore defaults.
        /// </summary>
        public void SetCustomAxisPaths(string powerPath, string brakePath)
        {
            customPowerAxisPath = powerPath == null ? string.Empty : powerPath.Trim();
            customBrakeAxisPath = brakePath == null ? string.Empty : brakePath.Trim();
            // Force the resolver to rebind the same device on the next Update.
            resolvedDeviceId = "\\0";
        }

        /// <summary>Returns live float-axis paths and values for the active HID device.</summary>
        public string GetAxisDiagnostics(int maximumAxes = 12)
        {
            InputDevice activeDevice = null;
            foreach (InputDevice candidate in InputSystem.devices)
            {
                if (candidate != null && candidate.deviceId.ToString() == resolvedDeviceId)
                {
                    activeDevice = candidate;
                    break;
                }
            }

            if (activeDevice == null) return "USBコントローラー未接続";

            StringBuilder result = new StringBuilder();
            result.Append(activeDevice.displayName).AppendLine();
            int shown = 0;
            foreach (var control in activeDevice.allControls)
            {
                if (!(control is InputControl<float> axis)) continue;
                if (shown >= Mathf.Clamp(maximumAxes, 1, 32)) break;
                result.Append(axis.path).Append(" = ")
                    .Append(axis.ReadValue().ToString("0.000"))
                    .AppendLine();
                shown++;
            }

            if (shown == 0) result.Append("利用可能な数値軸がありません");
            return result.ToString().TrimEnd();
        }

        private InputControl<float> FindDeviceAxis(
            InputDevice device, string primaryPath, string alternatePath)
        {
            if (device == null) return null;

            string[] paths = { primaryPath, alternatePath };
            for (int i = 0; i < paths.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(paths[i])) continue;

                // Resolve from the selected device itself. InputSystem.FindControl(path)
                // searches globally and can return the same-named axis from another
                // connected adapter, causing a valid axis on this device to be missed.
                string relativePath = GetDeviceRelativeControlPath(paths[i]);
                InputControl<float> candidate =
                    InputControlPath.TryFindControl<float>(device, relativePath);
                if (candidate != null && candidate.device == device)
                    return candidate;
            }

            return null;
        }

        private string GetDeviceRelativeControlPath(string path)
        {
            string relativePath = path.Trim();
            int layoutEnd = relativePath.IndexOf('>');
            if (layoutEnd >= 0)
                relativePath = relativePath.Substring(layoutEnd + 1);
            else if (relativePath.StartsWith("/"))
            {
                int deviceSeparator = relativePath.IndexOf('/', 1);
                relativePath = deviceSeparator >= 0
                    ? relativePath.Substring(deviceSeparator + 1)
                    : relativePath.TrimStart('/');
            }

            return relativePath.TrimStart('/');
        }

        private float ReadCenteredPowerAxis(float raw, float min, float max, bool invert)
        {
            float range = max - min;
            if (Mathf.Abs(range) < 0.0001f) return 0f;

            float centered = Mathf.Clamp((raw - min) / range * 2f - 1f, -1f, 1f);
            if (invert) centered = -centered;
            if (centered <= deadZone) return 0f;
            return Mathf.Clamp01((centered - deadZone) / (1f - deadZone));
        }

        private float ReadAxis(float raw, float min, float max, bool invert)
        {
            float range = max - min;
            if (Mathf.Abs(range) < 0.0001f) return 0f;

            float value = Mathf.Clamp01((raw - min) / range);
            if (invert) value = 1f - value;
            if (value <= deadZone) return 0f;
            return Mathf.Clamp01((value - deadZone) / (1f - deadZone));
        }

        /// <summary>Converts normalized input to the current prototype dynamics notch API.</summary>
        public void ApplyTo(BVE.Unity.Simulation.BveTrainDynamics dynamics)
        {
            if (dynamics == null) return;

            dynamics.SetEmergencyBrake(CurrentState.EmergencyBrake);
            if (CurrentState.EmergencyBrake)
            {
                // Emergency braking is a separate command, not merely the highest
                // service-brake notch. The dynamics model also cuts traction.
                dynamics.SetBrake(brakeNotches);
                return;
            }

            int brake = Mathf.RoundToInt(CurrentState.Brake * brakeNotches);
            int power = brake > 0 ? 0 : Mathf.RoundToInt(CurrentState.Power * powerNotches);

            if (brake > 0) dynamics.SetBrake(brake);
            else
            {
                dynamics.SetBrake(0);
                dynamics.SetPower(power);
            }
        }
    }
}
