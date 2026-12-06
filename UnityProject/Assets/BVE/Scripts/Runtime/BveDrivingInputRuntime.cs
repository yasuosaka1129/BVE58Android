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
    private bool cabView;
    private BvePanel2ConfigDocument panel2Config;

    public void Initialize(BveVehicleRuntimeController vehicleController,
        BvePanel2ConfigDocument panelConfig = null)
    {
        controller = vehicleController;
        panel2Config = panelConfig != null && panelConfig.IsValid ? panelConfig : null;
        if (controller != null)
            controller.SetController(powerNotch, brakeNotch, direction);
    }

    public void SetCamera(Camera camera)
    {
        followCamera = camera;
        if (followCamera != null)
            followCamera.transform.SetParent(transform, false);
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
        if (Input.GetKeyDown(KeyCode.V))
            cabView = !cabView;

        controller.SetController(powerNotch, brakeNotch, direction);
        string diagnostic;
        float simulationDelta = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
        if (!controller.Step(simulationDelta, out diagnostic))
        {
            lastDiagnostic = diagnostic;
        }
        else
        {
            BveDayNightLightingRuntime clock = BveDayNightLightingRuntime.Active;
            if (clock != null && clock.ScheduleLinked)
                clock.AdvanceScheduleClock(simulationDelta);
        }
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
        if (cabView)
        {
            followCamera.transform.localPosition = new Vector3(0f, 2.15f, 2.8f);
            followCamera.transform.LookAt(transform.position + transform.forward * 35f + new Vector3(0f, 2.0f, 0f));
        }
        else
        {
            followCamera.transform.localPosition = new Vector3(0f, 8f, -17f);
            followCamera.transform.LookAt(transform.position + transform.forward * 10f + new Vector3(0f, 1.5f, 0f));
        }
    }

    private void DrawCabInstrumentPanel()
    {
        float panelWidth = Screen.width - 16f;
        if (panelWidth > 340f) panelWidth = 340f;
        float panelX = (Screen.width - panelWidth) * 0.5f;
        float panelY = Screen.height - 166f;
        double speedMps = controller.MotionState.SpeedMps;
        if (speedMps < 0.0) speedMps = -speedMps;
        float speedKmh = (float)(speedMps * 3.6);
        string panelTitle = panel2Config == null
            ? "運転台計器（基本表示）"
            : "運転台計器（Panel2.cfg 読込済み）";
        GUI.Box(new Rect(panelX, panelY, panelWidth, 96f), panelTitle);
        GUI.Label(new Rect(panelX + 10f, panelY + 22f, panelWidth - 20f, 20f),
            "速度計  " + FormatInstrumentValue(speedKmh, "km/h", 160f));
        GUI.Label(new Rect(panelX + 10f, panelY + 42f, panelWidth - 20f, 18f),
            "速度  " + BuildInstrumentBar(speedKmh, 160f) +
            "  " + speedKmh.ToString("0.0") + " km/h");
        string currentText = controller.HasPowerCurrent ?
            "力行 " + controller.PowerCurrentA.ToString("0") + " A" : "力行 --";
        if (controller.HasBrakeCurrent)
            currentText += "   制動 " + controller.BrakeCurrentA.ToString("0") + " A";
        else
            currentText += "   制動 --";
        GUI.Label(new Rect(panelX + 10f, panelY + 60f, panelWidth - 20f, 18f), currentText);
        if (panel2Config != null)
            GUI.Label(new Rect(panelX + 10f, panelY + 78f, panelWidth - 20f, 16f),
                "設定要素 " + panel2Config.Elements.Count + " 件 / " +
                panel2Config.Width + "×" + panel2Config.Height);
    }

    internal static string FormatInstrumentValue(float value, string unit, float maximum)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            value = 0f;
        if (maximum <= 0f) maximum = 1f;
        return value.ToString("0") + " / " + maximum.ToString("0") + " " + unit;
    }

    internal static string BuildInstrumentBar(float value, float maximum)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            value = 0f;
        if (maximum <= 0f) maximum = 1f;
        int filled = (int)(Mathf.Clamp(value / maximum, 0f, 1f) * 12f);
        return "[" + new string('#', filled) + new string('-', 12 - filled) + "]";
    }

    private void OnGUI()
    {
        if (controller == null || controller.MotionState == null)
            return;
        GUI.Box(new Rect(8f, 8f, 244f, 96f), "BVE 運転プレビュー");
        GUI.Label(new Rect(18f, 32f, 224f, 20f),
            "速度 " + (controller.MotionState.SpeedMps * 3.6).ToString("0.0") +
            " km/h  P" + powerNotch + " B" + brakeNotch);
        GUI.Label(new Rect(18f, 54f, 224f, 20f),
            (direction > 0 ? "前進" : "後進") + (cabView ? "  |  運転台視点 (V)" : "  |  追従視点 (V)"));
        string powerCurrent = controller.HasPowerCurrent ?
            controller.PowerCurrentA.ToString("0") + "A" : "--";
        string brakeCurrent = controller.HasBrakeCurrent ?
            controller.BrakeCurrentA.ToString("0") + "A" : "--";
        GUI.Label(new Rect(18f, 76f, 224f, 20f),
            "電流  力行 " + powerCurrent + "  制動 " + brakeCurrent);

        if (cabView)
        {
            DrawCabInstrumentPanel();
        }

        // Responsive touch targets for portrait and landscape screens.
        float buttonWidth = Mathf.Max(44f, (Screen.width - 48f) / 5f);
        float buttonY = Screen.height - 78f;
        float buttonHeight = 64f;
        if (GUI.Button(new Rect(8f, buttonY, buttonWidth, buttonHeight), "P +")) ChangePower(1);
        if (GUI.Button(new Rect(16f + buttonWidth, buttonY, buttonWidth, buttonHeight), "P -")) ChangePower(-1);
        if (GUI.Button(new Rect(24f + buttonWidth * 2f, buttonY, buttonWidth, buttonHeight), "B +")) ChangeBrake(1);
        if (GUI.Button(new Rect(32f + buttonWidth * 3f, buttonY, buttonWidth, buttonHeight), "B -")) ChangeBrake(-1);
        if (GUI.Button(new Rect(40f + buttonWidth * 4f, buttonY, buttonWidth, buttonHeight), cabView ? "車外視点" : "運転台")) cabView = !cabView;
        if (!string.IsNullOrEmpty(lastDiagnostic))
            GUI.Label(new Rect(8f, 88f, 360f, 36f), lastDiagnostic);
    }
}
