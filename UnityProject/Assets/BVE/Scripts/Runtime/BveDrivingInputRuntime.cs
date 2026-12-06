using UnityEngine;

/// <summary>
/// Temporary touch and keyboard driving controls for the playable route preview.
/// W/Up: power up, S/Down: power down, X: brake up, Z: brake down, R: reverse
/// (only while stopped). The mapping is a prototype, not the complete BVE key map.
/// </summary>
public sealed class BveDrivingInputRuntime : MonoBehaviour
{
    private BveVehicleRuntimeController controller;
    private Camera followCamera;
    private int powerNotch;
    private int brakeNotch;
    private int direction = 1;
    private string lastDiagnostic = string.Empty;

    public void Initialize(BveVehicleRuntimeController vehicleController)
    {
        controller = vehicleController;
        if (controller != null)
            controller.SetController(powerNotch, brakeNotch, direction);
    }

    public void SetCamera(Camera camera)
    {
        followCamera = camera;
        UpdateCamera();
    }

    private void Update()
    {
        if (controller == null || controller.MotionState == null)
            return;

        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
            ChangePower(1);
        if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow))
            ChangePower(-1);
        if (Input.GetKeyDown(KeyCode.X))
            ChangeBrake(1);
        if (Input.GetKeyDown(KeyCode.Z))
            ChangeBrake(-1);
        if (Input.GetKeyDown(KeyCode.R) && controller.MotionState.SpeedMps < 0.05)
            direction = -direction;

        controller.SetController(powerNotch, brakeNotch, direction);
        string diagnostic;
        if (!controller.Step(Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f), out diagnostic))
            lastDiagnostic = diagnostic;
        UpdateCamera();
    }

    private void ChangePower(int delta)
    {
        int maximum = controller.MotionConfig == null ? 5 :
            controller.MotionConfig.PowerNotchCount;
        powerNotch = ClampNotchForValidation(powerNotch + delta, maximum);
        if (powerNotch > 0) brakeNotch = 0;
    }

    private void ChangeBrake(int delta)
    {
        int maximum = controller.MotionConfig == null ? 8 :
            controller.MotionConfig.BrakeNotchCount;
        brakeNotch = ClampNotchForValidation(brakeNotch + delta, maximum);
        if (brakeNotch > 0) powerNotch = 0;
    }

    internal static int ClampNotchForValidation(int value, int maximum)
    {
        return value < 0 ? 0 : (value > maximum ? maximum : value);
    }

    private void UpdateCamera()
    {
        if (followCamera == null || controller == null ||
            controller.CurrentPose == null)
            return;
        Vector3 position = transform.position;
        followCamera.transform.position = new Vector3(
            position.x, position.y + 9f, position.z - 18f);
        followCamera.transform.LookAt(new Vector3(
            position.x, position.y + 1.5f, position.z + 12f));
    }

    private void OnGUI()
    {
        if (controller == null || controller.MotionState == null)
            return;
        GUI.Box(new Rect(8f, 8f, 220f, 72f), "BVE 運転プレビュー");
        GUI.Label(new Rect(18f, 32f, 200f, 20f),
            "速度 " + (controller.MotionState.SpeedMps * 3.6).ToString("0.0") +
            " km/h  P" + powerNotch + " B" + brakeNotch);
        GUI.Label(new Rect(18f, 54f, 205f, 20f),
            direction > 0 ? "前進  |  W / ↑ 加速" : "後進  |  Rで方向変更");

        // Large touch targets, arranged along the lower edge.
        if (GUI.Button(new Rect(8f, 250f, 82f, 62f), "P +"))
            ChangePower(1);
        if (GUI.Button(new Rect(96f, 250f, 82f, 62f), "P -"))
            ChangePower(-1);
        if (GUI.Button(new Rect(184f, 250f, 82f, 62f), "B +"))
            ChangeBrake(1);
        if (GUI.Button(new Rect(272f, 250f, 82f, 62f), "B -"))
            ChangeBrake(-1);
        if (GUI.Button(new Rect(360f, 250f, 100f, 62f), "方向切替"))
        {
            if (controller.MotionState.SpeedMps < 0.05)
                direction = -direction;
        }
        if (!string.IsNullOrEmpty(lastDiagnostic))
            GUI.Label(new Rect(8f, 88f, 360f, 36f), lastDiagnostic);
    }
}
