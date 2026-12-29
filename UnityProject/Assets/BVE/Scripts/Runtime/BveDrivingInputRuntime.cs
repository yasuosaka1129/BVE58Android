using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_2021_3_OR_NEWER
using UnityEngine.UIElements;
#endif

/// <summary>
/// Temporary touch and keyboard driving controls for the playable route preview.
/// Wide-screen side strips: left swipe up/down decreases/increases power;
/// right swipe up/down increases/decreases brake.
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
    private string renderDiagnosticsSummary = string.Empty;
    private Func<string> renderDiagnosticsProvider;
    private int renderDiagnosticsFrameCounter;
    private bool cabView = true;
    private bool placeholderTrainVisible = true;
    private Renderer placeholderTrainRenderer;
    private bool simulationPaused;
    // Stop position bar overshoot latch: the station that was being
    // approached stays on the bar after the train passes its target
    // (when the runtime's NextStop has already moved on), until it is
    // 50 m behind or the train departs after actually stopping there.
    // Display only; door judgement never reads this.
    private BveRouteTimetableStop stopBarHeldStop;
    private bool stopBarHeldWasStoppedAtStop;
    // Fixed-step accumulator: simulation advances in substeps of at most
    // 1/60 s, so frame rates below 20 fps no longer slow the train down
    // (the previous single clamped step capped simulated time at 0.05 s
    // per frame).
    private double simulationAccumulatorSeconds;
    internal const double MaximumSimulationSubstepSeconds = 1.0 / 60.0;
    internal const double MaximumAccumulatedSeconds = 0.25;

    /// <summary>
    /// Splits accumulated frame time into substeps of at most 1/60 s.
    /// Returns the number of substeps and the leftover remainder.
    /// </summary>
    internal static int PlanSimulationSubsteps(
        double accumulatedSeconds, out double remainderSeconds)
    {
        if (!(accumulatedSeconds > 0.0))
        {
            remainderSeconds = 0.0;
            return 0;
        }
        double capped = Math.Min(accumulatedSeconds,
            MaximumAccumulatedSeconds);
        int substeps = (int)Math.Floor(
            capped / MaximumSimulationSubstepSeconds + 1e-9);
        remainderSeconds = capped -
            substeps * MaximumSimulationSubstepSeconds;
        return substeps;
    }
    private BvePanel2ConfigDocument panel2Config;
    private readonly Dictionary<string, Texture2D> panelTextures =
        new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Texture2D> ownedPanelTextures = new List<Texture2D>();
    private double[] needleAngles;
    private double[] needleAngularVelocities;
    private Texture2D[] digitalGaugeTextures;
    private Color[][] digitalGaugePixelBuffers;
    private double[] digitalGaugeRenderedAngles;
    private string panelTextureDiagnostic = string.Empty;
    private int leftControlFingerId = -1;
    private int rightControlFingerId = -1;
    private float leftControlDragRemainder;
    private float rightControlDragRemainder;
#if UNITY_2021_3_OR_NEWER
    private UIDocument toolkitDocument;
    private PanelSettings toolkitPanelSettings;
    private VisualElement toolkitHudRoot;
    private Label toolkitTelemetryLabel;
    private Label toolkitInstrumentLabel;
    private Label toolkitPauseLabel;
    private Label toolkitStatusLabel;
    private Button toolkitPauseButton;
    private Button toolkitDoorButton;
    private Button toolkitAtsButton;
    private Button toolkitSettingsButton;
    private VisualElement toolkitSettingsPanel;
    private VisualElement toolkitStopBarRoot;
    private Label toolkitStopBarLabel;
    private VisualElement toolkitStopBarToleranceBand;
    private VisualElement toolkitStopBarMarker;
    private VisualElement toolkitLeftStrip;
    private VisualElement toolkitRightStrip;
    private bool settingsVisible;
    private float toolkitLeftStripPercent = -1f;
    private float toolkitRightStripPercent = -1f;
    private float toolkitStatusWidthPercent = -1f;
    private string lastStatusRawText;
    private string lastStatusWrappedText;
    private float lastStatusWrapUnits = -1f;
    // Panel2 artwork lives in its own UI Toolkit document below the HUD
    // (see the sorting-order constants in BveRuntimeUiToolkit). IMGUI OnGUI is
    // always drawn after UI Toolkit panels regardless of sortingOrder,
    // so the old IMGUI panel and its black bars covered the HUD and the
    // settings menu; only the settings button showed through the cab
    // window. Keeping every layer in UI Toolkit makes the order exact.
    private UIDocument toolkitPanelDocument;
    private PanelSettings toolkitPanelPanelSettings;
    private VisualElement toolkitPanelRoot;
    private VisualElement toolkitPanelClip;
    private Image toolkitPanelBackground;
    private Image[] toolkitPanelElements;
    private VisualElement[] toolkitPanelBlackBars;
    private Label toolkitBasicPanelLabel;
    private string toolkitPanelLayoutSignature;
    private bool toolkitPanelNightMode;
    private bool toolkitPanelNightKnown;
#endif

    private bool UsesLetterboxedWideLayout
    {
        get { return Screen.height > 0 && Screen.width / (float)Screen.height > (16f / 9f); }
    }

    private bool UsesWideControlLayout
    {
        get { return IsWideControlLayout(Screen.width, Screen.height); }
    }

    internal static bool IsWideControlLayout(float screenWidth, float screenHeight)
    {
        return screenWidth > 0f && screenHeight > 0f &&
            screenWidth / screenHeight >= (16f / 9f);
    }

    private float GameplayViewportWidth
    {
        get { return UsesLetterboxedWideLayout ? Screen.height * (16f / 9f) : Screen.width; }
    }

    private float GameplayViewportLeft
    {
        get { return (Screen.width - GameplayViewportWidth) * 0.5f; }
    }

    private void UpdateCameraViewport()
    {
        if (followCamera == null) return;
        if (UsesLetterboxedWideLayout)
            followCamera.rect = new Rect(GameplayViewportLeft / Screen.width, 0f,
                GameplayViewportWidth / Screen.width, 1f);
        else
            followCamera.rect = new Rect(0f, 0f, 1f, 1f);
    }

    // Positive screen-space Y means an upward swipe in Unity's touch coordinates.
    // Power is reversed (up = lower notch); brake follows strength (up = higher notch).
    internal static int GetPowerNotchDeltaForSwipe(float verticalDelta)
    {
        return verticalDelta > 0f ? -1 : (verticalDelta < 0f ? 1 : 0);
    }

    internal static int GetBrakeNotchDeltaForSwipe(float verticalDelta)
    {
        return verticalDelta > 0f ? 1 : (verticalDelta < 0f ? -1 : 0);
    }

    /// <summary>
    /// Drag distance [px] that advances one notch on the side strips:
    /// a configurable percent of screen height (default 12%, see
    /// BveCabDisplaySettingsRuntime). At the default, a swipe covering
    /// about a third of the screen height moves about 3 notches
    /// instead of running to full notch as the old fixed 4.5% did.
    /// </summary>
    internal static float ComputeSwipeNotchDragDistance(
        float screenHeight, int swipeNotchDistancePercent)
    {
        int percent = BveCabDisplaySettingsRuntime
            .ClampSwipeNotchDistancePercent(swipeNotchDistancePercent);
        return Mathf.Max(24f, screenHeight * percent / 100f);
    }

    private static int CurrentSwipeNotchDistancePercent()
    {
        BveCabDisplaySettingsRuntime cabSettings =
            BveCabDisplaySettingsRuntime.Active;
        return cabSettings == null
            ? BveCabDisplaySettingsRuntime
                .DefaultSwipeNotchDistancePercent
            : cabSettings.SwipeNotchDistancePercent;
    }

    // ---- Stop position bar ----
    // Approach display range and overshoot latch range [m].
    internal const double StopBarApproachRangeMeters = 300.0;
    internal const double StopBarOvershootLatchMeters = 50.0;

    /// <summary>
    /// Marker position on the stop bar as a 0..1 fraction: centre is
    /// the stop target, left is still short of it, right is past it.
    /// s is the signed distance (positive = target ahead). The square
    /// root mapping over +/-300 m keeps the last metres readable
    /// while the approach from 300 m still moves the marker.
    /// </summary>
    internal static double StopBarMarkerFraction(double signedMeters)
    {
        if (double.IsNaN(signedMeters) || double.IsInfinity(signedMeters))
            return 0.5;
        double clamped = Math.Min(Math.Abs(signedMeters),
            StopBarApproachRangeMeters);
        double offset = Math.Sqrt(clamped / StopBarApproachRangeMeters) * 0.5;
        return signedMeters >= 0.0 ? 0.5 - offset : 0.5 + offset;
    }

    internal static string FormatStopBarDistanceMeters(double meters)
    {
        double value = Math.Abs(meters);
        if (double.IsNaN(value) || double.IsInfinity(value))
            return "--";
        return value >= 100.0
            ? value.ToString("0") : value.ToString("0.0");
    }

    internal static string StopBarStationName(BveRouteTimetableStop stop)
    {
        if (stop == null) return string.Empty;
        string name = (stop.StationName ?? string.Empty).Trim();
        return name.Length > 0 ? name : "駅" + stop.StationIndex;
    }

    private static int CurrentStopPositionBarMode()
    {
        BveCabDisplaySettingsRuntime cabSettings =
            BveCabDisplaySettingsRuntime.Active;
        return cabSettings == null
            ? BveCabDisplaySettingsRuntime.DefaultStopPositionBarMode
            : cabSettings.StopPositionBarMode;
    }

    private void HandleSideSlideInput()
    {
        if (!UsesWideControlLayout)
        {
            leftControlFingerId = -1;
            rightControlFingerId = -1;
            leftControlDragRemainder = 0f;
            rightControlDragRemainder = 0f;
            return;
        }
        // The slide zones cover the black bars beside the height-fitted
        // cab panel, so sliding anywhere on a bar works. When the panel
        // fills the width, a minimum overlay zone stays available.
        float fallbackLeftEdge = UsesLetterboxedWideLayout
            ? GameplayViewportLeft : Screen.width * 0.18f;
        float fallbackRightEdge = UsesLetterboxedWideLayout
            ? fallbackLeftEdge + GameplayViewportWidth
            : Screen.width - fallbackLeftEdge;
        Rect panelRect = new Rect();
        bool hasPanelRect = cabView &&
            TryComputePanel2Layout(out Texture2D ignoredBackground,
                out float ignoredScale, out float ignoredLeft,
                out float ignoredTop, out panelRect);
        float leftEdge, rightEdge;
        CalculateSideControlEdges(Screen.width, hasPanelRect, panelRect,
            fallbackLeftEdge, fallbackRightEdge,
            out leftEdge, out rightEdge);
        float notchDragDistance = ComputeSwipeNotchDragDistance(
            Screen.height, CurrentSwipeNotchDistancePercent());

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            bool isLeft = touch.fingerId == leftControlFingerId;
            bool isRight = touch.fingerId == rightControlFingerId;

            if (touch.phase == TouchPhase.Began)
            {
                if (touch.position.x < leftEdge && leftControlFingerId < 0)
                {
                    leftControlFingerId = touch.fingerId;
                    leftControlDragRemainder = 0f;
                    isLeft = true;
                }
                else if (touch.position.x > rightEdge && rightControlFingerId < 0)
                {
                    rightControlFingerId = touch.fingerId;
                    rightControlDragRemainder = 0f;
                    isRight = true;
                }
            }

            if (touch.phase == TouchPhase.Moved)
            {
                if (isLeft)
                {
                    leftControlDragRemainder += touch.deltaPosition.y;
                    while (leftControlDragRemainder >= notchDragDistance)
                    {
                        ChangePower(GetPowerNotchDeltaForSwipe(notchDragDistance));
                        leftControlDragRemainder -= notchDragDistance;
                    }
                    while (leftControlDragRemainder <= -notchDragDistance)
                    {
                        ChangePower(GetPowerNotchDeltaForSwipe(-notchDragDistance));
                        leftControlDragRemainder += notchDragDistance;
                    }
                }
                else if (isRight)
                {
                    rightControlDragRemainder += touch.deltaPosition.y;
                    while (rightControlDragRemainder >= notchDragDistance)
                    {
                        ChangeBrake(GetBrakeNotchDeltaForSwipe(notchDragDistance));
                        rightControlDragRemainder -= notchDragDistance;
                    }
                    while (rightControlDragRemainder <= -notchDragDistance)
                    {
                        ChangeBrake(GetBrakeNotchDeltaForSwipe(-notchDragDistance));
                        rightControlDragRemainder += notchDragDistance;
                    }
                }
            }

            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                if (isLeft)
                {
                    leftControlFingerId = -1;
                    leftControlDragRemainder = 0f;
                }
                if (isRight)
                {
                    rightControlFingerId = -1;
                    rightControlDragRemainder = 0f;
                }
            }
        }
    }

    /// <summary>
    /// Supplies live render/streaming diagnostics for the HUD. The summary
    /// is refreshed periodically instead of staying at its launch-time value.
    /// </summary>
    public void SetRenderDiagnosticsProvider(Func<string> provider)
    {
        renderDiagnosticsProvider = provider;
        renderDiagnosticsFrameCounter = 0;
    }

    public void Initialize(BveVehicleRuntimeController vehicleController,
        BvePanel2ConfigDocument panelConfig = null,
        IBveScenarioTree scenarioTree = null,
        string renderDiagnostics = null)
    {
        controller = vehicleController;
        renderDiagnosticsSummary = renderDiagnostics ?? string.Empty;
        placeholderTrainRenderer = controller == null ||
            controller.VehicleObject == null
            ? null : controller.VehicleObject.GetComponent<Renderer>();
        UpdatePlaceholderTrainVisibility();
        panel2Config = panelConfig != null && panelConfig.IsValid ? panelConfig : null;
        if (controller != null)
            controller.SetController(powerNotch, brakeNotch, direction);
        LoadPanel2Textures(scenarioTree);
        if (panelConfig != null && !panelConfig.IsValid &&
            panelConfig.Diagnostics != null)
        {
            int diagnosticCount = Math.Min(6, panelConfig.Diagnostics.Count);
            for (int i = 0; i < diagnosticCount; i++)
            {
                string message = panelConfig.Diagnostics[i];
                if (string.IsNullOrWhiteSpace(message)) continue;
                panelTextureDiagnostic +=
                    (panelTextureDiagnostic.Length == 0 ? string.Empty : "\n") +
                    message;
            }
            if (panelConfig.Diagnostics.Count > diagnosticCount)
                panelTextureDiagnostic += "\nほか " +
                    (panelConfig.Diagnostics.Count - diagnosticCount) + " 件";
        }
#if UNITY_2021_3_OR_NEWER
        BuildToolkitPanel();
        BuildToolkitHud();
        UpdateToolkitHud();
#endif
    }

    private void LoadPanel2Textures(IBveScenarioTree scenarioTree)
    {
        panelTextures.Clear();
        panelTextureDiagnostic = string.Empty;
        unavailablePanelSubjects.Clear();
        unavailablePanelSubjectsLine = string.Empty;
        for (int i = 0; i < ownedPanelTextures.Count; i++)
            if (ownedPanelTextures[i] != null)
                UnityEngine.Object.Destroy(ownedPanelTextures[i]);
        ownedPanelTextures.Clear();
        if (panel2Config == null) return;
        needleAngles = new double[panel2Config.Elements.Count];
        needleAngularVelocities = new double[panel2Config.Elements.Count];
        digitalGaugeTextures = new Texture2D[panel2Config.Elements.Count];
        digitalGaugePixelBuffers = new Color[panel2Config.Elements.Count][];
        digitalGaugeRenderedAngles = new double[panel2Config.Elements.Count];
        for (int i = 0; i < digitalGaugeRenderedAngles.Length; i++)
            digitalGaugeRenderedAngles[i] = double.NaN;
        for (int i = 0; i < panel2Config.Elements.Count; i++)
            if (panel2Config.Elements[i] != null)
                needleAngles[i] = panel2Config.Elements[i].InitialAngle;
        if (scenarioTree == null)
        {
            panelTextureDiagnostic = "Panel2.cfg の画像を読む Scenarios ツリーがありません。";
            return;
        }

        LoadPanelTexture(scenarioTree, panel2Config.DaytimeBackgroundPath,
            panel2Config.TransparentColor);
        LoadPanelTexture(scenarioTree, panel2Config.NighttimeBackgroundPath,
            panel2Config.TransparentColor);
        for (int i = 0; i < panel2Config.Elements.Count; i++)
        {
            BvePanel2Element element = panel2Config.Elements[i];
            if (element != null)
            {
                LoadPanelTexture(scenarioTree, element.DaytimeImagePath,
                    element.TransparentColor);
                LoadPanelTexture(scenarioTree, element.NighttimeImagePath,
                    element.TransparentColor);
            }
        }
    }

    private void LoadPanelTexture(IBveScenarioTree scenarioTree, string path,
        string transparentColor)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;
        string textureKey = BuildPanelTextureKey(path, transparentColor);
        if (panelTextures.ContainsKey(textureKey))
            return;
        try
        {
            byte[] bytes = scenarioTree.ReadAllBytes(path);
            Texture2D texture;
            string diagnostic;
            // Panel2 images need transparent-colour keying, which reads
            // pixels back; the default loader uploads non-readable and
            // GetPixels() throws, losing the whole panel background.
            if (BveXUnityTextureLoader.TryLoadReadable(
                    path, bytes, out texture, out diagnostic))
            {
                if (!string.IsNullOrEmpty(transparentColor) &&
                    transparentColor.Length == 6)
                {
                    Color[] pixels = texture.GetPixels();
                    int converted =
                        ApplyTransparentColorKey(pixels, transparentColor);
                    if (converted > 0)
                        texture.SetPixels(pixels);
                }
                // Keying is done; release the CPU copy.
                texture.Apply(false, true);
                panelTextures.Add(textureKey, texture);
                ownedPanelTextures.Add(texture);
            }
            else if (!string.IsNullOrEmpty(diagnostic))
                panelTextureDiagnostic += (panelTextureDiagnostic.Length == 0 ? "" : "\n") + diagnostic;
        }
        catch (Exception ex)
        {
            panelTextureDiagnostic += (panelTextureDiagnostic.Length == 0 ? "" : "\n") +
                "Panel2画像の読み込みに失敗: " + path + " (" + ex.Message + ")";
        }
    }

    private void OnDestroy()
    {
        for (int i = 0; i < ownedPanelTextures.Count; i++)
            if (ownedPanelTextures[i] != null)
                UnityEngine.Object.Destroy(ownedPanelTextures[i]);
        ownedPanelTextures.Clear();
        panelTextures.Clear();
        if (digitalGaugeTextures != null)
        {
            for (int i = 0; i < digitalGaugeTextures.Length; i++)
                if (digitalGaugeTextures[i] != null)
                    UnityEngine.Object.Destroy(digitalGaugeTextures[i]);
        }
        digitalGaugeTextures = null;
        digitalGaugePixelBuffers = null;
        digitalGaugeRenderedAngles = null;
#if UNITY_2021_3_OR_NEWER
        OnDestroyToolkitHud();
#endif
    }

