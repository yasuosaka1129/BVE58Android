# Controller input foundation

The Unity runtime uses a single normalized train-input state so touch controls and physical devices do not need separate train-physics implementations.

## Included

- Unity Input System package dependency.
- Generic HID joystick and standard Gamepad discovery.
- Configurable input control paths for power and brake axes.
- Axis min/max, inversion and dead-zone calibration.
- Configurable power/brake notch conversion.
- Optional emergency-brake button path.
- Touch UI entry points through `SetTouchInput` and `ClearTouchInput`.
- `ApplyTo(BveTrainDynamics)` adapter for the current prototype dynamics API.

## Unity project setup

1. Open the project in Unity 6 and allow Package Manager to resolve `com.unity.inputsystem`.
2. If Unity asks, enable **Input System Package (New)** or **Both** under Project Settings → Player → Other Settings → Active Input Handling, then restart the editor.
3. Add `BveControllerInputRouter` to a persistent input-manager GameObject.
4. Connect its `CurrentState` to the cab UI and call `ApplyTo` from the simulation update loop.
5. For touch controls, call `SetTouchInput(power01, brake01, emergency)` while a control is held and `ClearTouchInput()` when released.
6. Connect the physical device and use the Inspector path/calibration fields after checking its controls in Unity's Input Debugger.

## ELECOM JC-PS101U and Densha de GO! controllers

The adapter/controller is not hard-coded by product name. The intended path is for Android/Unity to expose the device as a joystick or gamepad, then configure its actual axis/button paths and calibration in the Inspector.

This is a software foundation, **not a verified compatibility claim**. Device enumeration, USB host support, axis order, button numbering and Android permissions must be tested with the actual adapter, controller and target phone. If a device is not exposed by Android as a supported HID input device, a separate Android USB HID integration may be required.

Do not assume the default axis paths match every adapter. Verify axis direction and neutral position before driving.