#if !UNITY_2021_3_OR_NEWER
    private void UpdateToolkitHud() { }
#endif

    public void SetCamera(Camera camera)
    {
        followCamera = camera;
        if (followCamera != null)
            followCamera.transform.SetParent(transform, false);
        UpdateCameraViewport();
        UpdateCamera();
    }

    /// <summary>
    /// Keeps the generic preview body hidden when a real consist model is
    /// loaded. In cab view the preview body is hidden so it cannot block the
    /// driver's forward view from inside the vehicle.
    /// </summary>
    public void SetPlaceholderTrainVisible(bool visible)
    {
        placeholderTrainVisible = visible;
        UpdatePlaceholderTrainVisibility();
    }

    private void UpdatePlaceholderTrainVisibility()
    {
        if (placeholderTrainRenderer != null)
            placeholderTrainRenderer.enabled = placeholderTrainVisible && !cabView;
    }

    private void Update()
    {
        if (controller == null || controller.MotionState == null)
            return;

        // Pause freezes the simulation step and schedule clock without
        // changing the driver's selected notches or the current train pose.
        if (simulationPaused)
        {
            controller.SetAudioPaused(true);
#if UNITY_2021_3_OR_NEWER
            UpdateToolkitHud();
#endif
            return;
        }

#if UNITY_2021_3_OR_NEWER
        if (!settingsVisible)
#endif
            HandleSideSlideInput();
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
        {
            cabView = !cabView;
            UpdatePlaceholderTrainVisibility();
        }
        if (Input.GetKeyDown(KeyCode.A) && !controller.ConfirmAts())
            controller.ResetAts();
        if (Input.GetKeyDown(KeyCode.D))
            controller.ToggleDoors();
        if (Input.GetKeyDown(KeyCode.H))
            controller.SetHornHeld(true);
        if (Input.GetKeyUp(KeyCode.H))
            controller.SetHornHeld(false);

        controller.SetController(powerNotch, brakeNotch, direction);
        string diagnostic = string.Empty;
        simulationAccumulatorSeconds += Math.Max(0.0, (double)Time.deltaTime);
        double remainderSeconds;
        int substeps = PlanSimulationSubsteps(
            simulationAccumulatorSeconds, out remainderSeconds);
        simulationAccumulatorSeconds = remainderSeconds;
        bool stepped = false;
        for (int i = 0; i < substeps; i++)
        {
            if (!controller.Step(MaximumSimulationSubstepSeconds,
                    out diagnostic))
            {
                lastDiagnostic = diagnostic;
                simulationAccumulatorSeconds = 0.0;
                break;
            }
            stepped = true;
        }
        if (stepped)
        {
            double simulatedSeconds =
                substeps * MaximumSimulationSubstepSeconds;
            // Needle dynamics are simulation state, not GUI state. Advance them
            // exactly once per simulation frame instead of once per OnGUI event.
            for (int i = 0; i < substeps; i++)
                UpdatePanelNeedleMotion(MaximumSimulationSubstepSeconds);
            BveDayNightLightingRuntime clock = BveDayNightLightingRuntime.Active;
            if (clock != null && clock.ScheduleLinked)
                clock.AdvanceScheduleClock(simulatedSeconds);
        }
        UpdateCamera();
#if UNITY_2021_3_OR_NEWER
        UpdateToolkitHud();
#endif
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
        UpdateCameraViewport();
        if (followCamera == null || controller == null ||
            controller.CurrentPose == null)
            return;
        BveCabDisplaySettingsRuntime cabSettings =
            BveCabDisplaySettingsRuntime.Active;
        int shakePercent = cabSettings == null
            ? BveCabDisplaySettingsRuntime.DefaultCameraShakePercent
            : cabSettings.CameraShakePercent;
        Vector3 shakeOffset;
        float shakeRoll, shakePitch;
        ComputeCameraShake(
            controller.CurrentPose.TrackPosition,
            controller.MotionState == null ? 0.0 : controller.MotionState.SpeedMps,
            shakePercent, out shakeOffset, out shakeRoll, out shakePitch);
        if (cabView)
        {
            followCamera.transform.localPosition =
                new Vector3(0f, 2.15f, 2.8f) + shakeOffset;
            followCamera.transform.LookAt(transform.position + transform.forward * 35f + new Vector3(0f, 2.0f, 0f));
        }
        else
        {
            followCamera.transform.localPosition =
                new Vector3(0f, 8f, -17f) + shakeOffset * 0.3f;
            followCamera.transform.LookAt(transform.position + transform.forward * 10f + new Vector3(0f, 1.5f, 0f));
            shakeRoll *= 0.3f;
            shakePitch *= 0.3f;
        }
        if (shakeRoll != 0f || shakePitch != 0f)
            followCamera.transform.localRotation *=
                Quaternion.Euler(shakePitch, 0f, shakeRoll);
    }

    private void DrawTimetableNextStop(float viewportWidth)
    {
        BveWorldRuntime world = BveWorldRuntime.Active;
        if (world == null || world.Timetable == null ||
            controller == null || controller.CurrentPose == null)
            return;

        BveRouteTimetableStop nextStop = world.Timetable.FindNextStop(
            controller.CurrentPose.TrackPosition,
            controller.LastTravelDirection);
        if (nextStop == null)
            return;

        float panelWidth = (float)Math.Max(80.0,
            Math.Min(320.0, (double)viewportWidth - 16.0));
        GUI.Box(new Rect(8f, 110f, panelWidth, 68f), "次駅・時刻表");
        double distance = Math.Abs(
            nextStop.TrackPosition - controller.CurrentPose.TrackPosition);
        string arrival = nextStop.HasArrivalTime
            ? BveDayNightLightingRuntime.FormatTime(nextStop.ArrivalTimeHours)
            : "--:--";
        string departure = nextStop.HasDepartureTime
            ? BveDayNightLightingRuntime.FormatTime(nextStop.DepartureTimeHours)
            : "--:--";
        string stationLabel = string.IsNullOrEmpty(nextStop.StationName)
            ? "駅 " + nextStop.StationIndex
            : nextStop.StationName;
        string stationKind = nextStop.IsPassThrough
            ? "通過"
            : (nextStop.IsTerminal ? "終着" : "停車");
        GUI.Label(new Rect(16f, 132f, panelWidth - 16f, 22f),
            stationLabel + " [" + stationKind + "]  " +
            distance.ToString("0") + "m  着 " + arrival + "  発 " + departure);

        BveDayNightLightingRuntime clock = BveDayNightLightingRuntime.Active;
        if (clock != null)
        {
            string status = "運転時計 " +
                BveDayNightLightingRuntime.FormatTime(clock.TimeOfDayHours);
            bool closeToStation = distance <= 100.0;
            bool hasScheduledTime = nextStop.HasArrivalTime ||
                nextStop.HasDepartureTime;
            if (closeToStation && hasScheduledTime)
            {
                float scheduledHours = nextStop.HasArrivalTime
                    ? nextStop.ArrivalTimeHours : nextStop.DepartureTimeHours;
                double deviation = BveRouteTimetableParser.GetScheduleDeviationSeconds(
                    clock.TimeOfDayHours, scheduledHours);
                if (Math.Abs(deviation) < 60.0)
                    status = "到着時刻差：定時";
                else
                {
                    int minutes = (int)Math.Round(Math.Abs(deviation) / 60.0);
                    status = deviation > 0.0
                        ? "到着時刻差：遅れ " + minutes + "分"
                        : "到着時刻差：早着 " + minutes + "分";
                }
            }
            GUI.Label(new Rect(16f, 154f, panelWidth - 16f, 20f), status);
        }
    }

    private void DrawCabInstrumentPanel()
    {
        // Panel2 elements are independent of the optional background bitmap.
        // Render needles, lamps and digital gauges on the transparent cab view
        // when the config defines elements but has no background image.
        Texture2D background;
        float scale, left, top;
        Rect panelRect;
        if (TryComputePanel2Layout(out background, out scale, out left,
            out top, out panelRect))
        {
            DrawLoadedPanel2(background, IsPanelNightTime(), scale, left,
                top, panelRect);
#if UNITY_2021_3_OR_NEWER
            // Normally the panel diagnostic rides in the wrapped status
            // label on the left black bar; only draw it here if the
            // UI Toolkit HUD failed to build.
            if (toolkitStatusLabel == null &&
                !string.IsNullOrEmpty(panelTextureDiagnostic))
                DrawDiagnosticBoxOnBlackBar(panelTextureDiagnostic,
                    panelRect.x);
#endif
            return;
        }

        float panelWidth = Screen.width - 16f;
        if (panelWidth > 340f) panelWidth = 340f;
        float panelX = (Screen.width - panelWidth) * 0.5f;
        float panelY = Screen.height - 224f;
        double speedMps = controller.MotionState.SpeedMps;
        if (speedMps < 0.0) speedMps = -speedMps;
        float speedKmh = (float)(speedMps * 3.6);
        string panelTitle = panel2Config == null
            ? "運転台計器（基本表示）"
            : "運転台計器（Panel2画像未読込）";
        bool hasPanelDiagnostic =
            !string.IsNullOrEmpty(panelTextureDiagnostic);
        GUI.Box(new Rect(panelX, panelY, panelWidth,
            hasPanelDiagnostic ? 206f : 154f), panelTitle);
        GUI.Label(new Rect(panelX + 10f, panelY + 22f, panelWidth - 20f, 20f),
            "速度計  " + FormatInstrumentValue(speedKmh, "km/h", 160f));
        GUI.Label(new Rect(panelX + 10f, panelY + 42f, panelWidth - 20f, 18f),
            "速度  " + BuildInstrumentBar(speedKmh, 160f) +
            "  " + speedKmh.ToString("0.0") + " km/h");
        double signedCurrent;
        string currentText = TryGetSignedPanelCurrent(
            controller.HasPowerCurrent, controller.PowerCurrentA,
            controller.HasBrakeCurrent, controller.BrakeCurrentA,
            controller.HasCurrentTelemetrySource, out signedCurrent)
            ? "電流 " + signedCurrent.ToString("0") + " A"
            : "電流 --";
        GUI.Label(new Rect(panelX + 10f, panelY + 60f, panelWidth - 20f, 18f), currentText);
        string accelerationText = controller.HasMotionTelemetry
            ? "加速度 " + controller.LongitudinalAccelerationMps2.ToString("+0.00;-0.00;0.00") + " m/s²"
            : "加速度 --";
        string brakeForceText = controller.HasBrakeForceTelemetry
            ? "制動力 " + (controller.BrakeForceN / 1000.0).ToString("0.0") + " kN"
            : "制動力 --";
        GUI.Label(new Rect(panelX + 10f, panelY + 78f, panelWidth - 20f, 16f),
            accelerationText + "   " + brakeForceText);
        GUI.Label(new Rect(panelX + 10f, panelY + 96f, panelWidth - 20f, 18f),
            BuildAirBrakePressureStatusLine("bc", "bp", "mr"));
        GUI.Label(new Rect(panelX + 10f, panelY + 114f, panelWidth - 20f, 18f),
            BuildAirBrakePressureStatusLine("sap", "er", null));
        if (panel2Config != null)
            GUI.Label(new Rect(panelX + 10f, panelY + 134f, panelWidth - 20f, 16f),
                "Panel2要素 " + panel2Config.Elements.Count + " 件 / X解像度 " +
                panel2Config.Width);
        // Keep the fallback reason inside the dark box: drawn below it,
        // white text was invisible over bright scenery.
        if (hasPanelDiagnostic)
            GUI.Label(new Rect(panelX + 10f, panelY + 150f,
                panelWidth - 20f, 52f), panelTextureDiagnostic);
    }

    private string BuildAirBrakePressureStatusLine(
        string first, string second, string third)
    {
        string line = FormatAirBrakePressure(first);
        if (!string.IsNullOrEmpty(second))
            line += "   " + FormatAirBrakePressure(second);
        if (!string.IsNullOrEmpty(third))
            line += "   " + FormatAirBrakePressure(third);
        return line;
    }

    private string FormatAirBrakePressure(string subject)
    {
        double pressure;
        if (controller == null ||
            !controller.TryGetAirBrakePressureKPa(subject, out pressure))
            return subject.ToUpperInvariant() + " --";
        return subject.ToUpperInvariant() + " " +
            pressure.ToString("0.0") + " kPa";
    }

    private static bool IsPanelNightTime()
    {
        BveDayNightLightingRuntime clock = BveDayNightLightingRuntime.Active;
        if (clock == null) return false;
        float hour = clock.TimeOfDayHours;
        return hour < 6f || hour >= 18f;
    }

    private static string SelectPanelImage(string daytimePath,
        string nighttimePath, bool nightMode)
    {
        if (nightMode && !string.IsNullOrEmpty(nighttimePath))
            return nighttimePath;
        return daytimePath ?? string.Empty;
    }

    /// <summary>
    /// Computes the on-screen Panel2 layout in full-screen coordinates.
    /// The panel's visible rectangle (Left/Right/Top/Bottom in Panel2.cfg,
    /// the scroll-limit region) is fitted to the screen height at the
    /// default 100% size, so its top and bottom edges align with the
    /// screen and it is centred horizontally. The background bitmap often
    /// has transparent padding outside that rectangle (for example a
    /// 2048x2048 image whose cab content ends at y=1494); fitting the
    /// whole bitmap or the Resolution coordinate space instead left the
    /// cab floating in the middle with scenery showing below and beside
    /// it. Without a valid visible rectangle the whole background image
    /// (or, with no image, the Resolution coordinate space) is fitted.
    /// </summary>
    private bool TryComputePanel2Layout(out Texture2D background,
        out float scale, out float left, out float top, out Rect panelRect)
    {
        background = null;
        scale = left = top = 0f;
        panelRect = new Rect();
        if (panel2Config == null)
            return false;
        string backgroundPath = SelectPanelImage(
            panel2Config.DaytimeBackgroundPath,
            panel2Config.NighttimeBackgroundPath, IsPanelNightTime());
        if (!string.IsNullOrEmpty(backgroundPath))
        {
            string backgroundKey = BuildPanelTextureKey(backgroundPath,
                panel2Config.TransparentColor);
            panelTextures.TryGetValue(backgroundKey, out background);
        }
        if (background == null && panel2Config.Elements.Count == 0)
            return false;

        double viewLeft, viewTop, viewRight, viewBottom;
        if (IsFinitePanelValue(panel2Config.Left) &&
            IsFinitePanelValue(panel2Config.Right) &&
            IsFinitePanelValue(panel2Config.Top) &&
            IsFinitePanelValue(panel2Config.Bottom) &&
            panel2Config.Right > panel2Config.Left &&
            panel2Config.Bottom > panel2Config.Top &&
            panel2Config.Right - panel2Config.Left <= 16384.0 &&
            panel2Config.Bottom - panel2Config.Top <= 16384.0)
        {
            viewLeft = panel2Config.Left;
            viewTop = panel2Config.Top;
            viewRight = panel2Config.Right;
            viewBottom = panel2Config.Bottom;
        }
        else if (background != null && background.width > 0 &&
            background.height > 0)
        {
            viewLeft = 0.0;
            viewTop = 0.0;
            viewRight = background.width;
            viewBottom = background.height;
        }
        else
        {
            // No visible rectangle and no base image: fit the Resolution
            // coordinate space, deriving its height from the viewport
            // aspect (or the explicit compatibility height) as before.
            double resolutionHeight = panel2Config.HasExplicitResolutionHeight
                ? panel2Config.Height
                : panel2Config.Width * (double)Screen.height /
                    Math.Max(1.0, (double)GameplayViewportWidth);
            if (!IsFinitePanelValue(resolutionHeight) ||
                resolutionHeight <= 0.0 || resolutionHeight > 16384.0 ||
                panel2Config.Width <= 0)
                return false;
            viewLeft = 0.0;
            viewTop = 0.0;
            viewRight = panel2Config.Width;
            viewBottom = resolutionHeight;
        }

        BveCabDisplaySettingsRuntime cabSettings =
            BveCabDisplaySettingsRuntime.Active;
        float userScale = cabSettings == null ? 1f
            : cabSettings.PanelScalePercent / 100f;
        float offsetX = cabSettings == null ? 0f
            : cabSettings.PanelOffsetXPercent / 100f * Screen.width;
        float offsetY = cabSettings == null ? 0f
            : cabSettings.PanelOffsetYPercent / 100f * Screen.height;
        return TryCalculatePanel2HeightFitLayout(
            Screen.width, Screen.height,
            viewLeft, viewTop, viewRight, viewBottom,
            userScale, offsetX, offsetY,
            out scale, out left, out top, out panelRect);
    }

    private void DrawLoadedPanel2(Texture2D background, bool nightMode,
        float scale, float left, float top, Rect panelRect)
    {
        if (panel2Config == null)
            return;
        // Hide the scenery outside the panel rectangle behind black bars;
        // the slide strips and diagnostics sit on those bars. The panel
        // itself is clipped to its visible rectangle so bitmap padding
        // outside Left/Right/Top/Bottom cannot spill onto the bars.
        DrawPanelBlackBars(panelRect);
        GUI.BeginGroup(panelRect);
        float localLeft = left - panelRect.x;
        float localTop = top - panelRect.y;
        if (background != null)
        {
            GUI.DrawTexture(new Rect(localLeft, localTop,
                background.width * scale, background.height * scale),
                background);
        }
        left = localLeft;
        top = localTop;

        var order = new List<int>();
        for (int i = 0; i < panel2Config.Elements.Count; i++)
            order.Add(i);
        order.Sort(delegate(int a, int b)
        {
            return panel2Config.Elements[a].Layer.CompareTo(
                panel2Config.Elements[b].Layer);
        });

        for (int orderIndex = 0; orderIndex < order.Count; orderIndex++)
        {
            int elementIndex = order[orderIndex];
            BvePanel2Element element = panel2Config.Elements[elementIndex];
            if (element == null)
                continue;
            double subjectValue;
            if (!TryGetPanelSubjectValue(element.Subject, out subjectValue))
                continue;
            if (element.Type == BvePanel2ElementType.DigitalGauge)
            {
                DrawPanel2DigitalGauge(elementIndex, element, left, top, scale,
                    subjectValue);
                continue;
            }

            string imagePath = SelectPanelImage(element.DaytimeImagePath,
                element.NighttimeImagePath, nightMode);
            if (string.IsNullOrEmpty(imagePath))
                continue;
            Texture2D texture;
            string textureKey = BuildPanelTextureKey(imagePath,
                element.TransparentColor);
            if (!panelTextures.TryGetValue(textureKey, out texture) || texture == null)
                continue;

            if (element.Type == BvePanel2ElementType.PilotLamp)
            {
                if (subjectValue >= 1.0)
                {
                    float x = left + (float)element.LocationX * scale;
                    float y = top + (float)element.LocationY * scale;
                    GUI.DrawTexture(new Rect(x, y, texture.width * scale,
                        texture.height * scale), texture);
                }
            }
            else if (element.Type == BvePanel2ElementType.Needle)
            {
                DrawPanel2Needle(elementIndex, element, texture, left, top, scale,
                    subjectValue);
            }
            else if (element.Type == BvePanel2ElementType.DigitalNumber)
            {
                DrawPanel2DigitalNumber(element, texture, left, top, scale,
                    subjectValue);
            }
        }
        GUI.EndGroup();
    }

    private static void DrawPanelBlackBars(Rect panelRect)
    {
        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 1f);
        if (panelRect.x > 0f)
            GUI.DrawTexture(new Rect(0f, 0f, panelRect.x, Screen.height),
                Texture2D.whiteTexture);
        float rightBarX = panelRect.x + panelRect.width;
        if (rightBarX < Screen.width)
            GUI.DrawTexture(new Rect(rightBarX, 0f,
                Screen.width - rightBarX, Screen.height),
                Texture2D.whiteTexture);
        if (panelRect.y > 0f)
            GUI.DrawTexture(new Rect(panelRect.x, 0f, panelRect.width,
                panelRect.y), Texture2D.whiteTexture);
        float bottomBarY = panelRect.y + panelRect.height;
        if (bottomBarY < Screen.height)
            GUI.DrawTexture(new Rect(panelRect.x, bottomBarY,
                panelRect.width, Screen.height - bottomBarY),
                Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    // IMGUI diagnostic box anchored to the bottom of the left black bar,
    // wrapped to the bar width so numbers are not cut off. Used by the
    // non-UI-Toolkit fallback and if the toolkit HUD failed to build.
    private void DrawDiagnosticBoxOnBlackBar(string text, float leftBarWidth)
    {
        if (string.IsNullOrEmpty(text))
            return;
        float width = CalculateDiagnosticWidthPixels(Screen.width,
            leftBarWidth);
        string wrapped = WrapDiagnosticText(text,
            Math.Max(12f, (width - 20f) / 12f));
        int lineCount = 1;
        for (int i = 0; i < wrapped.Length; i++)
            if (wrapped[i] == '\n') lineCount++;
        float height = lineCount * 17f + 14f;
        Rect box = new Rect(8f, Screen.height - height - 10f, width, height);
        Color previousColor = GUI.color;
        GUI.color = new Color(0.02f, 0.035f, 0.05f, 0.85f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.wordWrap = true;
        GUI.Label(new Rect(box.x + 8f, box.y + 6f, width - 16f,
            height - 10f), wrapped, style);
        GUI.color = previousColor;
    }

    private void UpdatePanelNeedleMotion(double deltaTimeSeconds)
    {
        if (panel2Config == null || needleAngles == null ||
            needleAngularVelocities == null || controller == null ||
            controller.MotionState == null)
            return;
        double dt = Math.Max(0.0, Math.Min(0.05, deltaTimeSeconds));
        for (int i = 0; i < panel2Config.Elements.Count; i++)
        {
            BvePanel2Element element = panel2Config.Elements[i];
            if (element == null || element.Type != BvePanel2ElementType.Needle ||
                element.Maximum <= element.Minimum)
                continue;
            double value;
            if (!TryGetPanelSubjectValue(element.Subject, out value))
                continue;
            double ratio = (value - element.Minimum) /
                (element.Maximum - element.Minimum);
            if (element.StopPin)
                ratio = Math.Max(0.0, Math.Min(1.0, ratio));
            double targetAngle = element.InitialAngle +
                (element.LastAngle - element.InitialAngle) * ratio;
            if (element.HasNaturalFrequency && element.HasDampingRatio)
            {
                IntegrateDampedNeedle(
                    ref needleAngles[i], ref needleAngularVelocities[i],
                    targetAngle, element.NaturalFrequency,
                    element.DampingRatio, dt);
            }
            else
            {
                needleAngles[i] = targetAngle;
                needleAngularVelocities[i] = 0.0;
            }
        }
    }

    /// <summary>
    /// Advances a panel needle with the exact solution of a damped
    /// second-order response over one fixed target interval. This avoids the
    /// explicit-Euler instability that made high NaturalFreq needles vibrate
    /// or diverge at mobile frame intervals.
    /// </summary>
    internal static bool IntegrateDampedNeedle(
        ref double angle, ref double angularVelocity, double targetAngle,
        double naturalFrequency, double dampingRatio, double deltaTimeSeconds)
    {
        if (!IsFinitePanelValue(angle) ||
            !IsFinitePanelValue(angularVelocity) ||
            !IsFinitePanelValue(targetAngle) ||
            !IsFinitePanelValue(naturalFrequency) ||
            !IsFinitePanelValue(dampingRatio) ||
            !IsFinitePanelValue(deltaTimeSeconds) ||
            naturalFrequency <= 0.0 || dampingRatio < 0.0 ||
            deltaTimeSeconds < 0.0)
            return false;
        if (deltaTimeSeconds == 0.0)
            return true;

        double dt = Math.Min(0.05, deltaTimeSeconds);
        double omega = naturalFrequency;
        // A corrupt or extreme config should not overflow the trigonometric
        // and exponential terms or inject NaN into the rendered needle.
        if (omega > 10000.0 || dampingRatio > 1000.0)
            return false;

        double displacement = angle - targetAngle;
        double nextDisplacement;
        double nextVelocity;

        if (dampingRatio < 1.0 - 1e-8)
        {
            double dampedFrequency = omega *
                Math.Sqrt(1.0 - dampingRatio * dampingRatio);
            double phase = dampedFrequency * dt;
            double decay = Math.Exp(-dampingRatio * omega * dt);
            double sine = Math.Sin(phase);
            double cosine = Math.Cos(phase);
            double coefficient = (angularVelocity +
                dampingRatio * omega * displacement) / dampedFrequency;
            double wave = displacement * cosine + coefficient * sine;
            nextDisplacement = decay * wave;
            nextVelocity = decay * (
                -dampingRatio * omega * wave +
                -displacement * dampedFrequency * sine +
                coefficient * dampedFrequency * cosine);
        }
        else if (dampingRatio <= 1.0 + 1e-8)
        {
            double coefficient = angularVelocity + omega * displacement;
            double decay = Math.Exp(-omega * dt);
            nextDisplacement = decay *
                (displacement + coefficient * dt);
            nextVelocity = decay *
                (angularVelocity - omega * coefficient * dt);
        }
        else
        {
            double root = Math.Sqrt(dampingRatio * dampingRatio - 1.0);
            double rateSlow = -omega / (dampingRatio + root);
            double rateFast = -omega * (dampingRatio + root);
            double denominator = rateSlow - rateFast;
            if (Math.Abs(denominator) < 1e-12)
                return false;
            double slowCoefficient =
                (angularVelocity - rateFast * displacement) / denominator;
            double fastCoefficient =
                (rateSlow * displacement - angularVelocity) / denominator;
            double slowDecay = Math.Exp(rateSlow * dt);
            double fastDecay = Math.Exp(rateFast * dt);
            nextDisplacement = slowCoefficient * slowDecay +
                fastCoefficient * fastDecay;
            nextVelocity = slowCoefficient * rateSlow * slowDecay +
                fastCoefficient * rateFast * fastDecay;
        }

        double newAngle = targetAngle + nextDisplacement;
        if (!IsFinitePanelValue(newAngle) ||
            !IsFinitePanelValue(nextVelocity))
            return false;
        angle = newAngle;
        angularVelocity = nextVelocity;
        return true;
    }

    internal static bool TryCalculatePanel2ImageLayout(
        float viewportWidth, float viewportHeight,
        int imageWidth, int imageHeight,
        double resolutionWidth, double resolutionHeight,
        double centerX, double centerY,
        out float scale, out float left, out float top)
    {
        scale = left = top = 0f;
        if (viewportWidth <= 0f || viewportHeight <= 0f ||
            imageWidth <= 0 || imageHeight <= 0 ||
            !IsFinitePanelValue(resolutionWidth) ||
            !IsFinitePanelValue(resolutionHeight) ||
            resolutionWidth <= 0.0 || resolutionHeight <= 0.0 ||
            !IsFinitePanelValue(centerX) || !IsFinitePanelValue(centerY))
            return false;

        // Fit the configured Panel2 coordinate space inside the available
        // viewport without stretching the instrument artwork.
        double scaleX = viewportWidth / resolutionWidth;
        double scaleY = viewportHeight / resolutionHeight;
        double calculatedScale = Math.Min(scaleX, scaleY);
        double calculatedLeft = (viewportWidth - resolutionWidth * calculatedScale) * 0.5;
        double calculatedTop = (viewportHeight - resolutionHeight * calculatedScale) * 0.5;
        calculatedLeft += (resolutionWidth * 0.5 - centerX) * calculatedScale;
        calculatedTop += (resolutionHeight * 0.5 - centerY) * calculatedScale;
        if (!IsFinitePanelValue(calculatedScale) ||
            calculatedScale <= 0.0 || calculatedScale > float.MaxValue ||
            !IsFinitePanelValue(calculatedLeft) ||
            !IsFinitePanelValue(calculatedTop) ||
            calculatedLeft < -float.MaxValue || calculatedLeft > float.MaxValue ||
            calculatedTop < -float.MaxValue || calculatedTop > float.MaxValue)
            return false;
        scale = (float)calculatedScale;
        left = (float)calculatedLeft;
        top = (float)calculatedTop;
        return true;
    }

    /// <summary>
    /// Panel2 layout fitted to the screen height: at the default 100%
    /// size the visible panel rectangle's top and bottom edges align
    /// exactly with the screen, centred horizontally. The user's
    /// size/position preferences adjust from that default. Returns the
    /// panel-coordinate origin (left/top) and the visible rectangle in
    /// screen coordinates (panelRect); everything outside panelRect is
    /// covered by black bars.
    /// </summary>
    internal static bool TryCalculatePanel2HeightFitLayout(
        float screenWidth, float screenHeight,
        double viewLeft, double viewTop, double viewRight, double viewBottom,
        float userScale, float offsetX, float offsetY,
        out float scale, out float left, out float top, out Rect panelRect)
    {
        scale = left = top = 0f;
        panelRect = new Rect();
        if (screenWidth <= 0f || screenHeight <= 0f ||
            !IsFinitePanelValue(viewLeft) ||
            !IsFinitePanelValue(viewTop) ||
            !IsFinitePanelValue(viewRight) ||
            !IsFinitePanelValue(viewBottom) ||
            viewRight <= viewLeft || viewBottom <= viewTop ||
            float.IsNaN(userScale) || float.IsInfinity(userScale) ||
            userScale <= 0f ||
            float.IsNaN(offsetX) || float.IsInfinity(offsetX) ||
            float.IsNaN(offsetY) || float.IsInfinity(offsetY))
            return false;
        double viewWidth = viewRight - viewLeft;
        double viewHeight = viewBottom - viewTop;
        double calculatedScale = screenHeight / viewHeight * userScale;
        double rectWidth = viewWidth * calculatedScale;
        double rectHeight = viewHeight * calculatedScale;
        double rectX = (screenWidth - rectWidth) * 0.5 + offsetX;
        double rectY = (screenHeight - rectHeight) * 0.5 + offsetY;
        double calculatedLeft = rectX - viewLeft * calculatedScale;
        double calculatedTop = rectY - viewTop * calculatedScale;
        if (!IsFinitePanelValue(calculatedScale) ||
            calculatedScale <= 0.0 || calculatedScale > float.MaxValue ||
            !IsFinitePanelValue(rectX) || !IsFinitePanelValue(rectY) ||
            !IsFinitePanelValue(rectWidth) ||
            !IsFinitePanelValue(rectHeight) ||
            !IsFinitePanelValue(calculatedLeft) ||
            !IsFinitePanelValue(calculatedTop))
            return false;
        scale = (float)calculatedScale;
        left = (float)calculatedLeft;
        top = (float)calculatedTop;
        panelRect = new Rect((float)rectX, (float)rectY,
            (float)rectWidth, (float)rectHeight);
        return true;
    }

    /// <summary>
    /// Slide-control zones beside the panel: each zone covers its black
    /// bar, with a minimum overlay width when the panel fills the screen
    /// width and a cap so the centre of the panel stays touch-safe.
    /// </summary>
    internal static void CalculateSideControlEdges(
        float screenWidth, bool hasPanelRect, Rect panelRect,
        float fallbackLeftEdge, float fallbackRightEdge,
        out float leftEdge, out float rightEdge)
    {
        leftEdge = fallbackLeftEdge;
        rightEdge = fallbackRightEdge;
        if (!hasPanelRect || screenWidth <= 0f || panelRect.width <= 0f)
            return;
        float minimumEdge = screenWidth * 0.14f;
        float maximumEdge = screenWidth * 0.45f;
        leftEdge = Mathf.Clamp(panelRect.x, minimumEdge, maximumEdge);
        float rightBarWidth = screenWidth - (panelRect.x + panelRect.width);
        rightEdge = screenWidth -
            Mathf.Clamp(rightBarWidth, minimumEdge, maximumEdge);
    }

    /// <summary>
    /// Diagnostic label width in screen pixels: the left black bar when
    /// it is wide enough, otherwise a readable overlay width, so wrapped
    /// diagnostic numbers are never cut off at the screen edge.
    /// </summary>
    internal static float CalculateDiagnosticWidthPixels(
        float screenWidth, float leftBarWidth)
    {
        if (screenWidth <= 0f)
            return 0f;
        float width = Mathf.Clamp(leftBarWidth - 16f, 300f, 620f);
        return Math.Min(width, Math.Max(120f, screenWidth - 24f));
    }

    /// <summary>
    /// Wraps diagnostic text to a weighted width (full-width glyph = 1,
    /// half-width = 0.55), preferring breaks after separators so tokens
    /// such as "mainTextureなし材質 12/345" stay on one line.
    /// </summary>
    internal static string WrapDiagnosticText(string text,
        float maxWidthUnits)
    {
        if (string.IsNullOrEmpty(text) || maxWidthUnits < 8f)
            return text ?? string.Empty;
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        var wrapped = new System.Text.StringBuilder();
        for (int i = 0; i < lines.Length; i++)
        {
            if (wrapped.Length > 0)
                wrapped.Append('\n');
            AppendWrappedDiagnosticLine(wrapped, lines[i], maxWidthUnits);
        }
        return wrapped.ToString();
    }

    private static void AppendWrappedDiagnosticLine(
        System.Text.StringBuilder wrapped, string line, float maxWidthUnits)
    {
        int start = 0;
        while (start < line.Length)
        {
            float width = 0f;
            int lastBreak = -1;
            int index = start;
            while (index < line.Length)
            {
                float charWidth = line[index] < 0x1100 ? 0.55f : 1f;
                if (width + charWidth > maxWidthUnits && index > start)
                    break;
                width += charWidth;
                index++;
                char c = line[index - 1];
                if (c == ' ' || c == ',' || c == '、' || c == '。' ||
                    c == ';' || c == ':')
                    lastBreak = index;
            }
            if (index >= line.Length)
            {
                wrapped.Append(line, start, line.Length - start);
                return;
            }
            int breakAt = lastBreak > start + (index - start) / 3
                ? lastBreak : index;
            wrapped.Append(line, start, breakAt - start);
            wrapped.Append('\n');
            start = breakAt;
            while (start < line.Length && line[start] == ' ')
                start++;
        }
    }

    /// <summary>
    /// Distance-based cab shake: rail-joint thumps every 25 m plus layered
    /// vibration, scaled by speed and the user's strength setting.
    /// Strength 0 (or standstill) returns exactly zero.
    /// </summary>
    internal static void ComputeCameraShake(
        double trackPositionMeters, double speedMps, int strengthPercent,
        out Vector3 offset, out float rollDegrees, out float pitchDegrees)
    {
        offset = Vector3.zero;
        rollDegrees = 0f;
        pitchDegrees = 0f;
        if (strengthPercent <= 0 || speedMps <= 0.05 ||
            double.IsNaN(trackPositionMeters) ||
            double.IsInfinity(trackPositionMeters))
            return;
        double strength = Math.Min(100, strengthPercent) / 100.0;
        double speedFactor = Math.Min(1.0, Math.Abs(speedMps) / 22.0);
        double amount = strength * speedFactor;
        double pos = trackPositionMeters;
        double vertical =
            Math.Sin(pos * 2.0 * Math.PI / 12.5) * 0.012 +
            Math.Sin(pos * 2.0 * Math.PI / 6.3 + 1.7) * 0.008 +
            Math.Sin(pos * 2.0 * Math.PI / 3.1 + 0.6) * 0.004;
        // Joint thump: decaying dip after each 25 m rail joint, with a
        // second smaller dip for the trailing bogie about 14 m later.
        double phase = pos - Math.Floor(pos / 25.0) * 25.0;
        vertical -= JointDip(phase) * 0.02 + JointDip(phase - 14.0) * 0.014;
        double lateral =
            Math.Sin(pos * 2.0 * Math.PI / 17.0 + 0.9) * 0.010 +
            Math.Sin(pos * 2.0 * Math.PI / 7.7 + 2.4) * 0.005;
        offset = new Vector3(
            (float)(lateral * amount),
            (float)(vertical * amount), 0f);
        rollDegrees = (float)((
            Math.Sin(pos * 2.0 * Math.PI / 21.0 + 0.4) * 0.35 +
            Math.Sin(pos * 2.0 * Math.PI / 9.0 + 2.0) * 0.18) * amount);
        pitchDegrees = (float)((
            Math.Sin(pos * 2.0 * Math.PI / 12.5 + 1.2) * 0.12) * amount);
    }

    private static double JointDip(double phaseMeters)
    {
        if (phaseMeters < 0.0 || phaseMeters > 6.0) return 0.0;
        return Math.Exp(-phaseMeters * 1.1) *
            Math.Sin(phaseMeters * Math.PI / 1.5);
    }

    // Compatibility overload for older callers that only supplied a width.
    internal static bool TryCalculatePanel2ImageLayout(
        float viewportWidth, float viewportHeight,
        int imageWidth, int imageHeight,
        double resolution, double centerX, double centerY,
        out float scale, out float left, out float top)
    {
        double height = viewportWidth > 0f
            ? resolution * viewportHeight / viewportWidth : resolution;
        return TryCalculatePanel2ImageLayout(
            viewportWidth, viewportHeight, imageWidth, imageHeight,
            resolution, height, centerX, centerY,
            out scale, out left, out top);
    }

    private static bool IsFinitePanelValue(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private void DrawPanel2Needle(int index, BvePanel2Element element,
        Texture2D texture, float panelLeft, float panelTop, float scale,
        double value)
    {
        if (needleAngles == null || index < 0 || index >= needleAngles.Length)
            return;

        // An omitted Origin uses the center of the needle bitmap. A
        // zero-initialized (0,0) origin incorrectly made needles rotate around
        // their upper-left corner and displaced every gauge.
        double sourceOriginX = element.HasOrigin
            ? element.OriginX : texture.width * 0.5;
        double sourceOriginY = element.HasOrigin
            ? element.OriginY : texture.height * 0.5;
        float radiusScale = 1f;
        if (element.Radius > 0.0 && sourceOriginY > 0.0)
            radiusScale = (float)(element.Radius / sourceOriginY);
        float imageScale = scale * radiusScale;
        float centerX = panelLeft + (float)element.LocationX * scale;
        float centerY = panelTop + (float)element.LocationY * scale;
        float originX = (float)sourceOriginX * imageScale;
        float originY = (float)sourceOriginY * imageScale;
        Rect imageRect = new Rect(centerX - originX, centerY - originY,
            texture.width * imageScale, texture.height * imageScale);
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        try
        {
            GUI.color = ParsePanelColor(element.Color);
            GUIUtility.RotateAroundPivot((float)needleAngles[index],
                new Vector2(centerX, centerY));
            GUI.DrawTexture(imageRect, texture);
        }
        finally
        {
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }
    }

    private void DrawPanel2DigitalGauge(int index, BvePanel2Element element,
        float panelLeft, float panelTop, float scale, double value)
    {
        Texture2D texture = UpdateDigitalGaugeTexture(index, element, value);
        if (texture == null)
            return;
        float radius = (float)(Math.Abs(element.Radius) * scale);
        float centerX = panelLeft + (float)element.LocationX * scale;
        float centerY = panelTop + (float)element.LocationY * scale;
        GUI.DrawTexture(new Rect(centerX - radius, centerY - radius,
            radius * 2f, radius * 2f), texture);
    }

    // Shared by the IMGUI fallback and the UI Toolkit panel: renders the
    // digital-gauge arc into a cached texture, regenerating only when the
    // displayed angle moves.
    private Texture2D UpdateDigitalGaugeTexture(int index,
        BvePanel2Element element, double value)
    {
        if (element == null || element.Radius == 0.0 ||
            digitalGaugeTextures == null || digitalGaugePixelBuffers == null ||
            index < 0 || index >= digitalGaugeTextures.Length)
            return null;

        double steppedValue = QuantizeDigitalGaugeValue(value, element.Step);
        double ratio = (steppedValue - element.Minimum) /
            (element.Maximum - element.Minimum);
        ratio = Math.Max(0.0, Math.Min(1.0, ratio));
        double currentAngle = element.InitialAngle +
            (element.LastAngle - element.InitialAngle) * ratio;
        double lastAngle = element.LastAngle;
        if (element.Radius < 0.0)
        {
            currentAngle += 180.0;
            lastAngle += 180.0;
        }

        Texture2D texture = digitalGaugeTextures[index];
        const int textureSize = 128;
        if (texture == null)
        {
            texture = new Texture2D(textureSize, textureSize,
                TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            digitalGaugeTextures[index] = texture;
        }

        if (double.IsNaN(digitalGaugeRenderedAngles[index]) ||
            Math.Abs(currentAngle - digitalGaugeRenderedAngles[index]) >= 0.2)
        {
            Color litColor = ParsePanelColor(element.Color);
            Color[] pixels = digitalGaugePixelBuffers[index];
            if (pixels == null || pixels.Length != textureSize * textureSize)
            {
                pixels = new Color[textureSize * textureSize];
                digitalGaugePixelBuffers[index] = pixels;
            }
            for (int y = 0; y < textureSize; y++)
            {
                double dy = y + 0.5 - textureSize * 0.5;
                for (int x = 0; x < textureSize; x++)
                {
                    double dx = x + 0.5 - textureSize * 0.5;
                    double pixelAngle = Math.Atan2(dx, dy) * 180.0 / Math.PI;
                    if (pixelAngle < 0.0) pixelAngle += 360.0;
                    bool visible = IsDigitalGaugeArcPixelVisible(
                        pixelAngle, currentAngle, lastAngle,
                        element.InitialAngle < element.LastAngle);
                    pixels[y * textureSize + x] = visible
                        ? litColor : new Color(0f, 0f, 0f, 0f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            digitalGaugeRenderedAngles[index] = currentAngle;
        }
        return texture;
    }

    internal static double QuantizeDigitalGaugeValue(double value, double step)
    {
        if (step > 0.0)
            return Math.Floor(value / step) * step;
        if (step < 0.0)
        {
            double interval = Math.Abs(step);
            return Math.Ceiling(value / interval) * interval;
        }
        return value;
    }

    internal static bool IsDigitalGaugeArcPixelVisible(double pixelAngle,
        double currentAngle, double lastAngle, bool clockwise)
    {
        double pixel = NormalizePanelAngle(pixelAngle);
        double current = NormalizePanelAngle(currentAngle);
        double last = NormalizePanelAngle(lastAngle);
        if (clockwise)
        {
            double span = NormalizePanelAngle(last - current);
            double offset = NormalizePanelAngle(pixel - current);
            return offset <= span + 0.000001;
        }
        else
        {
            double span = NormalizePanelAngle(current - last);
            double offset = NormalizePanelAngle(current - pixel);
            return offset <= span + 0.000001;
        }
    }

    private static double NormalizePanelAngle(double angle)
    {
        angle %= 360.0;
        return angle < 0.0 ? angle + 360.0 : angle;
    }

    private static void DrawPanel2DigitalNumber(BvePanel2Element element,
        Texture2D texture, float panelLeft, float panelTop, float scale,
        double value)
    {
        if (element.Interval <= 0.0 || texture.height <= 0) return;
        int frame = (int)Math.Floor(value);
        int frameCount = (int)Math.Floor(texture.height / element.Interval);
        if (frame < 0 || frame >= frameCount) return;
        float frameHeight = (float)element.Interval;
        float yMin = 1f - ((frame + 1) * frameHeight / texture.height);
        Rect source = new Rect(0f, yMin, 1f, frameHeight / texture.height);
        Rect destination = new Rect(
            panelLeft + (float)element.LocationX * scale,
            panelTop + (float)element.LocationY * scale,
            texture.width * scale, frameHeight * scale);
        GUI.DrawTextureWithTexCoords(destination, texture, source);
    }

    private bool TryGetPanelSubjectValue(string subject, out double value)
    {
        value = 0.0;
        if (string.IsNullOrWhiteSpace(subject)) return false;
        string key = subject.Trim().ToLowerInvariant();
        int digit = -1;
        if (key.Length >= 3 && key[key.Length - 2] == 'd' &&
            char.IsDigit(key[key.Length - 1]))
        {
            digit = key[key.Length - 1] - '0';
            key = key.Substring(0, key.Length - 2);
        }

        double baseValue;
        if (key == "true") baseValue = 1.0;
        else if (key == "bc" || key == "bp" || key == "mr" ||
            key == "sap" || key == "er")
        {
            if (controller == null ||
                !controller.TryGetAirBrakePressureKPa(key, out baseValue))
            {
                RecordUnavailablePanelSubject(key);
                return false;
            }
        }
        else if (key == "door" ||
            IsIndexedPanelSubject(key, "doorl", 0, 99) ||
            IsIndexedPanelSubject(key, "doorr", 0, 99) ||
            key == "doorl" || key == "doorr")
        {
            // Pilot lamp "door" lights when every door is closed;
            // doorl/doorr report that side being open.
            if (controller == null || controller.DoorRuntime == null)
                return false;
            BveDoorRuntime doors = controller.DoorRuntime;
            if (key == "door")
                baseValue = doors.IsNotFullyClosed ? 0.0 : 1.0;
            else if (key.StartsWith("doorl", StringComparison.Ordinal))
                baseValue = doors.IsNotFullyClosed &&
                    doors.OpenSide < 0 ? 1.0 : 0.0;
            else
                baseValue = doors.IsNotFullyClosed &&
                    doors.OpenSide > 0 ? 1.0 : 0.0;
        }
        else if (key == "kmph" || key == "mph" ||
            key == "ms" || key == "acc")
        {
            if (controller == null || controller.MotionState == null)
            {
                RecordUnavailablePanelSubject(key);
                return false;
            }
            // At the start of a run no physics step has completed yet. The
            // train is stationary, so the initial acceleration is zero.
            double acceleration = controller.HasMotionTelemetry
                ? controller.LongitudinalAccelerationMps2 : 0.0;
            if (!TryGetPanelMotionSubjectValue(
                key, controller.MotionState.SpeedMps,
                acceleration, true, out baseValue))
            {
                RecordUnavailablePanelSubject(key);
                return false;
            }
        }
        else if (key == "hour" || key == "min" || key == "sec")
        {
            BveDayNightLightingRuntime clock = BveDayNightLightingRuntime.Active;
            if (clock == null ||
                !TryGetPanelClockSubjectValue(key, clock.TimeOfDayHours, out baseValue))
                return false;
        }
        else if (key == "am" || key == "amabs")
        {
            double current;
            if (!TryGetSignedPanelCurrent(
                controller.HasPowerCurrent, controller.PowerCurrentA,
                controller.HasBrakeCurrent, controller.BrakeCurrentA,
                controller.HasCurrentTelemetrySource, out current))
                return false;
            baseValue = key == "amabs" ? Math.Abs(current) : current;
        }
        else if (IsIndexedPanelSubject(key, "ats", 0, 255))
        {
            int atsIndex;
            if (controller == null || controller.AtsRuntime == null ||
                !int.TryParse(key.Substring(3), out atsIndex) ||
                !controller.AtsRuntime.TryGetPanelValue(atsIndex, out baseValue))
            {
                RecordUnavailablePanelSubject(key);
                return false;
            }
        }
        else if (key == "power") baseValue = controller.PowerNotch;
        else if (key == "brake") baseValue = controller.BrakeNotch;
        else if (key == "rev") baseValue = MapPanelReverserValue(controller.Direction);
        else
        {
            if (IsPanelSubjectWaitingForRuntime(key))
                RecordUnavailablePanelSubject(key);
            return false;
        }

        if (digit >= 0)
        {
            value = ExtractPanelSubjectDigit(baseValue, digit);
        }
        else value = baseValue;
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal static bool TryGetPanelMotionSubjectValue(
        string subject, double speedMps, out double value)
    {
        return TryGetPanelMotionSubjectValue(
            subject, speedMps, 0.0, false, out value);
    }

    internal static bool TryGetPanelMotionSubjectValue(
        string subject, double speedMps, double accelerationMps2,
        bool hasAccelerationTelemetry, out double value)
    {
        value = 0.0;
        if (double.IsNaN(speedMps) || double.IsInfinity(speedMps))
            return false;

        string key = (subject ?? string.Empty).Trim().ToLowerInvariant();
        if (key == "kmph") value = Math.Abs(speedMps) * 3.6;
        else if (key == "mph") value = MetersPerSecondToMilesPerHour(speedMps);
        else if (key == "ms") value = Math.Abs(speedMps);
        else if (key == "acc")
        {
            if (!hasAccelerationTelemetry ||
                double.IsNaN(accelerationMps2) ||
                double.IsInfinity(accelerationMps2))
                return false;
            value = accelerationMps2;
        }
        else return false;
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal static bool IsPanelSubjectWaitingForRuntime(string subject)
    {
        string key = (subject ?? string.Empty).Trim().ToLowerInvariant();
        if (key == "bc" || key == "bp" || key == "er" ||
            key == "mr" || key == "sap" || key == "csc")
            return true;

        if (IsIndexedPanelSubject(key, "ats", 0, 255))
            return true;
        return false;
    }

    private static bool IsIndexedPanelSubject(
        string key, string prefix, int minimum, int maximum)
    {
        if (string.IsNullOrEmpty(key) ||
            !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            key.Length == prefix.Length)
            return false;
        int index;
        return int.TryParse(key.Substring(prefix.Length),
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out index) &&
            index >= minimum && index <= maximum;
    }

    // Brake/door diagnostic lines shown under the ATS status so a
    // single screenshot carries notch, applied deceleration and door
    // state for device verification.
    // One short line for the stop bar so a screenshot shows the exact
    // signed distance, the authored tolerance interval in the same
    // coordinate, and whether the bar should be green or orange.
    private string BuildStopPositionDiagnosticText()
    {
        string barMode = " バー:" +
            BveCabDisplaySettingsRuntime.StopPositionBarModeLabel(
                CurrentStopPositionBarMode());
        BveStationStopRuntime runtime = controller == null
            ? null : controller.StationStopRuntime;
        if (runtime == null || runtime.NextStop == null)
        {
            if (stopBarHeldStop != null && controller != null &&
                controller.CurrentPose != null)
            {
                int heldDirection = controller.LastTravelDirection < 0
                    ? -1 : 1;
                double heldSigned = (stopBarHeldStop.TrackPosition -
                    controller.CurrentPose.TrackPosition) * heldDirection;
                double heldMin, heldMax;
                BveStationStopRuntime.SignedToleranceInterval(
                    stopBarHeldStop, heldDirection,
                    out heldMin, out heldMax);
                return "停止位置: " + StopBarStationName(stopBarHeldStop) +
                    " s=" + heldSigned.ToString("+0.0;-0.0;0.0") +
                    "m 範囲[" + heldMin.ToString("+0.0;-0.0;0.0") + "," +
                    heldMax.ToString("+0.0;-0.0;0.0") +
                    "]m 範囲外(行き過ぎ保持)" + barMode;
            }
            return "停止位置: データなし" + barMode;
        }
        return "停止位置: " + StopBarStationName(runtime.NextStop) +
            " s=" + runtime.SignedDistanceToNextStopMeters
                .ToString("+0.0;-0.0;0.0") +
            "m 範囲[" + runtime.NextStopToleranceMinSignedMeters
                .ToString("+0.0;-0.0;0.0") + "," +
            runtime.NextStopToleranceMaxSignedMeters
                .ToString("+0.0;-0.0;0.0") + "]m " +
            (runtime.IsWithinStopTolerance ? "範囲内" : "範囲外") +
            (stopBarHeldStop != null &&
                !object.ReferenceEquals(stopBarHeldStop, runtime.NextStop)
                ? "(行き過ぎ保持)" : string.Empty) + barMode;
    }

    // Track-frame fixes in effect, with the live rear streaming
    // window, so a screenshot can separate "old build" from "still
    // wrong on the new build" when track pieces look misplaced.
    private static string BuildTrackDiagnosticText()
    {
        double min, max;
        BveSceneryChunkPlanner.ComputeLoadWindow(0.0,
            BveDistanceLodController.DrawDistanceMeters, 0.0, 1,
            out min, out max);
        double behindLoad = -min;
        double behindEvict = behindLoad +
            BveSceneryChunkPlanner.EvictHysteresisMeters;
        return "線路: 他軌道フレーム=中心線方向 カント=軌道別 後方窓 読込" +
            behindLoad.ToString("0") + "m/破棄" +
            behindEvict.ToString("0") + "m";
    }

    private string BuildBrakeDoorDiagnosticText()
    {
        if (controller == null)
            return "ブレーキ: --\nドア: --\n" +
                BuildStopPositionDiagnosticText() + "\n" +
                BuildTrackDiagnosticText();
        double bcPressureKPa;
        string bcText = controller.TryGetAirBrakePressureKPa(
                "bc", out bcPressureKPa)
            ? bcPressureKPa.ToString("0") : "--";
        string brake = "ブレーキ: 段B" + brakeNotch + " 減速度" +
            controller.LastBrakeDecelerationKmhPerSecond
                .ToString("0.00") + "km/h/s 電気" +
            (controller.LastElectricBrakeForceN / 1000.0)
                .ToString("0") + "kN 空気" +
            (controller.PneumaticBrakeForceN / 1000.0)
                .ToString("0") + "kN BC" + bcText +
            "kPa スワイプ1段=画面高さ" +
            CurrentSwipeNotchDistancePercent() + "%";
        string door = controller.DoorRuntime == null
            ? "ドア: --" : controller.DoorRuntime.StatusText;
        string time = "時間: x1.0 実時間比1.00 FOV50 加速" +
            (controller.HasMotionTelemetry
                ? (controller.LongitudinalAccelerationMps2 * 3.6)
                    .ToString("0.00") : "--") + "km/h/s";
        return brake + "\n" + door + "\n" + time + "\n" +
            BveShadowRuntime.DiagnosticText + "\n" +
            BuildStopPositionDiagnosticText() + "\n" +
            BuildTrackDiagnosticText();
    }

    // Unavailable Panel2 subjects (ATS plugin values) are compressed
    // into a single diagnostic line instead of one line per subject,
    // which pushed the useful diagnostics off the black bar.
    private readonly List<string> unavailablePanelSubjects =
        new List<string>();
    private string unavailablePanelSubjectsLine = string.Empty;

    private void RecordUnavailablePanelSubject(string subject)
    {
        if (string.IsNullOrEmpty(subject) ||
            unavailablePanelSubjects.Contains(subject))
            return;
        unavailablePanelSubjects.Add(subject);
        string line = "Panel2計器未対応(ATSプラグイン値): " +
            string.Join(",", unavailablePanelSubjects.ToArray());
        if (unavailablePanelSubjectsLine.Length > 0)
            panelTextureDiagnostic = panelTextureDiagnostic.Replace(
                unavailablePanelSubjectsLine, line);
        else
            panelTextureDiagnostic +=
                (panelTextureDiagnostic.Length == 0
                    ? string.Empty : "\n") + line;
        unavailablePanelSubjectsLine = line;
    }

    internal static int MapPanelReverserValue(int direction)
    {
        // BVE Panel subject "rev": 0=backward, 1=neutral, 2=forward.
        if (direction < 0) return 0;
        if (direction > 0) return 2;
        return 1;
    }

    internal static bool TryGetSignedPanelCurrent(
        bool hasPowerCurrent, double powerCurrentA,
        bool hasBrakeCurrent, double brakeCurrentA,
        bool hasTelemetrySource, out double currentA)
    {
        currentA = 0.0;
        if (hasPowerCurrent)
        {
            if (double.IsNaN(powerCurrentA) || double.IsInfinity(powerCurrentA))
                return false;
            currentA += Math.Abs(powerCurrentA);
        }
        if (hasBrakeCurrent)
        {
            if (double.IsNaN(brakeCurrentA) || double.IsInfinity(brakeCurrentA))
                return false;
            currentA -= Math.Abs(brakeCurrentA);
        }

        // The runtime only publishes a sample when the corresponding
        // performance curve is active. Thus an empty sample with loaded
        // Power/Brake Current tables is a measured zero during coasting or
        // automatic deadband, while missing tables remain unavailable.
        return hasTelemetrySource || hasPowerCurrent || hasBrakeCurrent;
    }

    internal static bool TryGetPanelClockSubjectValue(string subject,
        double timeOfDayHours, out double value)
    {
        value = 0.0;
        if (double.IsNaN(timeOfDayHours) || double.IsInfinity(timeOfDayHours))
            return false;
        string key = (subject ?? string.Empty).Trim().ToLowerInvariant();
        if (key != "hour" && key != "min" && key != "sec")
            return false;
        double totalSeconds = (timeOfDayHours % 24.0 + 24.0) % 24.0 * 3600.0;
        if (key == "hour") value = Math.Floor(totalSeconds / 3600.0);
        else if (key == "min") value = Math.Floor(totalSeconds / 60.0) % 60.0;
        else value = Math.Floor(totalSeconds) % 60.0;
        return true;
    }

    internal static double ExtractPanelSubjectDigit(double baseValue, int digit)
    {
        if (digit < 0 || digit > 9 || double.IsNaN(baseValue) ||
            double.IsInfinity(baseValue))
            return 0.0;

        double absoluteValue = Math.Abs(baseValue);
        double divisor = Math.Pow(10.0, digit);
        // BVE Panel2 uses frame 10 when a requested leading digit is not
        // present yet (e.g. kmphd1 below 10 km/h, or kmphd2 below 100 km/h).
        // Existing higher digits remain normal decimal digits; they do not
        // overflow to frame 10.
        if (digit > 0 && absoluteValue < divisor)
            return 10.0;
        return Math.Floor(absoluteValue / divisor) % 10.0;
    }

    internal static string BuildPanelTextureKey(string path, string transparentColor)
    {
        return (path ?? string.Empty) + "|" +
            (string.IsNullOrEmpty(transparentColor) ? "0000FF" :
                transparentColor.Trim().ToUpperInvariant());
    }

    internal static int ApplyTransparentColorKey(Color[] pixels, string hexColor)
    {
        if (pixels == null || string.IsNullOrEmpty(hexColor) ||
            hexColor.Length != 6)
            return 0;
        int red, green, blue;
        try
        {
            red = Convert.ToInt32(hexColor.Substring(0, 2), 16);
            green = Convert.ToInt32(hexColor.Substring(2, 2), 16);
            blue = Convert.ToInt32(hexColor.Substring(4, 2), 16);
        }
        catch { return 0; }

        int converted = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            int pixelRed = (int)Math.Round(pixel.r * 255.0);
            int pixelGreen = (int)Math.Round(pixel.g * 255.0);
            int pixelBlue = (int)Math.Round(pixel.b * 255.0);
            if (pixelRed == red && pixelGreen == green && pixelBlue == blue)
            {
                pixel.a = 0f;
                pixels[i] = pixel;
                converted++;
            }
        }
        return converted;
    }

    private static Color ParsePanelColor(string hex)
    {
        if (string.IsNullOrEmpty(hex) || hex.Length != 6)
            return new Color(1f, 1f, 1f, 1f);
        try
        {
            int red = Convert.ToInt32(hex.Substring(0, 2), 16);
            int green = Convert.ToInt32(hex.Substring(2, 2), 16);
            int blue = Convert.ToInt32(hex.Substring(4, 2), 16);
            return new Color(red / 255f, green / 255f, blue / 255f, 1f);
        }
        catch { return new Color(1f, 1f, 1f, 1f); }
    }

    internal static double MetersPerSecondToMilesPerHour(double speedMps)
    {
        if (double.IsNaN(speedMps) || double.IsInfinity(speedMps))
            return 0.0;
        return Math.Abs(speedMps) * 2.2369362920544;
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

#if UNITY_2021_3_OR_NEWER
    // Panel2 artwork as UI Toolkit elements in a document below the HUD.
    // ConstantPixelSize makes one UI unit one screen pixel, so the
    // existing pixel-space layout (TryComputePanel2Layout) applies as-is.
    private void BuildToolkitPanel()
    {
        try
        {
            toolkitPanelDocument = BveRuntimeUiToolkit.CreateDocument(
                transform, "BVE Cab Panel",
                BveRuntimeUiToolkit.CabPanelSortingOrder,
                PanelScaleMode.ConstantPixelSize,
                out toolkitPanelPanelSettings);
            toolkitPanelRoot = toolkitPanelDocument.rootVisualElement;
            toolkitPanelRoot.pickingMode = PickingMode.Ignore;
            toolkitPanelRoot.style.position = Position.Absolute;
            toolkitPanelRoot.style.left = 0;
            toolkitPanelRoot.style.right = 0;
            toolkitPanelRoot.style.top = 0;
            toolkitPanelRoot.style.bottom = 0;
            toolkitPanelRoot.style.paddingLeft = 0;
            toolkitPanelRoot.style.paddingRight = 0;
            toolkitPanelRoot.style.paddingTop = 0;
            toolkitPanelRoot.style.paddingBottom = 0;

            toolkitPanelBlackBars = new VisualElement[4];
            for (int i = 0; i < toolkitPanelBlackBars.Length; i++)
            {
                var bar = new VisualElement();
                bar.pickingMode = PickingMode.Ignore;
                bar.style.position = Position.Absolute;
                bar.style.backgroundColor = new Color(0f, 0f, 0f, 1f);
                toolkitPanelBlackBars[i] = bar;
                toolkitPanelRoot.Add(bar);
            }

            toolkitPanelClip = new VisualElement();
            toolkitPanelClip.pickingMode = PickingMode.Ignore;
            toolkitPanelClip.style.position = Position.Absolute;
            toolkitPanelClip.style.overflow = Overflow.Hidden;
            toolkitPanelRoot.Add(toolkitPanelClip);

            toolkitPanelBackground = CreatePanelImage();
            toolkitPanelClip.Add(toolkitPanelBackground);

            int elementCount = panel2Config == null
                ? 0 : panel2Config.Elements.Count;
            toolkitPanelElements = new Image[elementCount];
            var order = new List<int>();
            for (int i = 0; i < elementCount; i++)
                order.Add(i);
            order.Sort(delegate(int a, int b)
            {
                return panel2Config.Elements[a].Layer.CompareTo(
                    panel2Config.Elements[b].Layer);
            });
            for (int i = 0; i < order.Count; i++)
            {
                Image image = CreatePanelImage();
                toolkitPanelElements[order[i]] = image;
                toolkitPanelClip.Add(image);
            }

            toolkitBasicPanelLabel = BveRuntimeUiToolkit.CreateLabel(
                string.Empty, 16, false);
            toolkitBasicPanelLabel.pickingMode = PickingMode.Ignore;
            toolkitBasicPanelLabel.style.position = Position.Absolute;
            toolkitBasicPanelLabel.style.backgroundColor =
                new Color(0.02f, 0.035f, 0.05f, 0.9f);
            toolkitBasicPanelLabel.style.paddingLeft = 12;
            toolkitBasicPanelLabel.style.paddingRight = 12;
            toolkitBasicPanelLabel.style.paddingTop = 10;
            toolkitBasicPanelLabel.style.paddingBottom = 10;
            toolkitPanelRoot.Add(toolkitBasicPanelLabel);
            toolkitPanelLayoutSignature = null;
            toolkitPanelNightKnown = false;
        }
        catch (Exception ex)
        {
            lastDiagnostic = "運転台パネルUIの初期化に失敗: " + ex.Message;
            Debug.LogException(ex);
        }
    }

    private static Image CreatePanelImage()
    {
        var image = new Image();
        image.pickingMode = PickingMode.Ignore;
        image.scaleMode = ScaleMode.StretchToFill;
        image.tintColor = Color.white;
        image.style.position = Position.Absolute;
        image.style.flexShrink = 0;
        image.style.display = DisplayStyle.None;
        return image;
    }

    private static void SetElementRect(VisualElement element, Rect rect)
    {
        element.style.left = rect.x;
        element.style.top = rect.y;
        element.style.width = Math.Max(0f, rect.width);
        element.style.height = Math.Max(0f, rect.height);
        element.style.display = rect.width > 0f && rect.height > 0f
            ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void UpdateToolkitPanel()
    {
        if (toolkitPanelRoot == null)
            return;
        if (controller == null || controller.MotionState == null || !cabView)
        {
            toolkitPanelRoot.style.display = DisplayStyle.None;
            return;
        }
        toolkitPanelRoot.style.display = DisplayStyle.Flex;

        Texture2D background;
        float scale, left, top;
        Rect panelRect;
        bool hasPanel = TryComputePanel2Layout(out background, out scale,
            out left, out top, out panelRect);
        if (!hasPanel)
        {
            // Basic-instrument fallback as a label above the scenery but
            // below the HUD, with the fallback reason included.
            for (int i = 0; i < toolkitPanelBlackBars.Length; i++)
                toolkitPanelBlackBars[i].style.display = DisplayStyle.None;
            toolkitPanelClip.style.display = DisplayStyle.None;
            float panelWidth = Math.Min(420f, Screen.width - 16f);
            float panelX = (Screen.width - panelWidth) * 0.5f;
            float panelHeight = 190f;
            float panelY = Screen.height - panelHeight - 12f;
            SetElementRect(toolkitBasicPanelLabel,
                new Rect(panelX, panelY, panelWidth, panelHeight));
            double speedMps = Math.Abs(controller.MotionState.SpeedMps);
            string title = panel2Config == null
                ? "運転台計器（基本表示）" : "運転台計器（Panel2画像未読込）";
            double signedCurrent;
            string currentText = TryGetSignedPanelCurrent(
                controller.HasPowerCurrent, controller.PowerCurrentA,
                controller.HasBrakeCurrent, controller.BrakeCurrentA,
                controller.HasCurrentTelemetrySource, out signedCurrent)
                ? "電流 " + signedCurrent.ToString("0") + " A"
                : "電流 --";
            toolkitBasicPanelLabel.text = title + "\n速度 " +
                (speedMps * 3.6).ToString("0.0") + " km/h   " + currentText +
                (string.IsNullOrEmpty(panelTextureDiagnostic)
                    ? string.Empty : "\n" + panelTextureDiagnostic);
            toolkitPanelLayoutSignature = null;
            return;
        }
        toolkitBasicPanelLabel.style.display = DisplayStyle.None;
        toolkitPanelClip.style.display = DisplayStyle.Flex;

        bool nightMode = IsPanelNightTime();
        string signature = Screen.width + "x" + Screen.height + "|" +
            scale.ToString("0.0000") + "|" + left.ToString("0.0") + "|" +
            top.ToString("0.0") + "|" + panelRect.x.ToString("0.0") + "," +
            panelRect.y.ToString("0.0") + "," +
            panelRect.width.ToString("0.0") + "," +
            panelRect.height.ToString("0.0") + "|" + nightMode;
        bool layoutChanged = signature != toolkitPanelLayoutSignature;
        bool nightChanged = !toolkitPanelNightKnown ||
            nightMode != toolkitPanelNightMode;
        toolkitPanelLayoutSignature = signature;
        toolkitPanelNightMode = nightMode;
        toolkitPanelNightKnown = true;

        float localLeft = left - panelRect.x;
        float localTop = top - panelRect.y;
        if (layoutChanged)
        {
            // Black bars hide everything outside the panel rectangle;
            // the HUD slide strips and diagnostics sit on them.
            SetElementRect(toolkitPanelBlackBars[0],
                new Rect(0f, 0f, panelRect.x, Screen.height));
            float rightBarX = panelRect.x + panelRect.width;
            SetElementRect(toolkitPanelBlackBars[1],
                new Rect(rightBarX, 0f, Screen.width - rightBarX,
                    Screen.height));
            SetElementRect(toolkitPanelBlackBars[2],
                new Rect(panelRect.x, 0f, panelRect.width, panelRect.y));
            float bottomBarY = panelRect.y + panelRect.height;
            SetElementRect(toolkitPanelBlackBars[3],
                new Rect(panelRect.x, bottomBarY, panelRect.width,
                    Screen.height - bottomBarY));
            SetElementRect(toolkitPanelClip, panelRect);
            toolkitPanelClip.style.display = DisplayStyle.Flex;
            if (background != null)
            {
                toolkitPanelBackground.image = background;
                SetElementRect(toolkitPanelBackground,
                    new Rect(localLeft, localTop,
                        background.width * scale, background.height * scale));
            }
            else
            {
                toolkitPanelBackground.style.display = DisplayStyle.None;
            }
        }

        if (panel2Config == null || toolkitPanelElements == null)
            return;
        for (int i = 0; i < panel2Config.Elements.Count &&
             i < toolkitPanelElements.Length; i++)
        {
            BvePanel2Element element = panel2Config.Elements[i];
            Image image = toolkitPanelElements[i];
            if (element == null || image == null)
                continue;
            double subjectValue;
            if (!TryGetPanelSubjectValue(element.Subject, out subjectValue))
            {
                image.style.display = DisplayStyle.None;
                continue;
            }
            if (element.Type == BvePanel2ElementType.DigitalGauge)
            {
                Texture2D gauge = UpdateDigitalGaugeTexture(
                    i, element, subjectValue);
                if (gauge == null)
                {
                    image.style.display = DisplayStyle.None;
                    continue;
                }
                if (image.image != gauge)
                    image.image = gauge;
                float radius = (float)(Math.Abs(element.Radius) * scale);
                SetElementRect(image, new Rect(
                    localLeft + (float)element.LocationX * scale - radius,
                    localTop + (float)element.LocationY * scale - radius,
                    radius * 2f, radius * 2f));
                continue;
            }

            string imagePath = SelectPanelImage(element.DaytimeImagePath,
                element.NighttimeImagePath, nightMode);
            Texture2D texture = null;
            if (!string.IsNullOrEmpty(imagePath))
            {
                string textureKey = BuildPanelTextureKey(imagePath,
                    element.TransparentColor);
                panelTextures.TryGetValue(textureKey, out texture);
            }
            if (texture == null)
            {
                image.style.display = DisplayStyle.None;
                continue;
            }
            if (layoutChanged || nightChanged || image.image != texture)
                image.image = texture;

            if (element.Type == BvePanel2ElementType.PilotLamp)
            {
                if (subjectValue < 1.0)
                {
                    image.style.display = DisplayStyle.None;
                    continue;
                }
                SetElementRect(image, new Rect(
                    localLeft + (float)element.LocationX * scale,
                    localTop + (float)element.LocationY * scale,
                    texture.width * scale, texture.height * scale));
            }
            else if (element.Type == BvePanel2ElementType.Needle)
            {
                if (needleAngles == null || i >= needleAngles.Length)
                {
                    image.style.display = DisplayStyle.None;
                    continue;
                }
                double sourceOriginX = element.HasOrigin
                    ? element.OriginX : texture.width * 0.5;
                double sourceOriginY = element.HasOrigin
                    ? element.OriginY : texture.height * 0.5;
                float radiusScale = 1f;
                if (element.Radius > 0.0 && sourceOriginY > 0.0)
                    radiusScale = (float)(element.Radius / sourceOriginY);
                float imageScale = scale * radiusScale;
                float centerX = localLeft + (float)element.LocationX * scale;
                float centerY = localTop + (float)element.LocationY * scale;
                float originX = (float)sourceOriginX * imageScale;
                float originY = (float)sourceOriginY * imageScale;
                image.tintColor = ParsePanelColor(element.Color);
                SetElementRect(image, new Rect(centerX - originX,
                    centerY - originY, texture.width * imageScale,
                    texture.height * imageScale));
                image.style.transformOrigin = new TransformOrigin(
                    new Length(originX, LengthUnit.Pixel),
                    new Length(originY, LengthUnit.Pixel));
                // Positive rotation is clockwise in both IMGUI
                // RotateAroundPivot and UI Toolkit rotate.
                image.style.rotate = new StyleRotate(new Rotate(
                    new Angle((float)needleAngles[i], AngleUnit.Degree)));
            }
            else if (element.Type == BvePanel2ElementType.DigitalNumber)
            {
                if (element.Interval <= 0.0 || texture.height <= 0)
                {
                    image.style.display = DisplayStyle.None;
                    continue;
                }
                int frame = (int)Math.Floor(subjectValue);
                int frameCount =
                    (int)Math.Floor(texture.height / element.Interval);
                if (frame < 0 || frame >= frameCount)
                {
                    image.style.display = DisplayStyle.None;
                    continue;
                }
                float frameHeight = (float)element.Interval;
                float yMin = 1f - ((frame + 1) * frameHeight / texture.height);
                image.uv = new Rect(0f, yMin, 1f,
                    frameHeight / texture.height);
                SetElementRect(image, new Rect(
                    localLeft + (float)element.LocationX * scale,
                    localTop + (float)element.LocationY * scale,
                    texture.width * scale, frameHeight * scale));
            }
            else
            {
                image.style.display = DisplayStyle.None;
            }
        }
    }

    private void BuildToolkitHud()
    {
        try
        {
            toolkitDocument = BveRuntimeUiToolkit.CreateDocument(
                transform, "BVE Driving HUD",
                BveRuntimeUiToolkit.DrivingHudSortingOrder,
                out toolkitPanelSettings);
            toolkitHudRoot = toolkitDocument.rootVisualElement;
            BveRuntimeUiToolkit.ConfigureFullScreenRoot(
                toolkitHudRoot, new Color(0f, 0f, 0f, 0f));
            toolkitHudRoot.pickingMode = PickingMode.Ignore;

            var top = new VisualElement();
            // Only the buttons in the bar take taps; the bar itself and
            // the telemetry text must not block the lever swipes below.
            top.pickingMode = PickingMode.Ignore;
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.Center;
            top.style.justifyContent = Justify.SpaceBetween;
            top.style.backgroundColor = new Color(0.025f, 0.04f, 0.055f, 0.82f);
            top.style.paddingLeft = 8;
            top.style.paddingRight = 8;
            top.style.paddingTop = 5;
            top.style.paddingBottom = 5;

            toolkitTelemetryLabel = BveRuntimeUiToolkit.CreateLabel(
                "速度 --  P0  B0", 18, true);
            toolkitTelemetryLabel.pickingMode = PickingMode.Ignore;
            toolkitTelemetryLabel.style.flexGrow = 1;
            top.Add(toolkitTelemetryLabel);

            Button routeButton = BveRuntimeUiToolkit.CreateButton(
                "路線選択へ", () =>
                {
                    BveWorldRuntime world = BveWorldRuntime.Active;
                    if (world != null) world.ReturnToSelection();
                });
            top.Add(routeButton);

            toolkitPauseButton = BveRuntimeUiToolkit.CreateButton(
                "一時停止", () =>
                {
                    simulationPaused = !simulationPaused;
                    UpdateToolkitHud();
                });
            top.Add(toolkitPauseButton);

            Button viewButton = BveRuntimeUiToolkit.CreateButton(
                "視点切替", () =>
                {
                    cabView = !cabView;
                    UpdateToolkitHud();
                });
            top.Add(viewButton);

            Button hornButton = BveRuntimeUiToolkit.CreateButton(
                "警笛", () => { });
            hornButton.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (controller != null) controller.SetHornHeld(true);
            });
            hornButton.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (controller != null) controller.SetHornHeld(false);
            });
            hornButton.RegisterCallback<PointerCancelEvent>(evt =>
            {
                if (controller != null) controller.SetHornHeld(false);
            });
            top.Add(hornButton);

            // Large door button in the HUD layer (below the settings
            // menu, above the cab panel): station doors also open and
            // close automatically, this is the manual override.
            toolkitDoorButton = BveRuntimeUiToolkit.CreateButton(
                "ドア開閉", () =>
                {
                    if (controller != null) controller.ToggleDoors();
                    UpdateToolkitHud();
                });
            toolkitDoorButton.style.height = 56;
            toolkitDoorButton.style.minWidth = 132;
            toolkitDoorButton.style.fontSize = 20;
            top.Add(toolkitDoorButton);

            toolkitAtsButton = BveRuntimeUiToolkit.CreateButton(
                "ATS確認", () =>
                {
                    if (controller != null &&
                        !controller.ConfirmAts() &&
                        !controller.ResetAts())
                        lastDiagnostic =
                            "ATS: 確認要求はありません。非常制動の復帰は停止後に押してください。";
                    UpdateToolkitHud();
                });
            toolkitAtsButton.style.height = 56;
            toolkitAtsButton.style.minWidth = 132;
            toolkitAtsButton.style.fontSize = 20;
            top.Add(toolkitAtsButton);

            toolkitHudRoot.Add(top);

            // Stop position bar, top centre below the top bar. Added
            // before the settings panel / pause label and never
            // brought to front, so both stay above it. Everything is
            // PickingMode.Ignore: it must not eat lever swipes.
            toolkitStopBarRoot = new VisualElement();
            toolkitStopBarRoot.pickingMode = PickingMode.Ignore;
            toolkitStopBarRoot.style.position = Position.Absolute;
            toolkitStopBarRoot.style.left = new Length(30, LengthUnit.Percent);
            toolkitStopBarRoot.style.right = new Length(30, LengthUnit.Percent);
            toolkitStopBarRoot.style.top = 118;
            toolkitStopBarRoot.style.height = 54;
            toolkitStopBarRoot.style.backgroundColor =
                new Color(0.02f, 0.035f, 0.05f, 0.78f);
            toolkitStopBarRoot.style.paddingLeft = 10;
            toolkitStopBarRoot.style.paddingRight = 10;
            toolkitStopBarRoot.style.paddingTop = 4;
            toolkitStopBarRoot.style.paddingBottom = 6;
            toolkitStopBarRoot.style.borderTopLeftRadius = 8;
            toolkitStopBarRoot.style.borderTopRightRadius = 8;
            toolkitStopBarRoot.style.borderBottomLeftRadius = 8;
            toolkitStopBarRoot.style.borderBottomRightRadius = 8;
            toolkitStopBarRoot.style.display = DisplayStyle.None;
            toolkitStopBarLabel = BveRuntimeUiToolkit.CreateLabel(
                string.Empty, 17, true);
            toolkitStopBarLabel.pickingMode = PickingMode.Ignore;
            toolkitStopBarLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            toolkitStopBarRoot.Add(toolkitStopBarLabel);
            var stopBarTrack = new VisualElement();
            stopBarTrack.pickingMode = PickingMode.Ignore;
            // Default (relative) positioning: the band/tick/marker are
            // absolute children measured against this track.
            stopBarTrack.style.height = 14;
            stopBarTrack.style.marginTop = 2;
            stopBarTrack.style.backgroundColor =
                new Color(0.16f, 0.18f, 0.2f, 0.9f);
            toolkitStopBarToleranceBand = new VisualElement();
            toolkitStopBarToleranceBand.pickingMode = PickingMode.Ignore;
            toolkitStopBarToleranceBand.style.position = Position.Absolute;
            toolkitStopBarToleranceBand.style.top = 0;
            toolkitStopBarToleranceBand.style.bottom = 0;
            toolkitStopBarToleranceBand.style.backgroundColor =
                new Color(0.2f, 0.85f, 0.3f, 0.35f);
            stopBarTrack.Add(toolkitStopBarToleranceBand);
            var stopBarCenterTick = new VisualElement();
            stopBarCenterTick.pickingMode = PickingMode.Ignore;
            stopBarCenterTick.style.position = Position.Absolute;
            stopBarCenterTick.style.left = new Length(50, LengthUnit.Percent);
            stopBarCenterTick.style.marginLeft = -1;
            stopBarCenterTick.style.width = 2;
            stopBarCenterTick.style.top = 0;
            stopBarCenterTick.style.bottom = 0;
            stopBarCenterTick.style.backgroundColor = Color.white;
            stopBarTrack.Add(stopBarCenterTick);
            toolkitStopBarMarker = new VisualElement();
            toolkitStopBarMarker.pickingMode = PickingMode.Ignore;
            toolkitStopBarMarker.style.position = Position.Absolute;
            toolkitStopBarMarker.style.marginLeft = -7;
            toolkitStopBarMarker.style.width = 14;
            toolkitStopBarMarker.style.top = 0;
            toolkitStopBarMarker.style.bottom = 0;
            toolkitStopBarMarker.style.backgroundColor =
                new Color(1f, 0.55f, 0.1f, 1f);
            stopBarTrack.Add(toolkitStopBarMarker);
            toolkitStopBarRoot.Add(stopBarTrack);
            toolkitHudRoot.Add(toolkitStopBarRoot);

            toolkitSettingsButton = BveRuntimeUiToolkit.CreateButton(
                "⚙ 設定", ToggleDrivingSettings);
            Button settingsButton = toolkitSettingsButton;
            settingsButton.style.position = Position.Absolute;
            settingsButton.style.left = new Length(42, LengthUnit.Percent);
            settingsButton.style.top = 8;
            settingsButton.style.width = new Length(16, LengthUnit.Percent);
            settingsButton.style.height = 48;
            settingsButton.style.backgroundColor =
                new Color(0.12f, 0.18f, 0.24f, 0.72f);
            settingsButton.style.fontSize = 19;
            toolkitHudRoot.Add(settingsButton);

            toolkitSettingsPanel = BveRuntimeUiToolkit.CreatePanel(
                new Color(0.025f, 0.045f, 0.07f, 0.94f));
            toolkitSettingsPanel.style.position = Position.Absolute;
            toolkitSettingsPanel.style.left = new Length(10, LengthUnit.Percent);
            toolkitSettingsPanel.style.right = new Length(10, LengthUnit.Percent);
            toolkitSettingsPanel.style.top = 64;
            toolkitSettingsPanel.style.height = new Length(78, LengthUnit.Percent);
            toolkitSettingsPanel.style.display = DisplayStyle.None;
            var settingsScroll = new ScrollView();
            settingsScroll.Add(BveRuntimeUiToolkit.CreateLabel(
                "共通設定 / グラフィック", 22, true));
            BveGraphicsSettingsRuntime graphicsSettings =
                BveGraphicsSettingsRuntime.Active;
            if (graphicsSettings != null)
                graphicsSettings.AddSettingsControls(settingsScroll);
            else
                settingsScroll.Add(BveRuntimeUiToolkit.CreateLabel(
                    "グラフィック設定を利用できません。", 16));
            BveCabDisplaySettingsRuntime cabSettings =
                BveCabDisplaySettingsRuntime.Active;
            if (cabSettings != null)
                cabSettings.AddSettingsControls(settingsScroll);
            settingsScroll.Add(BveRuntimeUiToolkit.CreateLabel(
                "ATS保安装置", 18, true));
            settingsScroll.Add(BveRuntimeUiToolkit.CreateSettingsButton(
                "ATS OFF", () => SetAtsMode(BveAtsMode.Disabled)));
            settingsScroll.Add(BveRuntimeUiToolkit.CreateSettingsButton(
                "ATS入 (照査・確認)", () => SetAtsMode(BveAtsMode.AtsSx)));
            settingsScroll.Add(BveRuntimeUiToolkit.CreateSettingsButton(
                "ATSリセット (停止・信号確認後)", () =>
                {
                    if (controller != null && !controller.ResetAts())
                        lastDiagnostic = "ATSリセットできません。停止状態と信号現示を確認してください。";
                    UpdateToolkitHud();
                }));
            settingsScroll.Add(BveRuntimeUiToolkit.CreateLabel(
                "地上子・速度制限・信号idx0で照査します。パターンの目標速度はデータに無いため推測しません。", 13));
            settingsScroll.Add(BveRuntimeUiToolkit.CreateSettingsButton(
                "閉じる", ToggleDrivingSettings));
            toolkitSettingsPanel.Add(settingsScroll);
            toolkitHudRoot.Add(toolkitSettingsPanel);

            toolkitInstrumentLabel = BveRuntimeUiToolkit.CreateLabel(
                "速度計 0.0 km/h", 18, true);
            toolkitInstrumentLabel.pickingMode = PickingMode.Ignore;
            toolkitInstrumentLabel.style.position = Position.Absolute;
            toolkitInstrumentLabel.style.left = 12;
            toolkitInstrumentLabel.style.top = 74;
            toolkitInstrumentLabel.style.paddingLeft = 10;
            toolkitInstrumentLabel.style.paddingRight = 10;
            toolkitInstrumentLabel.style.paddingTop = 8;
            toolkitInstrumentLabel.style.paddingBottom = 8;
            toolkitInstrumentLabel.style.backgroundColor =
                new Color(0.02f, 0.035f, 0.05f, 0.78f);
            toolkitHudRoot.Add(toolkitInstrumentLabel);

            toolkitPauseLabel = BveRuntimeUiToolkit.CreateLabel(
                "一時停止中", 26, true);
            toolkitPauseLabel.pickingMode = PickingMode.Ignore;
            toolkitPauseLabel.style.position = Position.Absolute;
            toolkitPauseLabel.style.left = new Length(35, LengthUnit.Percent);
            toolkitPauseLabel.style.right = new Length(35, LengthUnit.Percent);
            toolkitPauseLabel.style.top = new Length(42, LengthUnit.Percent);
            toolkitPauseLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            toolkitPauseLabel.style.backgroundColor =
                new Color(0.015f, 0.025f, 0.04f, 0.9f);
            toolkitHudRoot.Add(toolkitPauseLabel);

            toolkitStatusLabel = BveRuntimeUiToolkit.CreateLabel(
                string.Empty, 13, false);
            toolkitStatusLabel.pickingMode = PickingMode.Ignore;
            toolkitStatusLabel.style.position = Position.Absolute;
            toolkitStatusLabel.style.left = 6;
            toolkitStatusLabel.style.bottom = 10;
            // Width and wrapping follow the left black bar width in
            // UpdateToolkitHud; the text is pre-wrapped there so long
            // diagnostic lines are never clipped at the bar edge.
            toolkitStatusLabel.style.paddingLeft = 8;
            toolkitStatusLabel.style.paddingRight = 8;
            toolkitStatusLabel.style.paddingTop = 6;
            toolkitStatusLabel.style.paddingBottom = 6;
            // Dark backing so white diagnostic text stays readable over
            // bright scenery; the label is brought to front below, after
            // the side strips are added, so strips never cover it.
            toolkitStatusLabel.style.backgroundColor =
                new Color(0.02f, 0.035f, 0.05f, 0.72f);
            toolkitHudRoot.Add(toolkitStatusLabel);

            // The five bottom touch buttons were removed from the gameplay HUD.

            // Visual-only side labels; the existing multi-touch swipe
            // reader continues to process the actual left/right lever
            // gestures. Strip widths follow the black bars beside the
            // height-fitted panel (see UpdateToolkitHud), expressed in
            // percent so they match the bars at any UI scale. The left
            // strip occupies the upper half of its bar because the
            // diagnostic label sits at the bottom of the same bar.
            toolkitLeftStrip = CreateToolkitSideStrip(
                "マスコン", "上へ: 力行↓", "下へ: 力行↑");
            toolkitLeftStrip.style.position = Position.Absolute;
            toolkitLeftStrip.style.left = 0;
            toolkitLeftStrip.style.top = 110;
            toolkitLeftStrip.style.bottom =
                new Length(48, LengthUnit.Percent);
            toolkitLeftStrip.style.width =
                new Length(14, LengthUnit.Percent);
            toolkitHudRoot.Add(toolkitLeftStrip);

            toolkitRightStrip = CreateToolkitSideStrip(
                "ブレーキ", "上へ: 制動↑", "下へ: 制動↓");
            toolkitRightStrip.style.position = Position.Absolute;
            toolkitRightStrip.style.right = 0;
            toolkitRightStrip.style.top = 110;
            toolkitRightStrip.style.bottom = 10;
            toolkitRightStrip.style.width =
                new Length(14, LengthUnit.Percent);
            toolkitHudRoot.Add(toolkitRightStrip);
            // Front-to-back inside the HUD document: the settings panel
            // is the modal layer and must paint and pick above the side
            // strips, diagnostics and pause label that were added after
            // it; the settings button stays above the top bar so it is
            // always reachable, and diagnostics stay above the strips.
            toolkitStatusLabel.BringToFront();
            toolkitPauseLabel.BringToFront();
            toolkitSettingsButton.BringToFront();
            toolkitSettingsPanel.BringToFront();
        }
        catch (Exception ex)
        {
            lastDiagnostic = "運転画面UIの初期化に失敗: " + ex.Message;
            Debug.LogException(ex);
        }
    }

    private static VisualElement CreateToolkitSideStrip(
        string title, string upperText, string lowerText)
    {
        var strip = new VisualElement();
        strip.pickingMode = PickingMode.Ignore;
        strip.style.backgroundColor = new Color(0.02f, 0.035f, 0.05f, 0.5f);
        strip.style.justifyContent = Justify.SpaceBetween;
        strip.style.alignItems = Align.Center;
        strip.style.paddingTop = 10;
        strip.style.paddingBottom = 10;
        Label titleLabel = BveRuntimeUiToolkit.CreateLabel(title, 16, true);
        titleLabel.pickingMode = PickingMode.Ignore;
        strip.Add(titleLabel);
        Label upperLabel = BveRuntimeUiToolkit.CreateLabel(upperText, 13);
        upperLabel.pickingMode = PickingMode.Ignore;
        strip.Add(upperLabel);
        Label gestureLabel = BveRuntimeUiToolkit.CreateLabel("スライド操作", 13);
        gestureLabel.pickingMode = PickingMode.Ignore;
        strip.Add(gestureLabel);
        Label lowerLabel = BveRuntimeUiToolkit.CreateLabel(lowerText, 13);
        lowerLabel.pickingMode = PickingMode.Ignore;
        strip.Add(lowerLabel);
        return strip;
    }

    private void SetAtsMode(BveAtsMode mode)
    {
        if (controller == null) return;
        controller.SetAtsMode(mode);
        UpdateToolkitHud();
    }

    private void ToggleDrivingSettings()
    {
        settingsVisible = !settingsVisible;
        if (toolkitSettingsPanel != null)
            toolkitSettingsPanel.style.display = settingsVisible
                ? DisplayStyle.Flex : DisplayStyle.None;
        if (settingsVisible)
        {
            // A visible modal must remain the topmost element in its panel.
            if (toolkitSettingsButton != null)
                toolkitSettingsButton.BringToFront();
            if (toolkitSettingsPanel != null)
                toolkitSettingsPanel.BringToFront();
        }
    }

    private void UpdateToolkitHud()
    {
        UpdateToolkitPanel();
        if (toolkitHudRoot == null) return;
        if (controller == null || controller.MotionState == null)
        {
            toolkitHudRoot.style.display = DisplayStyle.None;
            return;
        }

        toolkitHudRoot.style.display = DisplayStyle.Flex;
        double speed = Math.Abs(controller.MotionState.SpeedMps) * 3.6;
        if (toolkitTelemetryLabel != null)
        {
            toolkitTelemetryLabel.text = "速度 " + speed.ToString("0.0") +
                " km/h    P" + powerNotch + "    B" + brakeNotch +
                "    " + (direction > 0 ? "前進" : "後進");
        }
        if (toolkitInstrumentLabel != null)
        {
            double signedCurrent;
            bool hasCurrent = TryGetSignedPanelCurrent(
                controller.HasPowerCurrent, controller.PowerCurrentA,
                controller.HasBrakeCurrent, controller.BrakeCurrentA,
                controller.HasCurrentTelemetrySource, out signedCurrent);
            string currentText = "速度計  " + speed.ToString("0.0") + " km/h";
            currentText += hasCurrent
                ? "    電流 " + signedCurrent.ToString("0") + " A"
                : "    電流 --";
            toolkitInstrumentLabel.text = currentText;
            toolkitInstrumentLabel.style.display = cabView
                ? DisplayStyle.Flex : DisplayStyle.None;
        }
        if (toolkitPauseButton != null)
            toolkitPauseButton.text = simulationPaused ? "運転再開" : "一時停止";
        if (toolkitDoorButton != null)
        {
            bool doorsOpen = controller.DoorRuntime != null &&
                controller.DoorRuntime.IsNotFullyClosed;
            toolkitDoorButton.text = doorsOpen ? "ドア閉" : "ドア開";
        }
        if (toolkitAtsButton != null && controller.AtsRuntime != null)
            toolkitAtsButton.text = controller.AtsRuntime
                .IsEmergencyBrakeLatched ? "ATS復帰"
                : controller.AtsRuntime.IsConfirmRequired
                    ? "ATS確認!" : "ATS確認";
        if (toolkitPauseLabel != null)
            toolkitPauseLabel.style.display = simulationPaused
                ? DisplayStyle.Flex : DisplayStyle.None;
        UpdateStopPositionBar();
        if (renderDiagnosticsProvider != null &&
            ++renderDiagnosticsFrameCounter >= 30)
        {
            renderDiagnosticsFrameCounter = 0;
            string liveSummary = renderDiagnosticsProvider();
            if (!string.IsNullOrEmpty(liveSummary))
                renderDiagnosticsSummary = liveSummary;
        }
        UpdateToolkitSideStripsAndDiagnostics();
    }

    // Stop position bar. Green is exactly the runtime's
    // IsWithinStopTolerance (the same condition that lets the doors
    // open automatically); orange is outside it. No data (no runtime
    // or no next stop) hides the bar instead of inventing a range.
    private void UpdateStopPositionBar()
    {
        if (toolkitStopBarRoot == null) return;
        int mode = CurrentStopPositionBarMode();
        BveStationStopRuntime runtime = controller == null
            ? null : controller.StationStopRuntime;
        BveRouteTimetableStop nextStop = runtime == null
            ? null : runtime.NextStop;
        if (mode == BveCabDisplaySettingsRuntime.StopPositionBarOff ||
            runtime == null || controller.CurrentPose == null)
        {
            stopBarHeldStop = null;
            stopBarHeldWasStoppedAtStop = false;
            toolkitStopBarRoot.style.display = DisplayStyle.None;
            return;
        }
        int travelDirection = controller.LastTravelDirection < 0 ? -1 : 1;
        double currentPosition = controller.CurrentPose.TrackPosition;

        // Latch bookkeeping: remember the station being approached,
        // and whether the train actually stopped inside its range
        // (a normal departure must release the latch at once instead
        // of showing "overshoot" for the next 50 m). While an
        // overshoot latch is active the next stop must not replace
        // the held station, even if it is already within approach
        // range (or the bar is set to always show).
        double heldSigned = stopBarHeldStop == null ? 0.0
            : (stopBarHeldStop.TrackPosition - currentPosition) *
                travelDirection;
        bool heldIsNext = stopBarHeldStop != null &&
            object.ReferenceEquals(stopBarHeldStop, nextStop);
        bool overshootLatchActive = stopBarHeldStop != null &&
            !heldIsNext && !stopBarHeldWasStoppedAtStop &&
            heldSigned <= 0.0 &&
            heldSigned >= -StopBarOvershootLatchMeters;
        if (nextStop != null && !overshootLatchActive &&
            (mode == BveCabDisplaySettingsRuntime.StopPositionBarAlways ||
             runtime.SignedDistanceToNextStopMeters <=
                StopBarApproachRangeMeters))
        {
            if (!object.ReferenceEquals(stopBarHeldStop, nextStop))
            {
                stopBarHeldStop = nextStop;
                stopBarHeldWasStoppedAtStop = false;
                heldSigned = runtime.SignedDistanceToNextStopMeters;
                heldIsNext = true;
            }
            if (runtime.IsStoppedAtStop)
                stopBarHeldWasStoppedAtStop = true;
        }
        if (stopBarHeldStop != null && !heldIsNext &&
            (stopBarHeldWasStoppedAtStop ||
             heldSigned < -StopBarOvershootLatchMeters ||
             heldSigned > 0.0))
        {
            // Departed after stopping, more than 50 m past the
            // target, or the held station is ahead again behind a
            // nearer stop: hand over to the next stop.
            stopBarHeldStop = null;
            stopBarHeldWasStoppedAtStop = false;
            heldIsNext = false;
        }

        BveRouteTimetableStop displayStop;
        double displaySigned;
        double toleranceMin, toleranceMax;
        bool withinTolerance;
        bool stoppedAtStop;
        bool overshootLatch = false;
        if (stopBarHeldStop != null && !heldIsNext)
        {
            displayStop = stopBarHeldStop;
            displaySigned = heldSigned;
            BveStationStopRuntime.SignedToleranceInterval(
                displayStop, travelDirection,
                out toleranceMin, out toleranceMax);
            withinTolerance = false;
            stoppedAtStop = false;
            overshootLatch = true;
        }
        else if (nextStop != null &&
            (mode == BveCabDisplaySettingsRuntime.StopPositionBarAlways ||
             runtime.SignedDistanceToNextStopMeters <=
                StopBarApproachRangeMeters))
        {
            displayStop = nextStop;
            displaySigned = runtime.SignedDistanceToNextStopMeters;
            toleranceMin = runtime.NextStopToleranceMinSignedMeters;
            toleranceMax = runtime.NextStopToleranceMaxSignedMeters;
            withinTolerance = runtime.IsWithinStopTolerance;
            stoppedAtStop = runtime.IsStoppedAtStop;
        }
        else
        {
            toolkitStopBarRoot.style.display = DisplayStyle.None;
            return;
        }

        toolkitStopBarRoot.style.display = DisplayStyle.Flex;
        Color stateColor = withinTolerance
            ? new Color(0.2f, 0.85f, 0.3f, 1f)
            : new Color(1f, 0.55f, 0.1f, 1f);
        string stationName = StopBarStationName(displayStop);
        string labelText;
        if (overshootLatch)
        {
            labelText = stationName + " 行き過ぎ " +
                FormatStopBarDistanceMeters(displaySigned) + "m";
        }
        else if (withinTolerance && stoppedAtStop)
        {
            labelText = "次停車 " + stationName + " 範囲内・停止中";
        }
        else if (withinTolerance)
        {
            labelText = "次停車 " + stationName + " 範囲内（" +
                (displaySigned > 0.05
                    ? "手前" + FormatStopBarDistanceMeters(displaySigned) + "m"
                    : displaySigned < -0.05
                        ? "行き過ぎ" +
                            FormatStopBarDistanceMeters(displaySigned) + "m"
                        : "目標位置") + "）";
        }
        else if (displaySigned >= 0.0)
        {
            labelText = "次停車 " + stationName + " 残り" +
                FormatStopBarDistanceMeters(displaySigned) + "m";
        }
        else
        {
            labelText = "次停車 " + stationName + " 行き過ぎ " +
                FormatStopBarDistanceMeters(displaySigned) + "m";
        }
        if (toolkitStopBarLabel != null)
        {
            toolkitStopBarLabel.text = labelText;
            toolkitStopBarLabel.style.color = stateColor;
        }
        if (toolkitStopBarToleranceBand != null)
        {
            // Band edges are the tolerance interval in s: the most
            // "still short" end (max s) is on the left, the most
            // "past" end (min s) on the right. A minimum width keeps
            // a zero-margin range visible; the marker colour stays
            // the authoritative in/out signal.
            double bandLeft = StopBarMarkerFraction(toleranceMax);
            double bandRight = StopBarMarkerFraction(toleranceMin);
            double bandWidth = Math.Max(bandRight - bandLeft, 0.015);
            double bandCenter = (bandLeft + bandRight) * 0.5;
            bandLeft = Math.Max(0.0, Math.Min(1.0 - bandWidth,
                bandCenter - bandWidth * 0.5));
            toolkitStopBarToleranceBand.style.left =
                new Length((float)(bandLeft * 100.0), LengthUnit.Percent);
            toolkitStopBarToleranceBand.style.width =
                new Length((float)(bandWidth * 100.0), LengthUnit.Percent);
        }
        if (toolkitStopBarMarker != null)
        {
            toolkitStopBarMarker.style.left = new Length(
                (float)(StopBarMarkerFraction(displaySigned) * 100.0),
                LengthUnit.Percent);
            toolkitStopBarMarker.style.backgroundColor = stateColor;
        }
    }

    // Keeps the slide strips on the black bars beside the height-fitted
    // panel and the diagnostic label wrapped inside the left bar, so
    // diagnostic numbers are readable and never cut off. Widths are
    // percent lengths, matching the bars at any UI scale.
    private void UpdateToolkitSideStripsAndDiagnostics()
    {
        float fallbackLeftEdge = UsesLetterboxedWideLayout
            ? GameplayViewportLeft : Screen.width * 0.14f;
        float fallbackRightEdge = UsesLetterboxedWideLayout
            ? fallbackLeftEdge + GameplayViewportWidth
            : Screen.width - fallbackLeftEdge;
        Rect panelRect = new Rect();
        bool hasPanelRect = cabView &&
            TryComputePanel2Layout(out Texture2D ignoredBackground,
                out float ignoredScale, out float ignoredLeft,
                out float ignoredTop, out panelRect);
        float leftEdge, rightEdge;
        CalculateSideControlEdges(Screen.width, hasPanelRect, panelRect,
            fallbackLeftEdge, fallbackRightEdge,
            out leftEdge, out rightEdge);
        if (Screen.width > 0)
        {
            float leftPercent = leftEdge / Screen.width * 100f;
            float rightPercent =
                (Screen.width - rightEdge) / Screen.width * 100f;
            if (toolkitLeftStrip != null &&
                Math.Abs(leftPercent - toolkitLeftStripPercent) > 0.05f)
            {
                toolkitLeftStripPercent = leftPercent;
                toolkitLeftStrip.style.width =
                    new Length(leftPercent, LengthUnit.Percent);
            }
            if (toolkitRightStrip != null &&
                Math.Abs(rightPercent - toolkitRightStripPercent) > 0.05f)
            {
                toolkitRightStripPercent = rightPercent;
                toolkitRightStrip.style.width =
                    new Length(rightPercent, LengthUnit.Percent);
            }
        }
        if (toolkitStatusLabel == null)
            return;
        float leftBarWidth = hasPanelRect
            ? Math.Max(0f, panelRect.x) : fallbackLeftEdge;
        float diagnosticWidth = CalculateDiagnosticWidthPixels(
            Screen.width, leftBarWidth);
        if (Screen.width > 0)
        {
            float widthPercent = diagnosticWidth / Screen.width * 100f;
            if (Math.Abs(widthPercent - toolkitStatusWidthPercent) > 0.05f)
            {
                toolkitStatusWidthPercent = widthPercent;
                toolkitStatusLabel.style.width =
                    new Length(widthPercent, LengthUnit.Percent);
            }
        }
        string atsStatus = controller.AtsRuntime != null
            ? controller.AtsRuntime.Status : "ATS: --";
        string rawText = BveRuntimeUiToolkit.BuildId + "\n" + atsStatus +
            "\n" + BuildBrakeDoorDiagnosticText() +
            (string.IsNullOrEmpty(renderDiagnosticsSummary)
                ? string.Empty : "\n" + renderDiagnosticsSummary) +
            // The basic-instrument fallback already shows the panel
            // diagnostic inside its box; only add it here when the real
            // panel (and its black bars) is on screen.
            (!hasPanelRect || string.IsNullOrEmpty(panelTextureDiagnostic)
                ? string.Empty : "\n" + panelTextureDiagnostic) +
            (string.IsNullOrEmpty(lastDiagnostic) ? string.Empty :
                "\n" + lastDiagnostic);
        // PanelSettings expands a 1920x1080 reference resolution, so one
        // UI unit is min(screenW/1920, screenH/1080) screen pixels and
        // the 13-unit diagnostic font is that many times 13 pixels.
        float uiScale = Math.Min(Screen.width / 1920f,
            Screen.height / 1080f);
        float fontPixels = 13f * Math.Max(0.25f, uiScale);
        float wrapUnits = Math.Max(14f,
            (diagnosticWidth - 24f * Math.Max(0.25f, uiScale)) /
            fontPixels * 0.92f);
        if (rawText != lastStatusRawText ||
            Math.Abs(wrapUnits - lastStatusWrapUnits) > 0.5f)
        {
            lastStatusRawText = rawText;
            lastStatusWrapUnits = wrapUnits;
            lastStatusWrappedText = WrapDiagnosticText(rawText, wrapUnits);
            toolkitStatusLabel.text = lastStatusWrappedText;
        }
    }

    private void OnDestroyToolkitHud()
    {
        if (toolkitPanelPanelSettings != null)
            Destroy(toolkitPanelPanelSettings);
        toolkitPanelPanelSettings = null;
        toolkitPanelDocument = null;
        toolkitPanelRoot = null;
        toolkitPanelClip = null;
        toolkitPanelBackground = null;
        toolkitPanelElements = null;
        toolkitPanelBlackBars = null;
        toolkitBasicPanelLabel = null;
        if (toolkitPanelSettings != null)
            Destroy(toolkitPanelSettings);
        toolkitPanelSettings = null;
        toolkitDocument = null;
        toolkitHudRoot = null;
        toolkitStopBarRoot = null;
        toolkitStopBarLabel = null;
        toolkitStopBarToleranceBand = null;
        toolkitStopBarMarker = null;
        toolkitLeftStrip = null;
        toolkitRightStrip = null;
        toolkitStatusLabel = null;
    }
#endif
#if !UNITY_2021_3_OR_NEWER
    private void OnGUI()
    {
        if (controller == null || controller.MotionState == null)
            return;

        bool wideLayout = UsesWideControlLayout;
        float viewportWidth = UsesLetterboxedWideLayout
            ? GameplayViewportWidth : Screen.width;

        // The cab panel (with its black side bars) is drawn first in
        // full-screen coordinates; HUD elements then sit on the bars.
        if (cabView)
            DrawCabInstrumentPanel();

        float headerWidth = viewportWidth < 520f ? 100f : 244f;
        if (GUI.Button(new Rect(Screen.width - 244f, 8f, 112f, 38f),
            "路線選択へ"))
        {
            BveWorldRuntime world = BveWorldRuntime.Active;
            if (world != null)
                world.ReturnToSelection();
        }
        if (GUI.Button(new Rect(Screen.width - 126f, 8f, 118f, 38f),
            simulationPaused ? "運転再開" : "一時停止"))
            simulationPaused = !simulationPaused;

        if (simulationPaused)
        {
            float panelWidth = (float)Math.Min(320.0, Math.Max(120.0, (double)Screen.width - 32.0));
            float panelHeight = 112f;
            float panelX = (Screen.width - panelWidth) * 0.5f;
            float panelY = (Screen.height - panelHeight) * 0.5f;
            GUI.Box(new Rect(panelX, panelY, panelWidth, panelHeight),
                "シミュレーション一時停止中");
            GUI.Label(new Rect(panelX + 12f, panelY + 38f,
                panelWidth - 24f, 28f), "列車位置と運転時刻を保持しています。");
            return;
        }

        GUI.Box(new Rect(8f, 8f, headerWidth, 96f), "BVE 運転プレビュー");
        GUI.Label(new Rect(18f, 32f, headerWidth - 20f, 20f),
            "速度 " + (controller.MotionState.SpeedMps * 3.6).ToString("0.0") +
            " km/h  P" + powerNotch + " B" + brakeNotch);
        GUI.Label(new Rect(18f, 54f, headerWidth - 20f, 20f),
            (direction > 0 ? "前進" : "後進") + (cabView ? "  |  運転台視点 (V)" : "  |  追従視点 (V)"));
        string powerCurrent = controller.HasPowerCurrent ?
            controller.PowerCurrentA.ToString("0") + "A" : "--";
        string brakeCurrent = controller.HasBrakeCurrent ?
            controller.BrakeCurrentA.ToString("0") + "A" : "--";
        GUI.Label(new Rect(18f, 76f, headerWidth - 20f, 20f),
            "電流  力行 " + powerCurrent + "  制動 " + brakeCurrent);

        DrawTimetableNextStop(viewportWidth);

        if (wideLayout)
        {
            // Slide strips cover the black bars beside the panel; at
            // exactly 16:9 (or a full-width panel) a minimum overlay
            // zone stays available instead of disabling touch.
            float fallbackLeftEdge = UsesLetterboxedWideLayout
                ? GameplayViewportLeft : Screen.width * 0.18f;
            float fallbackRightEdge = UsesLetterboxedWideLayout
                ? fallbackLeftEdge + GameplayViewportWidth
                : Screen.width - fallbackLeftEdge;
            Rect panelRect = new Rect();
            bool hasPanelRect = cabView &&
                TryComputePanel2Layout(out Texture2D ignoredBackground,
                    out float ignoredScale, out float ignoredLeft,
                    out float ignoredTop, out panelRect);
            float leftEdge, rightEdge;
            CalculateSideControlEdges(Screen.width, hasPanelRect,
                panelRect, fallbackLeftEdge, fallbackRightEdge,
                out leftEdge, out rightEdge);
            DrawSideSlideControl(new Rect(0f, 0f, leftEdge, Screen.height),
                "マスコン", powerNotch,
                controller.MotionConfig == null ? 5 : controller.MotionConfig.PowerNotchCount,
                true);
            DrawSideSlideControl(new Rect(rightEdge, 0f,
                Screen.width - rightEdge, Screen.height),
                "ブレーキ", brakeNotch,
                controller.MotionConfig == null ? 8 : controller.MotionConfig.BrakeNotchCount,
                false);
            // Diagnostics wrapped inside the left black bar, over the
            // strip's lower area, so numbers are not cut off.
            string diagnosticText =
                (controller.AtsRuntime != null
                    ? controller.AtsRuntime.Status : "ATS: --") +
                "\n" + BuildBrakeDoorDiagnosticText() +
                (string.IsNullOrEmpty(renderDiagnosticsSummary)
                    ? string.Empty : "\n" + renderDiagnosticsSummary) +
                (string.IsNullOrEmpty(panelTextureDiagnostic)
                    ? string.Empty : "\n" + panelTextureDiagnostic) +
                (string.IsNullOrEmpty(lastDiagnostic)
                    ? string.Empty : "\n" + lastDiagnostic);
            DrawDiagnosticBoxOnBlackBar(diagnosticText,
                hasPanelRect ? Math.Max(0f, panelRect.x) : leftEdge);
        }
    }

#endif
#if UNITY_2021_3_OR_NEWER
    // Unity 2021+ draws the Panel2 artwork as UI Toolkit elements in a
    // document below the HUD (see BuildToolkitPanel). There is no IMGUI
    // overlay: OnGUI always renders after UI Toolkit panels, so an IMGUI
    // panel covered the HUD, slide strips, diagnostics and settings menu.
#endif

    private static void DrawSideSlideControl(Rect area, string title,
        int currentNotch, int maximumNotch, bool powerControl)
    {
        // Dark backing over the black bar (or panel edge) so the labels
        // stay readable; coordinates are full-screen, offset by area.x.
        Color previousColor = GUI.color;
        GUI.color = new Color(0.02f, 0.035f, 0.05f, 0.5f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
        float centerX = area.x + area.width * 0.5f;
        GUI.Label(new Rect(area.x + 3f, 12f, area.width - 6f, 28f), title);
        GUI.Label(new Rect(area.x + 3f, 42f, area.width - 6f, 30f),
            currentNotch.ToString() + " / " + maximumNotch.ToString());
        // The power lever is intentionally reversed: up reduces power and down increases it.
        // Brake direction follows the conventional strength mapping.
        GUI.Label(new Rect(area.x + 2f, 78f, area.width - 4f, 24f),
            powerControl ? "上: P-" : "上: B+");
        GUI.Label(new Rect(area.x + 2f, area.height - 38f,
            area.width - 4f, 24f),
            powerControl ? "下: P+" : "下: B-");

        float trackTop = 116f;
        float trackBottom = Mathf.Max(trackTop + 40f, area.height - 72f);
        float trackHeight = trackBottom - trackTop;
        GUI.Box(new Rect(centerX - 5f, trackTop, 10f, trackHeight), GUIContent.none);
        int safeMaximum = Mathf.Max(1, maximumNotch);
        for (int i = 0; i <= safeMaximum; i++)
        {
            float y = trackBottom - trackHeight * i / safeMaximum;
            GUI.Label(new Rect(centerX + 7f, y - 9f, area.width * 0.45f, 18f),
                i.ToString());
        }
        float markerY = trackBottom - trackHeight *
            Mathf.Clamp(currentNotch, 0, safeMaximum) / safeMaximum;
        GUI.Box(new Rect(centerX - 13f, markerY - 5f, 26f, 10f),
            powerControl ? "P" : "B");
        GUI.Label(new Rect(area.x + 3f, area.height * 0.5f - 18f,
            area.width - 6f, 36f), "上下に\nスライド");
        GUI.color = previousColor;
    }
}
