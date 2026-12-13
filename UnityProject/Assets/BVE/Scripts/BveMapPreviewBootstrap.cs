using System;
using System.Globalization;
using BVE.Unity.Core;
using BVE.Unity.Geometry;
using BVE.Unity.Import;
using BVE.Unity.Input;
using BVE.Unity.Simulation;
using BVE.Unity.Rendering;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BVE.Unity
{
    public enum BveAutomaticBrakeMode
    {
        Off = 0,
        AllStations = 1,
        PlatformDoorStationsOnly = 2
    }

    /// <summary>
    /// Small scene entry point for testing a directly supplied BVE Map 2.02 route file.
    /// Assign the extracted route's Train_*.txt map file path in the Inspector, then use
    /// the component context menu to load a visible structure preview.
    /// </summary>
    public sealed class BveMapPreviewBootstrap : MonoBehaviour
    {
        [Header("Route input")]
        public string mapFilePath = "BVE/Routes/Train_1107_1.txt"; // Scenario file or direct Map file.
        public bool loadOnStart = true;
        [Header("Visible chainage window")]
        [Min(0f)] public float visibleStartMeters;
        [Min(1f)] public float visibleEndMeters = 1500f;
        [Header("Preview rendering")]
        public bool createPreviewCameraIfMissing = true;
        public bool createGround = true;
        public float trackSampleSpacingMeters = 0.5f;
        [Header("Cab camera")]
        [Min(0.5f)] public float cabCameraHeightMeters = 2.45f;
        [Range(2f, 25f)] public float cabCameraPitchDegrees = 12f;
        [Header("Realtime shadow rendering")]
        public bool enableRealtimeShadows = true;
        public LightShadows realtimeShadowType = LightShadows.Soft;
        [Range(0.1f, 1f)] public float realtimeShadowStrength = 0.85f;
        [Range(25f, 500f)] public float realtimeShadowDistanceMeters = 140f;
        [Range(0f, 4f)] public int realtimeShadowCascadeCount = 2;
        [Header("Prototype train simulation")]
        public bool enablePrototypeDynamics = true;
        [Min(1f)] public float previewSpeedLimitKmh = 120f;
        public float previewGradePermille;
        [Header("Automatic speed-limit protection")]
        public bool automaticSpeedLimitProtectionEnabled = true;
        [Range(0.1f, 1.2f)] public float automaticSpeedLimitDecelerationMps2 = 0.7f;
        [Header("Automatic station braking")]
        public BveAutomaticBrakeMode automaticBrakeMode = BveAutomaticBrakeMode.Off;
        [Tooltip("Comma- or semicolon-separated BVE station keys or display names with platform doors.")]
        public string platformDoorStationNames = "";
        [Range(0.1f, 1.0f)] public float automaticBrakeDecelerationMps2 = 0.65f;
        [Range(0.1f, 1.0f)] public float automaticBrakeHoldRatio = 0.35f;
        private GameObject generatedTrack;
        private GameObject generatedGround;
        private readonly List<Material> generatedMaterials = new List<Material>();
        private string statusMessage = "BVE路線データを確認しています...";
        private string vehicleSummary = String.Empty;
        private BveTrainDynamics trainDynamics;
        private BveControllerInputRouter inputRouter;
        private BvePanelOnGuiRenderer panelRenderer;
        private BveVehicleAudioRuntime vehicleAudioRuntime;
        private BveRouteRuntimeProfile routeRuntimeProfile;
        private BveRouteTrafficRuntime routeTrafficRuntime;
        private string importedPackageRoot = String.Empty;
        private BveRouteDocument loadedRouteDocument;
        private BveStructureSceneRenderer structureSceneRenderer;
        private BveTrackGeometry loadedTrackGeometry;
        private SortedDictionary<string, BveTrackGeometry> loadedTrackGeometries;
        private readonly List<BveTrackMeshRenderer> generatedTrackRenderers =
            new List<BveTrackMeshRenderer>();
        private double loadedRouteLengthMeters;
        private double lastTrackWindowStartMeters = Double.NaN;
        private double lastStructureWindowStartMeters = Double.NaN;
        private const double TrackWindowRebuildThresholdMeters = 25.0;
        private const double StructureWindowRebuildThresholdMeters = 250.0;
        private readonly HashSet<string> loggedStructureDiagnostics =
            new HashSet<string>(StringComparer.Ordinal);
        private bool settingsVisible;
        private bool controllerSettingsVisible;
        private Vector2 controllerSettingsScroll;
        private string controllerPowerAxisPathInput = String.Empty;
        private string controllerBrakeAxisPathInput = String.Empty;
        private bool controllerInvertPowerAxis;
        private bool controllerInvertBrakeAxis;
        private float controllerAxisDeadZone = 0.06f;
        private float controllerPowerAxisMinimum = -1f;
        private float controllerPowerAxisMaximum = 1f;
        private float controllerBrakeAxisMinimum = 0f;
        private float controllerBrakeAxisMaximum = 1f;
        private int touchPowerNotch;
        private int touchBrakeNotch;
        private int reverserPosition;
        private bool hornButtonActive;
        private bool touchEmergencyBrake;
        private bool headlightsEnabled;
        private string stationDwellStationKey = String.Empty;
        private double stationDwellDistanceMeters = Double.NaN;
        private float stationDwellRemainingSeconds;
        private bool stationDwellStarted;
        private double simulationElapsedSeconds;
        private bool timetableClockAvailable;
        private int timetableStartSeconds;
        private string timetableAnchorStationKey = String.Empty;
        private double timetableAnchorDistanceMeters = Double.NaN;
        private string timetableStartTimeInput = "08:00:00";
        private bool timetableStartTimeOverridden;
        private bool operationStarted;
        private bool operationPaused;
        private bool operationFinished;
        private bool operationResultVisible;
        private int resultScheduledEvents;
        private int resultOnTimeEvents;
        private int resultEarlyEvents;
        private int resultLateEvents;
        private readonly HashSet<string> resultArrivalObserved = new HashSet<string>();
        private readonly HashSet<string> resultArrivalRecorded = new HashSet<string>();
        private readonly HashSet<string> resultDepartureRecorded = new HashSet<string>();
        private readonly List<string> resultEventLines = new List<string>();
        private Vector2 resultScrollPosition;
        private double resultDistanceMeters;
        private double resultElapsedSeconds;
        private bool previousResultVisible;
        private bool operationHistoryVisible;
        private Vector2 operationHistoryScroll;
        private readonly List<SavedOperationResult> operationResultHistory =
            new List<SavedOperationResult>();
        private SavedOperationResult previousOperationResult;

        [Serializable]
        private sealed class OperationResultHistory
        {
            public SavedOperationResult[] items;
        }

        [Serializable]
        private sealed class SavedOperationResult
        {
            public string savedAt;
            public string routeName;
            public double elapsedSeconds;
            public double distanceMeters;
            public int scheduledEvents;
            public int onTimeEvents;
            public int earlyEvents;
            public int lateEvents;
            public string[] eventLines;
        }

        private const string SavedOperationResultKey = "BVE58Android.OperationResult.Latest";
        private const int MaximumSavedOperationResults = 20;
        private const string SettingsPrefix = "BVE58Android.Settings.";

        private void Start()
        {
            LoadUserSettings();
            controllerInvertPowerAxis = PlayerPrefs.GetInt(
                SettingsPrefix + "ControllerInvertPower", 0) != 0;
            controllerInvertBrakeAxis = PlayerPrefs.GetInt(
                SettingsPrefix + "ControllerInvertBrake", 0) != 0;
            controllerAxisDeadZone = PlayerPrefs.GetFloat(
                SettingsPrefix + "ControllerDeadZone", 0.06f);
            controllerPowerAxisMinimum = PlayerPrefs.GetFloat(
                SettingsPrefix + "ControllerPowerAxisMinimum", -1f);
            controllerPowerAxisMaximum = PlayerPrefs.GetFloat(
                SettingsPrefix + "ControllerPowerAxisMaximum", 1f);
            controllerBrakeAxisMinimum = PlayerPrefs.GetFloat(
                SettingsPrefix + "ControllerBrakeAxisMinimum", 0f);
            controllerBrakeAxisMaximum = PlayerPrefs.GetFloat(
                SettingsPrefix + "ControllerBrakeAxisMaximum", 1f);
            LoadPreviousOperationResult();
            if (Application.platform == RuntimePlatform.Android &&
                GetComponent<BveAndroidRouteImportController>() == null)
                gameObject.AddComponent<BveAndroidRouteImportController>();

            if (loadOnStart) LoadRoutePreview();
        }

        private void LateUpdate()
        {
            UpdateCabCamera();
        }

        private void UpdateCabCamera()
        {
            if (loadedTrackGeometry == null || trainDynamics == null) return;
            Camera camera = Camera.main;
            if (camera == null) return;

            BveTrackGeometry.TrackSample sample;
            try
            {
                sample = loadedTrackGeometry.SampleAt(
                    Math.Max(0.0, trainDynamics.DistanceMeters));
            }
            catch (Exception)
            {
                return;
            }

            // Keep the view at a driver's eye point on the active route. A pre-existing
            // MainCamera must not remain at the Unity scene origin while the route is elsewhere.
            Vector3 forward = new Vector3(
                Mathf.Sin(sample.HeadingRadians),
                Mathf.Clamp((float)(sample.GradePermille / 1000.0), -0.25f, 0.25f),
                Mathf.Cos(sample.HeadingRadians));
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            camera.transform.position = sample.Position +
                Vector3.up * Mathf.Max(0.5f, cabCameraHeightMeters);
            camera.transform.rotation = Quaternion.LookRotation(
                forward.normalized, Vector3.up) *
                Quaternion.Euler(Mathf.Clamp(cabCameraPitchDegrees, 2f, 25f), 0f, 0f);
            camera.nearClipPlane = Mathf.Max(0.05f, camera.nearClipPlane);
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 2500f);
        }

        private void Update()
        {
            UpdateHeadlightRig();
            if (!operationStarted || operationPaused || operationFinished)
            {
                UpdateTrafficSignalAspects();
                return;
            }
            if (routeTrafficRuntime != null && loadedRouteLengthMeters > 0.0)
                routeTrafficRuntime.Step(Time.deltaTime, loadedRouteLengthMeters);
            if (!enablePrototypeDynamics || trainDynamics == null)
            {
                UpdateTrafficSignalAspects();
                return;
            }
            if (inputRouter != null) inputRouter.ApplyTo(trainDynamics);
            if (Time.deltaTime > 0f && !Single.IsNaN(Time.deltaTime) && !Single.IsInfinity(Time.deltaTime))
                simulationElapsedSeconds += Time.deltaTime;
            float grade = routeRuntimeProfile != null
                ? routeRuntimeProfile.GetGradePermille(trainDynamics.DistanceMeters)
                : previewGradePermille;
            float speedLimit = routeRuntimeProfile != null
                ? routeRuntimeProfile.GetSpeedLimitKmh(trainDynamics.DistanceMeters, previewSpeedLimitKmh)
                : Mathf.Max(1f, previewSpeedLimitKmh);
            UpdateStationDwell(Time.deltaTime);
            float automaticBrake = Mathf.Max(
                CalculateAutomaticStationBrakeRatio(),
                CalculateAutomaticSpeedLimitBrakeRatio(speedLimit));
            trainDynamics.SetAutomaticBrakeRatio(automaticBrake);
            trainDynamics.Step(Time.deltaTime, grade, speedLimit);
            UpdateTimetableResultTracking();
            UpdateTrafficSignalAspects();
            if (vehicleAudioRuntime != null)
                vehicleAudioRuntime.UpdateTrainState(
                    trainDynamics.SpeedMps, trainDynamics.PowerNotch,
                    trainDynamics.BrakeNotch, trainDynamics.BrakeNotches);
            UpdateVisibleTrackWindow();
            UpdateVisibleStructureWindow();
        }

        private float CalculateAutomaticSpeedLimitBrakeRatio(float currentLimitKmh)
        {
            if (!automaticSpeedLimitProtectionEnabled || routeRuntimeProfile == null ||
                trainDynamics == null || trainDynamics.EmergencyBrakeApplied ||
                trainDynamics.SpeedMps <= 0.1f)
                return 0f;

            double limitDistance;
            float nextLimitKmh;
            if (!routeRuntimeProfile.TryGetNextLowerSpeedLimit(
                trainDynamics.DistanceMeters, currentLimitKmh,
                out limitDistance, out nextLimitKmh))
                return 0f;

            double remaining = limitDistance - trainDynamics.DistanceMeters;
            if (remaining <= 0.5) return 0f;

            double targetSpeedMps = nextLimitKmh / 3.6;
            double currentSpeedMps = trainDynamics.SpeedMps;
            if (currentSpeedMps <= targetSpeedMps) return 0f;

            double requiredDeceleration =
                (currentSpeedMps * currentSpeedMps - targetSpeedMps * targetSpeedMps) /
                Math.Max(1.0, 2.0 * remaining);
            float deceleration = Mathf.Clamp((float)requiredDeceleration,
                0f, Mathf.Clamp(automaticSpeedLimitDecelerationMps2, 0.1f, 1.2f));
            float requestedForce = deceleration * trainDynamics.VehicleMassKg;
            return Mathf.Clamp01(requestedForce /
                Mathf.Max(1f, trainDynamics.MaximumServiceBrakeForceN));
        }

        private float CalculateAutomaticStationBrakeRatio()
        {
            if (automaticBrakeMode == BveAutomaticBrakeMode.Off ||
                routeRuntimeProfile == null || trainDynamics == null ||
                trainDynamics.EmergencyBrakeApplied)
                return 0f;

            BveStationStopInfo station;
            if (!routeRuntimeProfile.TryGetNextStationStop(trainDynamics.DistanceMeters, out station))
                return 0f;
            if (automaticBrakeMode == BveAutomaticBrakeMode.PlatformDoorStationsOnly &&
                !station.HasPlatformDoors)
                return 0f;

            double remaining = station.DistanceMeters - trainDynamics.DistanceMeters;
            bool insideStopArea = remaining <= station.RearToleranceMeters &&
                remaining >= -station.FrontToleranceMeters;
            if (insideStopArea)
            {
                // Keep braking while the train settles and throughout the configured
                // station dwell. Once the dwell expires, the driver may depart normally.
                if (trainDynamics.SpeedMps > 0.15f)
                    return Mathf.Max(0.7f, Mathf.Clamp01(automaticBrakeHoldRatio));
                // Never release station holding force while a platform door is open
                // or still closing, even if the scheduled dwell timer has elapsed.
                return stationDwellRemainingSeconds > 0f ||
                    !trainDynamics.DoorsClosed || trainDynamics.DoorsClosing
                    ? Mathf.Clamp01(automaticBrakeHoldRatio) : 0f;
            }
            if (remaining <= 0.5 || trainDynamics.SpeedMps <= 0.1f)
                return 0f;

            float deceleration = Mathf.Clamp(automaticBrakeDecelerationMps2, 0.1f, 1.0f);
            double targetSpeedSquared = 2.0 * deceleration * remaining;
            double requiredDeceleration = (trainDynamics.SpeedMps * trainDynamics.SpeedMps) /
                Math.Max(1.0, 2.0 * remaining);
            if (trainDynamics.SpeedMps * trainDynamics.SpeedMps <= targetSpeedSquared)
                return 0f;

            // Convert requested deceleration into a normalized service-brake request.
            // This is a prototype stopping aid; vehicle-specific brake force calibration
            // and exact BVE station-stop semantics are still required.
            float requestedForce = (float)requiredDeceleration * trainDynamics.VehicleMassKg;
            return Mathf.Clamp01(requestedForce / Mathf.Max(1f, trainDynamics.MaximumServiceBrakeForceN));
        }

        private bool IsSameDwellStation(BveStationStopInfo station)
        {
            return station != null &&
                String.Equals(stationDwellStationKey, station.StationKey,
                    StringComparison.OrdinalIgnoreCase) &&
                !Double.IsNaN(stationDwellDistanceMeters) &&
                Math.Abs(stationDwellDistanceMeters - station.DistanceMeters) < 0.01;
        }

        private void UpdateStationDwell(float deltaTime)
        {
            if (automaticBrakeMode == BveAutomaticBrakeMode.Off ||
                routeRuntimeProfile == null || trainDynamics == null)
            {
                stationDwellStationKey = String.Empty;
                stationDwellDistanceMeters = Double.NaN;
                stationDwellRemainingSeconds = 0f;
                stationDwellStarted = false;
                return;
            }

            BveStationStopInfo station;
            if (!routeRuntimeProfile.TryGetNextStationStop(
                trainDynamics.DistanceMeters, out station) ||
                (automaticBrakeMode == BveAutomaticBrakeMode.PlatformDoorStationsOnly &&
                    !station.HasPlatformDoors))
            {
                stationDwellStationKey = String.Empty;
                stationDwellDistanceMeters = Double.NaN;
                stationDwellRemainingSeconds = 0f;
                stationDwellStarted = false;
                return;
            }

            double remaining = station.DistanceMeters - trainDynamics.DistanceMeters;
            bool insideStopArea = remaining <= station.RearToleranceMeters &&
                remaining >= -station.FrontToleranceMeters;
            if (!insideStopArea)
            {
                if (!IsSameDwellStation(station))
                {
                    stationDwellStationKey = String.Empty;
                    stationDwellDistanceMeters = Double.NaN;
                    stationDwellRemainingSeconds = 0f;
                    stationDwellStarted = false;
                }
                return;
            }

            if (!IsSameDwellStation(station))
            {
                stationDwellStationKey = station.StationKey ?? String.Empty;
                stationDwellDistanceMeters = station.DistanceMeters;
                stationDwellRemainingSeconds = 0f;
                stationDwellStarted = false;
            }

            // Start the timetable dwell only after the train has settled inside
            // the station's configured stopping window.
            if (!stationDwellStarted && trainDynamics.SpeedMps <= 0.15f)
            {
                stationDwellStarted = true;
                stationDwellRemainingSeconds = Mathf.Clamp(
                    (float)Math.Max(0.0, station.StoppageSeconds), 0f, 3600f);
            }

            if (stationDwellStarted && stationDwellRemainingSeconds > 0f &&
                !Single.IsNaN(deltaTime) && !Single.IsInfinity(deltaTime) &&
                deltaTime > 0f)
            {
                stationDwellRemainingSeconds = Mathf.Max(0f,
                    stationDwellRemainingSeconds - Mathf.Min(deltaTime, 0.25f));
            }
        }

        private void InitializeTrainRuntime(BveVehiclePerformance performance)
        {
            if (!enablePrototypeDynamics) return;
            trainDynamics = new BveTrainDynamics(performance ?? new BveVehiclePerformance());
            reverserPosition = trainDynamics.ReverserPosition;
            inputRouter = GetComponent<BveControllerInputRouter>();
            if (inputRouter == null)
                inputRouter = gameObject.AddComponent<BveControllerInputRouter>();
            inputRouter.ConfigureNotches(trainDynamics.PowerNotches, trainDynamics.BrakeNotches);
            inputRouter.ConfigureAxisCalibration(controllerInvertPowerAxis,
                controllerInvertBrakeAxis, controllerAxisDeadZone);
            inputRouter.ConfigureAxisRanges(controllerPowerAxisMinimum,
                controllerPowerAxisMaximum, controllerBrakeAxisMinimum,
                controllerBrakeAxisMaximum);
            inputRouter.SetCustomAxisPaths(
                PlayerPrefs.GetString(SettingsPrefix + "ControllerPowerAxis", String.Empty),
                PlayerPrefs.GetString(SettingsPrefix + "ControllerBrakeAxis", String.Empty));
            touchPowerNotch = Mathf.Clamp(touchPowerNotch, 0, trainDynamics.PowerNotches);
            touchBrakeNotch = Mathf.Clamp(touchBrakeNotch, 0, trainDynamics.BrakeNotches);
            if (panelRenderer != null)
                panelRenderer.BindDynamics(trainDynamics);
        }

        /// <summary>
        /// Loads a route entry point returned by BveRoutePackageInstaller.
        /// The path is absolute so the installed package's relative references remain rooted correctly.
        /// </summary>
        public void LoadRoutePreviewFromPath(string absoluteMapPath)
        {
            LoadRoutePreviewFromPath(absoluteMapPath, null);
        }

        public void LoadRoutePreviewFromPath(string absoluteMapPath, string packageRootDirectory)
        {
            if (String.IsNullOrWhiteSpace(absoluteMapPath))
            {
                statusMessage = "読み込む路線ファイルが指定されていません。";
                return;
            }
            mapFilePath = absoluteMapPath;
            importedPackageRoot = String.IsNullOrWhiteSpace(packageRootDirectory)
                ? String.Empty : Path.GetFullPath(packageRootDirectory);
            LoadRoutePreview();
        }

        /// <summary>
        /// Loads a selected route and reports whether a route was actually built.
        /// </summary>
        public bool TryLoadRoutePreviewFromPath(string absoluteMapPath)
        {
            return TryLoadRoutePreviewFromPath(absoluteMapPath, null);
        }

        public bool TryLoadRoutePreviewFromPath(string absoluteMapPath, string packageRootDirectory)
        {
            if (String.IsNullOrWhiteSpace(absoluteMapPath))
            {
                statusMessage = "読み込む路線ファイルが指定されていません。";
                return false;
            }
            mapFilePath = absoluteMapPath;
            importedPackageRoot = String.IsNullOrWhiteSpace(packageRootDirectory)
                ? String.Empty : Path.GetFullPath(packageRootDirectory);
            LoadRoutePreview();
            return statusMessage.StartsWith("読み込み完了:", StringComparison.Ordinal);
        }

        [ContextMenu("Load BVE Map Preview")]
        public void LoadRoutePreview()
        {
            if (String.IsNullOrWhiteSpace(mapFilePath))
            {
                Debug.LogError("Set Map File Path before loading the BVE preview.", this);
                return;
            }

            statusMessage = "路線を解析しています...";
            if (structureSceneRenderer == null)
                structureSceneRenderer = GetComponent<BveStructureSceneRenderer>();
            if (structureSceneRenderer != null)
                structureSceneRenderer.ClearInstances();
            loadedRouteDocument = null;
            lastStructureWindowStartMeters = Double.NaN;
            loggedStructureDiagnostics.Clear();
            loadedTrackGeometries = null;
            generatedTrackRenderers.Clear();
            try
            {
                if (createPreviewCameraIfMissing) EnsurePreviewCamera();
                ApplyRealtimeShadowSettings();
                string resolvedMapPath = Path.IsPathRooted(mapFilePath)
                    ? mapFilePath : Path.Combine(Application.persistentDataPath, mapFilePath);
                if (!File.Exists(resolvedMapPath))
                {
                    statusMessage = "路線ファイルが見つかりません。\n" +
                        Path.Combine(Application.persistentDataPath, mapFilePath) +
                        "\n\nBVE/Routes フォルダへ路線データを配置してください。";
                    BuildFallbackPreview();
                    Debug.LogWarning(statusMessage, this);
                    return;
                }
                var parser = new BveMapParser();
                string firstLine;
                using (var reader = new StreamReader(resolvedMapPath, true))
                    firstLine = (reader.ReadLine() ?? String.Empty).TrimStart('\uFEFF').Trim();
                bool isScenario = firstLine.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase);
                BveRouteDocument route = isScenario
                    ? parser.LoadScenario(resolvedMapPath, importedPackageRoot)
                    : parser.LoadMapFile(resolvedMapPath, importedPackageRoot);
                loadedRouteDocument = route;

                vehicleSummary = String.Empty;
                trainDynamics = null;
                routeRuntimeProfile = null;
                stationDwellStationKey = String.Empty;
                stationDwellDistanceMeters = Double.NaN;
                stationDwellRemainingSeconds = 0f;
                stationDwellStarted = false;
                simulationElapsedSeconds = 0.0;
                operationStarted = false;
                operationPaused = false;
                operationFinished = false;
                operationResultVisible = false;
                resultScheduledEvents = 0;
                resultOnTimeEvents = 0;
                resultEarlyEvents = 0;
                resultLateEvents = 0;
                resultArrivalObserved.Clear();
                resultArrivalRecorded.Clear();
                resultDepartureRecorded.Clear();
                resultEventLines.Clear();
                resultScrollPosition = Vector2.zero;
                resultDistanceMeters = 0.0;
                resultElapsedSeconds = 0.0;
                timetableClockAvailable = false;
                timetableStartSeconds = 0;
                timetableAnchorStationKey = String.Empty;
                timetableAnchorDistanceMeters = Double.NaN;
                timetableStartTimeOverridden = false;
                if (!String.IsNullOrEmpty(route.VehicleFilePath))
                {
                    BveVehicleDocument vehicle = new BveVehicleParser().Load(route.VehicleFilePath, importedPackageRoot);
                    InitializeTrainRuntime(vehicle.FallbackPerformance);
                    vehicleAudioRuntime = GetComponent<BveVehicleAudioRuntime>();
                    if (vehicleAudioRuntime == null)
                        vehicleAudioRuntime = gameObject.AddComponent<BveVehicleAudioRuntime>();
                    vehicleAudioRuntime.Configure(vehicle.SoundEntries);
                    vehicleSummary = "車両: " + vehicle.Title + " / 参照 " + vehicle.References.Count + " 件";
                    if (vehicle.SoundEntries.Count > 0)
                        vehicleSummary += " / 音声参照 " + vehicle.SoundEntries.Count + " 件";
                    foreach (string diagnostic in vehicle.Diagnostics)
                        Debug.LogWarning("[BVE Vehicle] " + diagnostic, this);

                    BveVehicleFileReference panelReference = vehicle.FindReference("Panel");
                    if (panelReference != null && panelReference.Exists)
                    {
                        string vehicleRoot = Path.GetDirectoryName(route.VehicleFilePath);
                        // Imported packages may intentionally share panel images across folders.
                        // Keep those references inside the ZIP root, not only the vehicle folder.
                        string panelAssetRoot = String.IsNullOrEmpty(importedPackageRoot)
                            ? vehicleRoot : importedPackageRoot;
                        BvePanelDocument panel = new BvePanelParser().Load(
                            panelReference.ResolvedPath, panelAssetRoot);
                        int availableImages = 0;
                        for (int i = 0; i < panel.Elements.Count; i++)
                            availableImages += panel.Elements[i].ImagePaths.Count;
                        vehicleSummary += " / パネル計器 " + panel.Elements.Count +
                            " 件 / 画像参照 " + availableImages + " 件";
                        panelRenderer = GetComponent<BvePanelOnGuiRenderer>();
                        if (panelRenderer == null)
                            panelRenderer = gameObject.AddComponent<BvePanelOnGuiRenderer>();
                        panelRenderer.Configure(panel, new BvePanelRuntimeState());
                        if (trainDynamics != null) panelRenderer.BindDynamics(trainDynamics);
                        foreach (string diagnostic in panel.Diagnostics)
                            Debug.LogWarning("[BVE Panel] " + diagnostic, this);
                        foreach (string diagnostic in panelRenderer.Diagnostics)
                            Debug.LogWarning("[BVE Panel Renderer] " + diagnostic, this);
                    }
                }
                else
                {
                    InitializeTrainRuntime(new BveVehiclePerformance());
                }
                foreach (string diagnostic in route.Diagnostics)
                    Debug.LogWarning("[BVE Route] " + diagnostic, this);

                if (route.Events.Count == 0)
                {
                    statusMessage = "路線データに読み込めるイベントがありません。Map 2.02形式か確認してください。";
                    Debug.LogError("No route events were loaded. Check the selected Map 2.02 file.", this);
                    return;
                }

                loadedTrackGeometries = BveTrackGeometryBuilder.BuildAll(route);
                foreach (string diagnostic in BveRouteValidator.ValidateAllTracks(route, loadedTrackGeometries))
                    Debug.LogWarning("[BVE Route Validation] " + diagnostic, this);
                BveTrackGeometry geometry;
                if (!loadedTrackGeometries.TryGetValue("0", out geometry))
                    geometry = BveTrackGeometryBuilder.Build(route);
                loadedTrackGeometry = geometry;
                loadedRouteLengthMeters = Math.Max(0.0, route.LengthMeters);
                if (trainDynamics != null)
                    trainDynamics.SetRouteLength(loadedRouteLengthMeters);
                routeRuntimeProfile = new BveRouteRuntimeProfile(route, geometry);
                routeTrafficRuntime = new BveRouteTrafficRuntime(routeRuntimeProfile);
                ConfigureTimetableClock();
                routeRuntimeProfile.SetPlatformDoorStations(platformDoorStationNames);
                statusMessage = "読み込み完了: " + route.Title + " / " + route.Events.Count + " commands";
                BveAndroidRouteImportController routeImporter =
                    GetComponent<BveAndroidRouteImportController>();
                if (routeImporter != null) routeImporter.HideImporter();
                BuildTrackPreview(geometry, route.LengthMeters);
                if (createPreviewCameraIfMissing) EnsurePreviewCamera();
                UpdateCabCamera();
                if (createGround) EnsureGround(route.LengthMeters);
                if (structureSceneRenderer == null)
                    structureSceneRenderer = GetComponent<BveStructureSceneRenderer>();
                if (structureSceneRenderer == null)
                    structureSceneRenderer = gameObject.AddComponent<BveStructureSceneRenderer>();

                double initialStructureStart = Math.Max(0.0,
                    Math.Min(loadedRouteLengthMeters, visibleStartMeters));
                double initialStructureEnd = Math.Max(initialStructureStart,
                    Math.Min(loadedRouteLengthMeters,
                        Math.Max(visibleEndMeters, visibleStartMeters + 10.0)));
                if (initialStructureEnd - initialStructureStart < 10.0)
                    initialStructureStart = Math.Max(0.0,
                        initialStructureEnd - Math.Min(10.0, loadedRouteLengthMeters));
                structureSceneRenderer.Build(route, geometry, loadedTrackGeometries,
                    initialStructureStart, initialStructureEnd);
                if (routeRuntimeProfile != null)
                    structureSceneRenderer.BuildSignals(route, routeRuntimeProfile, geometry,
                        loadedTrackGeometries, initialStructureStart, initialStructureEnd);
                lastStructureWindowStartMeters = initialStructureStart;
                ApplyShadowCastingToGeneratedRenderers();

                int trackVertexCount = 0;
                int sleeperVertexCount = 0;
                for (int i = 0; i < generatedTrackRenderers.Count; i++)
                {
                    BveTrackMeshRenderer trackRenderer = generatedTrackRenderers[i];
                    if (trackRenderer == null) continue;
                    trackVertexCount += trackRenderer.GeneratedTrackVertexCount;
                    sleeperVertexCount += trackRenderer.GeneratedSleeperVertexCount;
                }
                Camera activeCamera = Camera.main;
                Debug.Log("[BVE Render Diagnostics] trackMeshes=" + generatedTrackRenderers.Count +
                    " / trackVertices=" + trackVertexCount +
                    " / sleeperVertices=" + sleeperVertexCount +
                    " / loadedModels=" + structureSceneRenderer.LoadedModelInstanceCount +
                    " / loadedStructures=" + structureSceneRenderer.LoadedStructureInstanceCount +
                    " / signalModels=" + structureSceneRenderer.LoadedSignalModelInstanceCount +
                    " / structureAssets=" + route.StructureAssets.Count +
                    " / structurePlacements=" + route.StructurePlacements.Count +
                    " / camera=" + (activeCamera != null
                        ? activeCamera.transform.position.ToString("F1") : "missing"), this);
                if (trackVertexCount == 0)
                    Debug.LogError("[BVE Render Diagnostics] Track mesh contains no vertices. " +
                        "Check parsed Curve/Gradient and track geometry data.", this);

                LogStructureDiagnostics();
                statusMessage = "読み込み完了: " + route.Title +
                    " / 構造物 " + structureSceneRenderer.LoadedStructureInstanceCount +
                    " 個 / 信号モデル " + structureSceneRenderer.LoadedSignalModelInstanceCount + " 個";
                Debug.Log("BVE preview loaded: " + route.Title +
                    " / events=" + route.Events.Count +
                    " / structures=" + route.StructurePlacements.Count +
                    " / repeaters=" + route.RepeaterSegments.Count +
                    " / visible=" + visibleStartMeters + "-" + visibleEndMeters + " m", this);
            }
            catch (Exception ex)
            {
                statusMessage = "路線の読み込みに失敗しました: " + ex.Message;
                Debug.LogException(ex, this);
            }
        }

        /// <summary>
        /// Supplies a forward-moving traffic train to the route occupancy model.
        /// Position is the train's front chainage; length extends backward from it.
        /// The player train is deliberately not inserted as preceding traffic.
        /// </summary>
        public bool SetTrafficTrainPosition(string trainId, double frontChainageMeters,
            double trainLengthMeters)
        {
            return routeTrafficRuntime != null &&
                routeTrafficRuntime.SetTrainPosition(trainId, frontChainageMeters, trainLengthMeters);
        }

        /// <summary>
        /// Adds a simple autonomous forward-running traffic train for signal/occupancy
        /// testing. This is not yet populated from BVE timetable data.
        /// </summary>
        public bool AddTrafficTrain(string trainId, double frontChainageMeters,
            double trainLengthMeters, double initialSpeedMetersPerSecond,
            double maximumSpeedMetersPerSecond, double accelerationMetersPerSecondSquared)
        {
            return routeTrafficRuntime != null && routeTrafficRuntime.SetTrainMotion(
                trainId, frontChainageMeters, trainLengthMeters, initialSpeedMetersPerSecond,
                maximumSpeedMetersPerSecond, accelerationMetersPerSecondSquared);
        }

        /// <summary>
        /// Adds an autonomous traffic train and synchronizes its timetable clock
        /// to the supplied seconds-since-midnight start time.
        /// </summary>
        public bool AddTrafficTrain(string trainId, double frontChainageMeters,
            double trainLengthMeters, double initialSpeedMetersPerSecond,
            double maximumSpeedMetersPerSecond, double accelerationMetersPerSecondSquared,
            int timetableStartSecondsSinceMidnight)
        {
            if (routeTrafficRuntime == null || !routeTrafficRuntime.SetTrainMotion(
                trainId, frontChainageMeters, trainLengthMeters, initialSpeedMetersPerSecond,
                maximumSpeedMetersPerSecond, accelerationMetersPerSecondSquared))
                return false;

            if (routeTrafficRuntime.SetTrainTimetableStartTime(
                trainId, timetableStartSecondsSinceMidnight))
                return true;

            routeTrafficRuntime.RemoveTrain(trainId);
            return false;
        }

        /// <summary>
        /// Applies or resets timetable synchronization for an existing autonomous train.
        /// </summary>
        public bool SetTrafficTrainTimetableStartTime(string trainId,
            int startSecondsSinceMidnight)
        {
            return routeTrafficRuntime != null &&
                routeTrafficRuntime.SetTrainTimetableStartTime(
                    trainId, startSecondsSinceMidnight);
        }

        /// <summary>
        /// Adds an autonomous traffic train immediately before the next station
        /// with a usable clock time. Registration is limited to 0.75 metres before
        /// that stop marker so the timetable clock is not started far in advance.
        /// </summary>
        public bool AddTrafficTrainUsingRouteTimetable(string trainId,
            double frontChainageMeters, double trainLengthMeters,
            double initialSpeedMetersPerSecond, double maximumSpeedMetersPerSecond,
            double accelerationMetersPerSecondSquared)
        {
            if (routeTrafficRuntime == null || routeRuntimeProfile == null ||
                Double.IsNaN(frontChainageMeters) || Double.IsInfinity(frontChainageMeters) ||
                frontChainageMeters < 0.0)
                return false;

            IList<BveStationStopInfo> stations = routeRuntimeProfile.GetStationStops();
            if (stations == null) return false;

            const double timetableRegistrationWindowMeters = 0.75;
            for (int i = 0; i < stations.Count; i++)
            {
                BveStationStopInfo station = stations[i];
                if (station == null) continue;
                double distanceToStop = station.DistanceMeters - frontChainageMeters;
                if (distanceToStop <= 0.0 ||
                    distanceToStop > timetableRegistrationWindowMeters)
                    continue;

                int timetableOriginSeconds;
                if (station.ParsedArrivalTime.Kind == BveStationTimeKind.ClockTime)
                    timetableOriginSeconds = station.ParsedArrivalTime.SecondsSinceMidnight;
                else if (station.ParsedDepartureTime.Kind == BveStationTimeKind.ClockTime)
                    timetableOriginSeconds = station.ParsedDepartureTime.SecondsSinceMidnight;
                else
                    continue;

                return AddTrafficTrain(trainId, frontChainageMeters, trainLengthMeters,
                    initialSpeedMetersPerSecond, maximumSpeedMetersPerSecond,
                    accelerationMetersPerSecondSquared, timetableOriginSeconds);
            }

            return false;
        }

        public bool RemoveTrafficTrain(string trainId)
        {
            return routeTrafficRuntime != null && routeTrafficRuntime.RemoveTrain(trainId);
        }

        /// <summary>
        /// Exposes a traffic train's live state to HUD, debug panels and other
        /// Unity components without allowing them to modify the simulation state.
        /// Speeds are returned in metres per second.
        /// </summary>
        public bool TryGetTrafficTrainState(string trainId,
            out double frontChainageMeters, out double trainLengthMeters,
            out double speedMetersPerSecond, out bool isAutonomous, out bool isTerminal)
        {
            frontChainageMeters = 0.0;
            trainLengthMeters = 0.0;
            speedMetersPerSecond = 0.0;
            isAutonomous = false;
            isTerminal = false;
            return routeTrafficRuntime != null &&
                routeTrafficRuntime.TryGetTrainState(trainId, out frontChainageMeters,
                    out trainLengthMeters, out speedMetersPerSecond,
                    out isAutonomous, out isTerminal);
        }

        /// <summary>
        /// Returns a sorted snapshot of all registered traffic trains for management UI.
        /// Each returned record is a detached copy of the simulation state.
        /// </summary>
        public IList<BveTrafficTrainState> GetTrafficTrainStates()
        {
            return routeTrafficRuntime == null
                ? (IList<BveTrafficTrainState>)new List<BveTrafficTrainState>().AsReadOnly()
                : routeTrafficRuntime.GetTrainStates();
        }
        /// <summary>
        /// Returns detached station timetable rows for route/traffic management UI.
        /// The list is ordered by route chainage and is empty until a route is loaded.
        /// </summary>
        public IList<BveRouteStationScheduleEntry> GetRouteStationSchedule()
        {
            return routeRuntimeProfile == null
                ? (IList<BveRouteStationScheduleEntry>)new List<BveRouteStationScheduleEntry>().AsReadOnly()
                : routeRuntimeProfile.GetStationSchedule();
        }

        /// <summary>
        /// Finds the next station timetable row for the current route position.
        /// Returns the signed distance to the station stop marker in metres.
        /// </summary>
        public bool TryGetNextRouteStationSchedule(double trainDistanceMeters,
            out BveRouteStationScheduleEntry schedule, out double distanceToStopMeters)
        {
            if (routeRuntimeProfile == null)
            {
                schedule = null;
                distanceToStopMeters = 0.0;
                return false;
            }
            return routeRuntimeProfile.TryGetNextStationSchedule(trainDistanceMeters,
                out schedule, out distanceToStopMeters);
        }

        /// <summary>
        /// Returns the next route-defined ground signal and the aspect index selected
        /// by current block occupancy. The index is the route's Signal.Aspects column,
        /// not a guessed Japanese indication name.
        /// </summary>
        public bool TryGetNextSignalState(double trainDistanceMeters,
            out string aspectKey, out int signalIndex, out double signalDistanceMeters)
        {
            string structureKey;
            string glareStructureKey;
            return TryGetNextSignalState(trainDistanceMeters, out aspectKey,
                out signalIndex, out signalDistanceMeters,
                out structureKey, out glareStructureKey);
        }

        /// <summary>
        /// Returns the next signal's route-defined aspect and the structure keys
        /// mapped to the selected aspect index. Empty structure keys mean that the
        /// route does not define a usable model for that aspect; they are not
        /// replaced with guessed indication names or fallback models.
        /// </summary>
        public bool TryGetNextSignalState(double trainDistanceMeters,
            out string aspectKey, out int signalIndex, out double signalDistanceMeters,
            out string structureKey, out string glareStructureKey)
        {
            aspectKey = String.Empty;
            signalIndex = -1;
            signalDistanceMeters = 0.0;
            structureKey = String.Empty;
            glareStructureKey = String.Empty;
            if (routeRuntimeProfile == null ||
                Double.IsNaN(trainDistanceMeters) || Double.IsInfinity(trainDistanceMeters) ||
                trainDistanceMeters < 0.0)
                return false;

            BveRouteSignalPlacementInfo placement;
            if (!routeRuntimeProfile.TryGetNextSignalPlacement(
                trainDistanceMeters, out placement) || placement == null)
                return false;

            BveRouteBlockSectionInfo section;
            if (!routeRuntimeProfile.TryGetCurrentBlockSection(
                placement.DistanceMeters, out section) || section == null)
                return false;

            int occupiedSectionsAhead;
            signalIndex = routeTrafficRuntime != null &&
                routeTrafficRuntime.TryGetOccupiedSectionsAhead(
                    placement.DistanceMeters, out occupiedSectionsAhead)
                ? section.GetSignalIndexForPrecedingTrain(occupiedSectionsAhead)
                : section.GetClearSignalIndex();
            aspectKey = placement.AspectKey ?? String.Empty;
            signalDistanceMeters = placement.DistanceMeters;
            routeRuntimeProfile.TryGetSignalStructureKeys(placement, signalIndex,
                out structureKey, out glareStructureKey);
            return signalIndex >= 0;
        }

        private void UpdateTrafficSignalAspects()
        {
            if (routeRuntimeProfile == null || routeTrafficRuntime == null) return;
            BveStructureSceneRenderer renderer = GetComponent<BveStructureSceneRenderer>();
            if (renderer == null) return;

            IList<BveRouteSignalPlacementInfo> placements =
                routeRuntimeProfile.GetSignalPlacements();
            for (int i = 0; i < placements.Count; i++)
            {
                BveRouteSignalPlacementInfo placement = placements[i];
                if (placement == null) continue;
                BveRouteBlockSectionInfo section;
                if (!routeRuntimeProfile.TryGetCurrentBlockSection(
                    placement.DistanceMeters, out section) || section == null)
                    continue;

                int occupiedSectionsAhead;
                int signalIndex = routeTrafficRuntime.TryGetOccupiedSectionsAhead(
                    placement.DistanceMeters, out occupiedSectionsAhead)
                    ? section.GetSignalIndexForPrecedingTrain(occupiedSectionsAhead)
                    : section.GetClearSignalIndex();
                renderer.UpdateSignalAspect(placement.SourceOrder, signalIndex);
            }
        }

        /// <summary>
        /// Applies a route-defined signal index supplied by the block-occupancy system.
        /// occupiedSectionsAhead is the number of occupied sections ahead of this signal;
        /// this method does not invent or calculate train occupancy itself.
        /// </summary>
        public bool SetSignalAspectForOccupiedSections(int placementSourceOrder,
            int occupiedSectionsAhead)
        {
            if (routeRuntimeProfile == null || occupiedSectionsAhead < 0) return false;
            BveRouteSignalPlacementInfo placement = null;
            IList<BveRouteSignalPlacementInfo> placements =
                routeRuntimeProfile.GetSignalPlacements();
            for (int i = 0; i < placements.Count; i++)
            {
                if (placements[i] != null &&
                    placements[i].SourceOrder == placementSourceOrder)
                {
                    placement = placements[i];
                    break;
                }
            }
            if (placement == null) return false;

            BveRouteBlockSectionInfo section;
            if (!routeRuntimeProfile.TryGetCurrentBlockSection(
                placement.DistanceMeters, out section) || section == null)
                return false;

            int signalIndex = section.GetSignalIndexForPrecedingTrain(occupiedSectionsAhead);
            BveStructureSceneRenderer renderer = GetComponent<BveStructureSceneRenderer>();
            return renderer != null &&
                renderer.UpdateSignalAspect(placementSourceOrder, signalIndex);
        }

        /// <summary>Applies an explicit route-defined signal index to a placed signal.</summary>
        public bool SetSignalAspectIndex(int placementSourceOrder, int signalIndex)
        {
            if (signalIndex < 0) return false;
            BveStructureSceneRenderer renderer = GetComponent<BveStructureSceneRenderer>();
            return renderer != null &&
                renderer.UpdateSignalAspect(placementSourceOrder, signalIndex);
        }

        private void BuildFallbackPreview()
        {
            var geometry = new BveTrackGeometry(
                new BveTrackGeometry.HorizontalElement[0],
                new BveTrackGeometry.ProfileElement[0],
                new BveTrackGeometry.ProfileElement[0]);
            BuildTrackPreview(geometry, 1500.0);
            if (createGround) EnsureGround(1500.0);
        }

        private void OnGUI()
        {
            if (trainDynamics == null)
            {
                if (!String.IsNullOrEmpty(statusMessage))
                {
                    GUIStyle loadingStyle = new GUIStyle(GUI.skin.box);
                    loadingStyle.fontSize = Mathf.Clamp(Screen.width / 32, 16, 26);
                    loadingStyle.wordWrap = true;
                    GUI.Box(new Rect(12f, 12f, Mathf.Min(Screen.width - 24f, 720f), 110f),
                        statusMessage, loadingStyle);
                }
                return;
            }

            float scale = Mathf.Clamp(Screen.width / 900f, 0.72f, 1.25f);
            float margin = 14f * scale;
            GUIStyle controlStyle = new GUIStyle(GUI.skin.button);
            controlStyle.fontSize = Mathf.RoundToInt(19f * scale);
            GUIStyle smallStyle = new GUIStyle(GUI.skin.box);
            smallStyle.fontSize = Mathf.RoundToInt(18f * scale);
            smallStyle.alignment = TextAnchor.MiddleCenter;

            // Minimal driving HUD: speed and the controls the driver needs at hand.
            GUI.Box(new Rect(margin, margin, 190f * scale, 58f * scale),
                "速度  " + (trainDynamics.SpeedMps * 3.6f).ToString("0.0") + " km/h", smallStyle);

            GUIStyle statusStyle = new GUIStyle(GUI.skin.box);
            statusStyle.fontSize = Mathf.RoundToInt(13f * scale);
            statusStyle.alignment = TextAnchor.MiddleLeft;
            statusStyle.wordWrap = false;
            string inputName = "タッチ操作";
            if (inputRouter != null && inputRouter.HasConnectedController)
            {
                inputName = inputRouter.HasUsableAxes
                    ? inputRouter.ActiveDeviceName
                    : inputRouter.ActiveDeviceName + " (軸未設定)";
            }
            GUI.Box(new Rect(margin, margin + 62f * scale, 190f * scale, 30f * scale),
                "入力: " + inputName, statusStyle);
            int shownPowerNotch = inputRouter != null
                ? Mathf.RoundToInt(inputRouter.CurrentState.Power * trainDynamics.PowerNotches)
                : touchPowerNotch;
            int shownBrakeNotch = inputRouter != null
                ? Mathf.RoundToInt(inputRouter.CurrentState.Brake * trainDynamics.BrakeNotches)
                : touchBrakeNotch;
            GUI.Box(new Rect(margin, margin + 96f * scale, 190f * scale, 30f * scale),
                "P " + shownPowerNotch + " / B " + shownBrakeNotch, statusStyle);
            TimeSpan simulationTime = TimeSpan.FromSeconds(Math.Max(0.0, simulationElapsedSeconds));
            string clockText = simulationTime.TotalHours >= 1.0
                ? ((int)simulationTime.TotalHours).ToString("00") + ":" +
                    simulationTime.Minutes.ToString("00") + ":" + simulationTime.Seconds.ToString("00")
                : "00:" + simulationTime.Minutes.ToString("00") + ":" +
                    simulationTime.Seconds.ToString("00");
            GUI.Box(new Rect(margin, margin + 130f * scale, 190f * scale, 28f * scale),
                "運転経過 " + clockText, statusStyle);
            string operationState = operationFinished ? "運転終了" :
                (!operationStarted ? "未開始" : (operationPaused ? "一時停止中" : "運転中"));
            GUI.Box(new Rect(Screen.width - 190f * scale - margin, margin + 110f * scale,
                190f * scale, 28f * scale), "状態 " + operationState, statusStyle);
            Rect operationRect = new Rect(Screen.width - 190f * scale - margin,
                margin + 64f * scale, 190f * scale, 42f * scale);
            string operationButtonLabel = !operationStarted ? "運転開始" :
                (operationPaused ? "運転再開" : "一時停止");
            GUI.enabled = !operationFinished;
            if (GUI.Button(operationRect, operationButtonLabel, controlStyle))
                ToggleOperationState();
            GUI.enabled = true;
            if (operationStarted && !operationFinished &&
                GUI.Button(new Rect(Screen.width - 190f * scale - margin,
                    margin + 146f * scale, 190f * scale, 36f * scale),
                    "運転終了・結果表示", controlStyle))
                FinishOperation();
            if (operationResultHistory.Count > 0 &&
                GUI.Button(new Rect(Screen.width - 190f * scale - margin,
                    margin + 186f * scale, 190f * scale, 34f * scale),
                    "運転履歴 (" + operationResultHistory.Count + ")", controlStyle))
            {
                operationHistoryScroll = Vector2.zero;
                operationHistoryVisible = true;
                previousResultVisible = false;
                operationResultVisible = false;
            }

            float hudSpeedLimitKmh = routeRuntimeProfile != null
                ? routeRuntimeProfile.GetSpeedLimitKmh(trainDynamics.DistanceMeters, previewSpeedLimitKmh)
                : Mathf.Max(1f, previewSpeedLimitKmh);
            float hudGradePermille = routeRuntimeProfile != null
                ? routeRuntimeProfile.GetGradePermille(trainDynamics.DistanceMeters)
                : previewGradePermille;
            GUI.Box(new Rect(margin, margin + 162f * scale, 230f * scale, 48f * scale),
                "位置  " + trainDynamics.DistanceMeters.ToString("0") + " m\n" +
                "制限 " + hudSpeedLimitKmh.ToString("0") + " km/h  /  勾配 " +
                hudGradePermille.ToString("+0.0;-0.0;0.0") + "‰", statusStyle);
            string nextSignalAspectKey;
            int nextSignalIndex;
            double nextSignalDistance;
            string nextSignalStructureKey;
            string nextSignalGlareStructureKey;
            if (TryGetNextSignalState(trainDynamics.DistanceMeters,
                out nextSignalAspectKey, out nextSignalIndex, out nextSignalDistance,
                out nextSignalStructureKey, out nextSignalGlareStructureKey))
            {
                double remainingToSignal = Math.Max(0.0,
                    nextSignalDistance - trainDynamics.DistanceMeters);
                string signalModelLine = String.IsNullOrEmpty(nextSignalStructureKey)
                    ? "モデル未定義"
                    : "モデル " + nextSignalStructureKey;
                GUI.Box(new Rect(Screen.width - 292f * scale - margin,
                    margin + 222f * scale, 292f * scale, 62f * scale),
                    "次信号 " + nextSignalAspectKey + " / 現示 " +
                    nextSignalIndex + "\n" + signalModelLine +
                    " / あと " + remainingToSignal.ToString("0") + " m",
                    statusStyle);
            }
            BveStationStopInfo hudStation;
            if (routeRuntimeProfile != null && routeRuntimeProfile.TryGetNextStationStop(
                trainDynamics.DistanceMeters, out hudStation))
            {
                double stationDistance = hudStation.DistanceMeters - trainDynamics.DistanceMeters;
                string stationLine = stationDistance > hudStation.RearToleranceMeters
                    ? "次駅 " + (hudStation.DisplayName ?? hudStation.StationKey) +
                        "  あと " + stationDistance.ToString("0") + " m"
                    : "停車駅 " + (hudStation.DisplayName ?? hudStation.StationKey);
                GUI.Box(new Rect(margin, margin + 214f * scale, 280f * scale, 30f * scale),
                    stationLine, statusStyle);
                string arrivalText = hudStation.ParsedArrivalTime.ToDisplayString();
                string departureText = hudStation.ParsedDepartureTime.ToDisplayString();
                if (hudStation.ParsedArrivalTime.Kind != BveStationTimeKind.Unspecified ||
                    hudStation.ParsedDepartureTime.Kind != BveStationTimeKind.Unspecified)
                {
                    string timetableLine = "着 " + arrivalText + "   発 " + departureText;
                    GUI.Box(new Rect(margin, margin + 248f * scale, 280f * scale, 28f * scale),
                        timetableLine, statusStyle);
                }
                double timetableDeviationSeconds;
                double stationOffset = hudStation.DistanceMeters - trainDynamics.DistanceMeters;
                bool atStation = stationOffset <= hudStation.RearToleranceMeters &&
                    stationOffset >= -hudStation.FrontToleranceMeters &&
                    trainDynamics.SpeedMps <= 0.15f;
                if (atStation)
                {
                    if (TryGetTimetableDeviation(hudStation,
                        hudStation.ParsedArrivalTime, out timetableDeviationSeconds))
                        GUI.Box(new Rect(margin, margin + 280f * scale, 280f * scale, 28f * scale),
                            "到着 " + FormatTimetableDeviation(timetableDeviationSeconds), statusStyle);
                    if (TryGetTimetableDeviation(hudStation,
                        hudStation.ParsedDepartureTime, out timetableDeviationSeconds))
                        GUI.Box(new Rect(margin, margin + 312f * scale, 280f * scale, 28f * scale),
                            "発車 " + FormatTimetableDeviation(timetableDeviationSeconds), statusStyle);
                }
            }
            if (stationDwellStarted && stationDwellRemainingSeconds > 0f)
                GUI.Box(new Rect(margin, margin + 344f * scale, 230f * scale, 28f * scale),
                    "停車残り " + stationDwellRemainingSeconds.ToString("0.0") + " 秒", statusStyle);

            Rect settingsRect = new Rect(Screen.width - 62f * scale - margin,
                margin, 62f * scale, 58f * scale);
            if (GUI.Button(settingsRect, "⚙", controlStyle))
                settingsVisible = !settingsVisible;

            // Hmmsim-inspired touch controls: independent notched vertical handles.
            // The handles stay at the lower left/right edges to leave the cab view clear.
            bool previousGuiEnabled = GUI.enabled;
            GUI.enabled = previousGuiEnabled && operationStarted && !operationPaused;
            float leverHeight = Mathf.Clamp(Screen.height * 0.34f, 132f, 220f);
            float leverWidth = Mathf.Clamp(Screen.width * 0.22f, 76f, 112f);
            float leverBottom = Screen.height - 18f * scale;
            float leverTop = leverBottom - leverHeight;
            float powerX = 18f * scale;
            float brakeX = Screen.width - leverWidth - 18f * scale;

            DrawNotchedLever(new Rect(powerX, leverTop, leverWidth, leverHeight),
                "マスコン", "P", ref touchPowerNotch, trainDynamics.PowerNotches, controlStyle);
            DrawNotchedLever(new Rect(brakeX, leverTop, leverWidth, leverHeight),
                "ブレーキ", "B", ref touchBrakeNotch, trainDynamics.BrakeNotches, controlStyle);

            float centerWidth = Mathf.Max(80f, brakeX - (powerX + leverWidth) - 12f * scale);
            float centerX = powerX + leverWidth + 6f * scale;
            float centerY = leverBottom - 58f * scale;
            float centerButtonWidth = Mathf.Max(64f, (centerWidth - 12f * scale) * 0.5f);
            float reverserButtonGap = 3f * scale;
            float reverserButtonWidth = Mathf.Max(34f,
                (centerWidth - reverserButtonGap * 2f) / 3f);
            float reverserY = centerY - 58f * scale;
            Rect reverseRect = new Rect(centerX, reverserY,
                reverserButtonWidth, 48f * scale);
            Rect neutralRect = new Rect(centerX + reverserButtonWidth + reverserButtonGap,
                reverserY, reverserButtonWidth, 48f * scale);
            Rect forwardRect = new Rect(centerX + (reverserButtonWidth + reverserButtonGap) * 2f,
                reverserY, reverserButtonWidth, 48f * scale);
            if (GUI.Button(reverseRect, reverserPosition < 0 ? "後進 ✓" : "後進", controlStyle) &&
                trainDynamics != null && trainDynamics.SetReverser(-1))
                reverserPosition = trainDynamics.ReverserPosition;
            if (GUI.Button(neutralRect, reverserPosition == 0 ? "中立 ✓" : "中立", controlStyle) &&
                trainDynamics != null && trainDynamics.SetReverser(0))
                reverserPosition = trainDynamics.ReverserPosition;
            if (GUI.Button(forwardRect, reverserPosition > 0 ? "前進 ✓" : "前進", controlStyle) &&
                trainDynamics != null && trainDynamics.SetReverser(1))
                reverserPosition = trainDynamics.ReverserPosition;

            // The route's Station.Put door argument selects the permitted platform
            // side: negative=left, positive=right, zero=both. Closing remains possible
            // at any time; opening is enabled only inside the station stop window.
            BveStationStopInfo doorStation;
            bool insideDoorStation = TryGetDoorControlStation(out doorStation);
            int allowedDoorSide = insideDoorStation ? doorStation.DoorSide : 99;
            float doorY = reverserY - 52f * scale;
            float doorGap = 4f * scale;
            float sideDoorWidth = Mathf.Max(34f, (centerWidth - doorGap) * 0.5f);
            Rect leftDoorRect = new Rect(centerX, doorY, sideDoorWidth, 44f * scale);
            Rect rightDoorRect = new Rect(centerX + sideDoorWidth + doorGap,
                doorY, sideDoorWidth, 44f * scale);
            string leftDoorLabel = trainDynamics.LeftDoorsClosing
                ? "左 閉鎖中 " + trainDynamics.LeftDoorCloseRemainingSeconds.ToString("0.0")
                : (trainDynamics.LeftDoorsClosed ? "左 開" : "左 閉");
            string rightDoorLabel = trainDynamics.RightDoorsClosing
                ? "右 閉鎖中 " + trainDynamics.RightDoorCloseRemainingSeconds.ToString("0.0")
                : (trainDynamics.RightDoorsClosed ? "右 開" : "右 閉");
            GUI.enabled = previousGuiEnabled && operationStarted && !operationPaused &&
                (!trainDynamics.LeftDoorsClosed ||
                    (insideDoorStation && allowedDoorSide <= 0));
            if (GUI.Button(leftDoorRect, leftDoorLabel, controlStyle))
                trainDynamics.SetDoorSideClosed(-1, !trainDynamics.LeftDoorsClosed);
            GUI.enabled = previousGuiEnabled && operationStarted && !operationPaused &&
                (!trainDynamics.RightDoorsClosed ||
                    (insideDoorStation && allowedDoorSide >= 0));
            if (GUI.Button(rightDoorRect, rightDoorLabel, controlStyle))
                trainDynamics.SetDoorSideClosed(1, !trainDynamics.RightDoorsClosed);
            // A dedicated latched emergency-brake control is kept separate from
            // the normal service-brake notches, matching the dynamics API.
            GUI.enabled = previousGuiEnabled && operationStarted && !operationPaused;
            Rect emergencyRect = new Rect(centerX, doorY - 46f * scale,
                centerWidth, 42f * scale);
            Color previousControlColor = GUI.backgroundColor;
            GUI.backgroundColor = touchEmergencyBrake
                ? new Color(0.85f, 0.22f, 0.18f)
                : new Color(0.55f, 0.55f, 0.55f);
            if (GUI.Button(emergencyRect,
                touchEmergencyBrake ? "非常ブレーキ ON（解除）" : "非常ブレーキ", controlStyle))
            {
                touchEmergencyBrake = !touchEmergencyBrake;
                if (touchEmergencyBrake)
                {
                    touchPowerNotch = 0;
                    touchBrakeNotch = 0;
                }
                ApplyTouchControls();
            }
            GUI.backgroundColor = previousControlColor;
            GUI.enabled = previousGuiEnabled;

            GUI.enabled = previousGuiEnabled;

            if (trainDynamics != null && trainDynamics.SpeedMps > 0.15f)
            {
                GUIStyle interlockStyle = new GUIStyle(GUI.skin.label);
                interlockStyle.fontSize = Mathf.Clamp(Screen.width / 62, 10, 14);
                interlockStyle.alignment = TextAnchor.MiddleCenter;
                GUI.Label(new Rect(centerX, reverseRect.yMax, centerWidth,
                    18f * scale), "方向の選択・反転は停車後に行ってください", interlockStyle);
            }
            Rect hornRect = new Rect(centerX, centerY,
                centerButtonWidth, 48f * scale);
            bool hornPressed = GUI.RepeatButton(hornRect,
                hornButtonActive ? "警笛中" : "警笛", controlStyle);
            if (hornPressed != hornButtonActive)
            {
                hornButtonActive = hornPressed;
                if (vehicleAudioRuntime != null)
                    vehicleAudioRuntime.SetHornHeld(hornButtonActive);
            }
            Rect lightRect = new Rect(centerX + centerButtonWidth + 6f * scale,
                centerY, centerButtonWidth, 48f * scale);
            if (GUI.Button(lightRect, headlightsEnabled ? "ライト ON" : "ライト OFF",
                controlStyle))
            {
                headlightsEnabled = !headlightsEnabled;
                PlayerPrefs.SetInt(SettingsPrefix + "Headlights", headlightsEnabled ? 1 : 0);
                PlayerPrefs.Save();
                UpdateHeadlightRig();
            }
            GUI.enabled = previousGuiEnabled;

            if (settingsVisible)
            {
                // Track only edits made inside the settings panel, not ordinary HUD repaint.
                GUI.changed = false;
                DrawSettingsWindow(scale);
                if (GUI.changed) SaveUserSettings();
            }
            if (controllerSettingsVisible) DrawControllerSettingsWindow(scale);
            if (operationResultVisible) DrawOperationResult(scale);
            if (previousResultVisible) DrawPreviousOperationResult(scale);
            if (operationHistoryVisible) DrawOperationHistory(scale);
        }

        private void DrawOperationHistory(float scale)
        {
            float width = Mathf.Min(Screen.width - 32f, 560f * scale);
            float height = Mathf.Min(Screen.height - 32f, 460f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            GUI.Box(panel, String.Empty);
            GUIStyle heading = new GUIStyle(GUI.skin.label);
            heading.fontSize = Mathf.RoundToInt(22f * scale);
            heading.fontStyle = FontStyle.Bold;
            heading.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(panel.x + 16f, panel.y + 10f, width - 32f, 34f),
                "運転履歴（最大 " + MaximumSavedOperationResults + " 件）", heading);

            GUIStyle body = new GUIStyle(GUI.skin.label);
            body.fontSize = Mathf.RoundToInt(15f * scale);
            float x = panel.x + 18f;
            float y = panel.y + 54f * scale;
            float listHeight = Mathf.Max(40f, panel.height - 112f * scale);
            Rect listRect = new Rect(x, y, width - 36f, listHeight);
            float rowHeight = 54f * scale;
            float contentHeight = Mathf.Max(listHeight,
                operationResultHistory.Count * rowHeight);
            Rect contentRect = new Rect(0f, 0f, listRect.width - 18f, contentHeight);
            operationHistoryScroll = GUI.BeginScrollView(
                listRect, operationHistoryScroll, contentRect);
            for (int i = 0; i < operationResultHistory.Count; i++)
            {
                SavedOperationResult item = operationResultHistory[i];
                if (item == null) continue;
                string summary = (item.savedAt ?? "--") + "  " +
                    (item.routeName ?? "--") + "\n" +
                    item.distanceMeters.ToString("0.0") + " m  /  定時 " +
                    item.onTimeEvents + " 早着 " + item.earlyEvents +
                    " 遅延 " + item.lateEvents;
                if (GUI.Button(new Rect(2f, i * rowHeight, contentRect.width - 6f,
                    rowHeight - 4f), summary, body))
                {
                    previousOperationResult = item;
                    resultScrollPosition = Vector2.zero;
                    previousResultVisible = true;
                    operationHistoryVisible = false;
                }
            }
            GUI.EndScrollView();

            if (GUI.Button(new Rect(panel.x + 18f, panel.yMax - 48f,
                width - 36f, 34f * scale), "閉じる"))
                operationHistoryVisible = false;
        }

        private void DrawPreviousOperationResult(float scale)
        {
            if (previousOperationResult == null)
            {
                previousResultVisible = false;
                return;
            }

            float width = Mathf.Min(Screen.width - 32f, 520f * scale);
            float height = Mathf.Min(Screen.height - 32f, 420f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            GUI.Box(panel, String.Empty);
            GUIStyle heading = new GUIStyle(GUI.skin.label);
            heading.fontSize = Mathf.RoundToInt(22f * scale);
            heading.fontStyle = FontStyle.Bold;
            heading.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(panel.x + 16f, panel.y + 10f, width - 32f, 34f),
                "保存済み運転結果", heading);

            GUIStyle body = new GUIStyle(GUI.skin.label);
            body.fontSize = Mathf.RoundToInt(16f * scale);
            float x = panel.x + 22f;
            float y = panel.y + 54f * scale;
            float line = 30f * scale;
            GUI.Label(new Rect(x, y, width - 44f, line),
                "保存日時  " + (previousOperationResult.savedAt ?? "--"), body);
            y += line;
            GUI.Label(new Rect(x, y, width - 44f, line),
                "路線  " + (previousOperationResult.routeName ?? "--"), body);
            y += line;
            TimeSpan elapsed = TimeSpan.FromSeconds(
                Math.Max(0.0, previousOperationResult.elapsedSeconds));
            GUI.Label(new Rect(x, y, width - 44f, line),
                "運転時間  " + ((int)elapsed.TotalHours).ToString("00") + ":" +
                elapsed.Minutes.ToString("00") + ":" + elapsed.Seconds.ToString("00"), body);
            y += line;
            GUI.Label(new Rect(x, y, width - 44f, line),
                "走行距離  " + previousOperationResult.distanceMeters.ToString("0.0") + " m", body);
            y += line;
            GUI.Label(new Rect(x, y, width - 44f, line),
                "時刻表  対象 " + previousOperationResult.scheduledEvents +
                " / 定時 " + previousOperationResult.onTimeEvents +
                " / 早着 " + previousOperationResult.earlyEvents +
                " / 遅延 " + previousOperationResult.lateEvents, body);
            y += line;
            GUI.Label(new Rect(x, y, width - 44f, line), "駅ごとの実績", body);
            y += line;
            float listHeight = Mathf.Max(30f, panel.yMax - 68f - y);
            Rect listRect = new Rect(x, y, width - 44f, listHeight);
            string[] lines = previousOperationResult.eventLines ??
                new string[0];
            float contentHeight = Mathf.Max(listHeight, lines.Length * 26f);
            Rect contentRect = new Rect(0f, 0f, listRect.width - 18f, contentHeight);
            resultScrollPosition = GUI.BeginScrollView(
                listRect, resultScrollPosition, contentRect);
            for (int i = 0; i < lines.Length; i++)
                GUI.Label(new Rect(4f, i * 26f, contentRect.width - 8f, 24f),
                    lines[i] ?? String.Empty, body);
            GUI.EndScrollView();

            if (GUI.Button(new Rect(panel.x + 22f, panel.yMax - 50f,
                width - 44f, 34f * scale), "閉じる"))
                previousResultVisible = false;
        }

        private void FinishOperation()
        {
            if (!operationStarted || operationFinished) return;
            operationFinished = true;
            operationPaused = true;
            operationResultVisible = true;
            if (trainDynamics != null)
            {
                trainDynamics.SetPower(0);
                trainDynamics.SetBrake(0);
            }
            touchPowerNotch = 0;
            touchBrakeNotch = 0;
            hornButtonActive = false;
            if (vehicleAudioRuntime != null)
                vehicleAudioRuntime.SetHornHeld(false);

            resultElapsedSeconds = Math.Max(0.0, simulationElapsedSeconds);
            resultDistanceMeters = trainDynamics != null
                ? Math.Max(0.0, trainDynamics.DistanceMeters) : 0.0;
            SaveCompletedOperationResult();
        }

        private void SaveCompletedOperationResult()
        {
            var record = new SavedOperationResult
            {
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                routeName = Path.GetFileName(mapFilePath ?? String.Empty),
                elapsedSeconds = resultElapsedSeconds,
                distanceMeters = resultDistanceMeters,
                scheduledEvents = resultScheduledEvents,
                onTimeEvents = resultOnTimeEvents,
                earlyEvents = resultEarlyEvents,
                lateEvents = resultLateEvents,
                eventLines = resultEventLines.ToArray()
            };

            operationResultHistory.Insert(0, record);
            if (operationResultHistory.Count > MaximumSavedOperationResults)
                operationResultHistory.RemoveRange(MaximumSavedOperationResults,
                    operationResultHistory.Count - MaximumSavedOperationResults);
            SaveOperationResultHistory();
            previousOperationResult = record;
        }

        private void SaveOperationResultHistory()
        {
            var history = new OperationResultHistory
            {
                items = operationResultHistory.ToArray()
            };
            PlayerPrefs.SetString(SavedOperationResultKey, JsonUtility.ToJson(history));
            PlayerPrefs.Save();
        }

        private void LoadPreviousOperationResult()
        {
            operationResultHistory.Clear();
            string json = PlayerPrefs.GetString(SavedOperationResultKey, String.Empty);
            if (String.IsNullOrEmpty(json))
            {
                previousOperationResult = null;
                return;
            }

            try
            {
                OperationResultHistory history = JsonUtility.FromJson<OperationResultHistory>(json);
                if (history != null && history.items != null)
                {
                    for (int i = 0; i < history.items.Length &&
                        operationResultHistory.Count < MaximumSavedOperationResults; i++)
                        if (history.items[i] != null)
                            operationResultHistory.Add(history.items[i]);
                }
                else
                {
                    // Backward compatibility with the earlier single-result JSON format.
                    SavedOperationResult legacy =
                        JsonUtility.FromJson<SavedOperationResult>(json);
                    if (legacy != null)
                        operationResultHistory.Add(legacy);
                }
                previousOperationResult = operationResultHistory.Count > 0
                    ? operationResultHistory[0] : null;
            }
            catch (Exception ex)
            {
                previousOperationResult = null;
                operationResultHistory.Clear();
                Debug.LogWarning("保存済み運転履歴を読み込めませんでした: " + ex.Message, this);
            }
        }

        private void UpdateTimetableResultTracking()
        {
            if (!operationStarted || operationPaused || operationFinished ||
                !timetableClockAvailable || routeRuntimeProfile == null || trainDynamics == null)
                return;

            IList<BveStationStopInfo> stations = routeRuntimeProfile.GetStationStops();
            if (stations == null) return;
            double trainDistance = trainDynamics.DistanceMeters;
            double actualSeconds = timetableStartSeconds + simulationElapsedSeconds;
            for (int i = 0; i < stations.Count; i++)
            {
                BveStationStopInfo station = stations[i];
                if (station == null) continue;
                string key = GetTimetableResultKey(station);
                double offset = station.DistanceMeters - trainDistance;
                bool insideStopArea = offset <= station.RearToleranceMeters &&
                    offset >= -station.FrontToleranceMeters;
                if (insideStopArea && trainDynamics.SpeedMps <= 0.15f)
                {
                    resultArrivalObserved.Add(key);
                    if (resultArrivalRecorded.Add(key))
                        CountResultTimetableEvent(station, station.ParsedArrivalTime, actualSeconds, "着");
                }

                if (resultArrivalObserved.Contains(key) &&
                    trainDistance > station.DistanceMeters + station.FrontToleranceMeters &&
                    resultDepartureRecorded.Add(key))
                    CountResultTimetableEvent(station, station.ParsedDepartureTime, actualSeconds, "発");
            }
        }

        private static string GetTimetableResultKey(BveStationStopInfo station)
        {
            return (station.StationKey ?? String.Empty) + "|" +
                station.DistanceMeters.ToString("R") + "|" + station.SourceOrder;
        }

        private void CountResultTimetableEvent(
            BveStationStopInfo station, BveStationTime scheduledTime,
            double actualSeconds, string eventKind)
        {
            if (!timetableClockAvailable || station == null || IsTimetableAnchorStation(station) ||
                scheduledTime.Kind != BveStationTimeKind.ClockTime)
                return;

            double difference = actualSeconds - scheduledTime.SecondsSinceMidnight;
            difference %= 86400.0;
            if (difference > 43200.0) difference -= 86400.0;
            else if (difference < -43200.0) difference += 86400.0;
            resultScheduledEvents++;
            string resultLabel;
            if (Math.Abs(difference) <= 30.0)
            {
                resultOnTimeEvents++;
                resultLabel = "定時";
            }
            else if (difference < 0.0)
            {
                resultEarlyEvents++;
                resultLabel = FormatTimetableDeviation(difference);
            }
            else
            {
                resultLateEvents++;
                resultLabel = FormatTimetableDeviation(difference);
            }

            double normalizedActual = (actualSeconds % 86400.0 + 86400.0) % 86400.0;
            TimeSpan actualClock = TimeSpan.FromSeconds(normalizedActual);
            string actualText = ((int)actualClock.TotalHours).ToString("00") + ":" +
                actualClock.Minutes.ToString("00") + ":" + actualClock.Seconds.ToString("00");
            string stationName = String.IsNullOrEmpty(station.DisplayName)
                ? station.StationKey : station.DisplayName;
            resultEventLines.Add(stationName + " " + eventKind + " 予定 " +
                scheduledTime.ToDisplayString() + " / 実績 " + actualText + "  " + resultLabel);
        }

        private bool IsTimetableAnchorStation(BveStationStopInfo station)
        {
            return station != null &&
                Math.Abs(station.DistanceMeters - timetableAnchorDistanceMeters) <= 0.01 &&
                String.Equals(station.StationKey ?? String.Empty, timetableAnchorStationKey,
                    StringComparison.OrdinalIgnoreCase);
        }

        private void DrawOperationResult(float scale)
        {
            float width = Mathf.Min(Screen.width - 32f, 520f * scale);
            float height = Mathf.Min(Screen.height - 32f, 470f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            GUI.Box(panel, String.Empty);
            GUIStyle heading = new GUIStyle(GUI.skin.label);
            heading.fontSize = Mathf.RoundToInt(24f * scale);
            heading.fontStyle = FontStyle.Bold;
            heading.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(panel.x + 16f, panel.y + 12f, width - 32f, 38f),
                "運転結果", heading);

            TimeSpan elapsed = TimeSpan.FromSeconds(resultElapsedSeconds);
            string elapsedText = ((int)elapsed.TotalHours).ToString("00") + ":" +
                elapsed.Minutes.ToString("00") + ":" + elapsed.Seconds.ToString("00");
            GUIStyle body = new GUIStyle(GUI.skin.label);
            body.fontSize = Mathf.RoundToInt(17f * scale);
            body.wordWrap = true;
            float x = panel.x + 24f;
            float y = panel.y + 64f * scale;
            float line = 34f * scale;
            GUI.Label(new Rect(x, y, width - 48f, line),
                "運転時間  " + elapsedText, body);
            y += line;
            GUI.Label(new Rect(x, y, width - 48f, line),
                "走行距離  " + resultDistanceMeters.ToString("0.0") + " m", body);
            y += line;
            GUI.Label(new Rect(x, y, width - 48f, line),
                "時刻表判定対象  " + resultScheduledEvents + " 件", body);
            y += line;
            GUI.Label(new Rect(x, y, width - 48f, line),
                "定時  " + resultOnTimeEvents + " 件    早着  " +
                resultEarlyEvents + " 件    遅延  " + resultLateEvents + " 件", body);
            if (!timetableClockAvailable)
            {
                y += line;
                GUI.Label(new Rect(x, y, width - 48f, line),
                    "※時刻表の基準時刻が未設定のため、定時性は集計していません。", body);
            }

            y += line;
            GUI.Label(new Rect(x, y, width - 48f, line), "駅ごとの実績", body);
            y += line;
            float listHeight = Mathf.Max(36f, panel.yMax - 68f - y);
            Rect listRect = new Rect(x, y, width - 48f, listHeight);
            float contentHeight = Mathf.Max(listHeight, resultEventLines.Count * 28f);
            Rect contentRect = new Rect(0f, 0f, listRect.width - 18f, contentHeight);
            resultScrollPosition = GUI.BeginScrollView(
                listRect, resultScrollPosition, contentRect);
            for (int i = 0; i < resultEventLines.Count; i++)
            {
                GUI.Label(new Rect(4f, i * 28f, contentRect.width - 8f, 26f),
                    resultEventLines[i], body);
            }
            GUI.EndScrollView();

            if (GUI.Button(new Rect(panel.x + 24f, panel.yMax - 54f,
                width - 48f, 38f * scale), "結果を閉じる"))
                operationResultVisible = false;
        }

        private void ToggleOperationState()
        {
            if (!operationStarted)
            {
                operationStarted = true;
                operationPaused = false;
                simulationElapsedSeconds = 0.0;
                return;
            }

            operationPaused = !operationPaused;
            if (operationPaused)
            {
                if (trainDynamics != null)
                {
                    trainDynamics.SetPower(0);
                    trainDynamics.SetBrake(0);
                }
                touchPowerNotch = 0;
                touchBrakeNotch = 0;
                hornButtonActive = false;
                if (vehicleAudioRuntime != null)
                    vehicleAudioRuntime.SetHornHeld(false);
            }
        }

        private static float labelWidthForPanel(float panelWidth)
        {
            return panelWidth - 48f;
        }

        private static bool TryParseClockTime(string value, out int seconds)
        {
            seconds = 0;
            if (String.IsNullOrEmpty(value)) return false;
            string[] fields = value.Trim().Split(':');
            int hours, minutes, secs;
            if (fields.Length != 3 ||
                !Int32.TryParse(fields[0], out hours) ||
                !Int32.TryParse(fields[1], out minutes) ||
                !Int32.TryParse(fields[2], out secs) ||
                hours < 0 || hours > 23 || minutes < 0 || minutes > 59 ||
                secs < 0 || secs > 59)
                return false;
            seconds = hours * 3600 + minutes * 60 + secs;
            return true;
        }

        private void ConfigureTimetableClock()
        {
            if (timetableStartTimeOverridden)
            {
                timetableClockAvailable = true;
                timetableAnchorStationKey = String.Empty;
                timetableAnchorDistanceMeters = Double.NaN;
                return;
            }
            timetableClockAvailable = false;
            timetableAnchorStationKey = String.Empty;
            timetableAnchorDistanceMeters = Double.NaN;
            if (routeRuntimeProfile == null) return;

            IList<BveStationStopInfo> stations = routeRuntimeProfile.GetStationStops();
            if (stations == null || stations.Count == 0) return;

            // The current simulation starts at chainage zero. Only anchor the
            // timetable when the first listed stop is also at the route origin.
            BveStationStopInfo first = stations[0];
            if (first == null || Math.Abs(first.DistanceMeters) > 1.0) return;

            BveStationTime startTime = first.ParsedDepartureTime.Kind == BveStationTimeKind.ClockTime
                ? first.ParsedDepartureTime : first.ParsedArrivalTime;
            if (startTime.Kind != BveStationTimeKind.ClockTime) return;

            timetableStartSeconds = startTime.SecondsSinceMidnight;
            timetableAnchorStationKey = first.StationKey ?? String.Empty;
            timetableAnchorDistanceMeters = first.DistanceMeters;
            timetableStartTimeInput = startTime.ToDisplayString();
            timetableClockAvailable = true;
        }

        private bool TryGetTimetableDeviation(
            BveStationStopInfo station, BveStationTime scheduledTime, out double deviationSeconds)
        {
            deviationSeconds = 0.0;
            if (!timetableClockAvailable || station == null || IsTimetableAnchorStation(station) ||
                scheduledTime.Kind != BveStationTimeKind.ClockTime)
                return false;

            double actualSeconds = timetableStartSeconds + simulationElapsedSeconds;
            double difference = actualSeconds - scheduledTime.SecondsSinceMidnight;
            // Normalize across midnight to the nearest signed clock difference.
            difference %= 86400.0;
            if (difference > 43200.0) difference -= 86400.0;
            else if (difference < -43200.0) difference += 86400.0;
            deviationSeconds = difference;
            return true;
        }

        private static string FormatTimetableDeviation(double seconds)
        {
            double absolute = Math.Abs(seconds);
            int minutes = (int)(absolute / 60.0);
            int remainder = (int)(absolute % 60.0);
            if (absolute <= 30.0) return "定時";
            string amount = minutes.ToString("00") + ":" + remainder.ToString("00");
            return seconds < 0.0 ? "早着 " + amount : "遅延 " + amount;
        }

        private bool TryGetDoorControlStation(out BveStationStopInfo station)
        {
            station = null;
            if (routeRuntimeProfile == null || trainDynamics == null ||
                trainDynamics.SpeedMps > 0.15f)
                return false;

            if (!routeRuntimeProfile.TryGetNextStationStop(
                trainDynamics.DistanceMeters, out station))
                return false;

            double remaining = station.DistanceMeters - trainDynamics.DistanceMeters;
            return remaining <= station.RearToleranceMeters &&
                remaining >= -station.FrontToleranceMeters;
        }

        private void DrawNotchedLever(Rect rect, string title, string prefix,
            ref int notch, int maximumNotch, GUIStyle labelStyle)
        {
            GUIStyle heading = new GUIStyle(GUI.skin.label);
            heading.alignment = TextAnchor.MiddleCenter;
            heading.fontStyle = FontStyle.Bold;
            heading.fontSize = Mathf.Clamp(Screen.width / 42, 13, 20);
            GUI.Label(new Rect(rect.x, rect.y - 28f, rect.width, 25f), title, heading);

            Rect rail = new Rect(rect.x + rect.width * 0.36f, rect.y + 8f,
                rect.width * 0.28f, rect.height - 44f);
            GUI.Box(new Rect(rect.x, rect.y, rect.width, rect.height),
                prefix + notch.ToString() + "  /  " + maximumNotch.ToString());

            // Draw clear notch marks alongside the draggable handle.
            GUIStyle tickStyle = new GUIStyle(GUI.skin.label);
            tickStyle.fontSize = Mathf.Clamp(Screen.width / 58, 10, 14);
            tickStyle.alignment = TextAnchor.MiddleRight;
            bool reverseVerticalDirection = prefix == "P";
            for (int i = 0; i <= maximumNotch; i++)
            {
                float normalized = (float)i / maximumNotch;
                // Power: P0 is at the bottom and higher power notches are
                // reached by dragging downward. Brake keeps the conventional
                // arrangement: B0 at the bottom, stronger braking upward.
                float y = reverseVerticalDirection
                    ? rail.y + normalized * rail.height
                    : rail.yMax - normalized * rail.height;
                GUI.Label(new Rect(rect.x + 1f, y - 9f, rect.width * 0.31f, 18f),
                    prefix + i.ToString(), tickStyle);
                GUI.Box(new Rect(rail.x - 8f, y - 1f, rail.width + 16f, 2f),
                    GUIContent.none);
            }

            // Unity's vertical slider increases toward the top. Invert only
            // the power slider's displayed value so upward motion reduces P
            // and downward motion increases P; brake direction remains normal.
            float sliderValue = reverseVerticalDirection
                ? maximumNotch - notch : notch;
            float nextValue = GUI.VerticalSlider(rail, sliderValue, maximumNotch, 0f);
            int selected = reverseVerticalDirection
                ? maximumNotch - Mathf.RoundToInt(nextValue)
                : Mathf.RoundToInt(nextValue);
            selected = Mathf.Clamp(selected, 0, maximumNotch);
            if (selected != notch)
            {
                notch = selected;
                if (prefix == "P" && notch > 0) touchBrakeNotch = 0;
                if (prefix == "B" && notch > 0) touchPowerNotch = 0;
                ApplyTouchControls();
            }

            GUIStyle valueStyle = new GUIStyle(GUI.skin.label);
            valueStyle.alignment = TextAnchor.MiddleCenter;
            valueStyle.fontStyle = FontStyle.Bold;
            valueStyle.fontSize = Mathf.Clamp(Screen.width / 36, 16, 24);
            GUI.Label(new Rect(rect.x, rect.yMax - 30f, rect.width, 25f),
                prefix + notch.ToString(), valueStyle);
        }

        private void ApplyTouchControls()
        {
            if (inputRouter == null) return;
            inputRouter.SetTouchInput(
                touchPowerNotch / (float)Math.Max(1, trainDynamics != null ? trainDynamics.PowerNotches : 5),
                touchBrakeNotch / (float)Math.Max(1, trainDynamics != null ? trainDynamics.BrakeNotches : 8),
                touchEmergencyBrake);
        }

        private void DrawSettingsWindow(float scale)
        {
            float width = Mathf.Min(Screen.width - 28f, 560f * scale);
            float height = Mathf.Min(Screen.height - 40f, 530f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            GUI.Box(panel, String.Empty);
            GUIStyle titleStyle = new GUIStyle(GUI.skin.label);
            titleStyle.fontSize = Mathf.RoundToInt(23f * scale);
            titleStyle.fontStyle = FontStyle.Bold;
            GUI.Label(new Rect(panel.x + 18f, panel.y + 12f, width - 90f, 38f),
                "運転設定", titleStyle);
            if (GUI.Button(new Rect(panel.xMax - 58f, panel.y + 10f, 42f, 38f), "×"))
                settingsVisible = false;

            float x = panel.x + 20f;
            float y = panel.y + 62f;
            float row = 34f * scale;
            GUI.Label(new Rect(x, y, labelWidthForPanel(width), 24f),
                "運転時刻の基準 (HH:mm:ss)");
            timetableStartTimeInput = GUI.TextField(
                new Rect(x, y + 22f, 150f * scale, 28f * scale),
                timetableStartTimeInput ?? String.Empty);
            if (GUI.Button(new Rect(x + 160f * scale, y + 22f, 110f * scale, 28f * scale),
                "時刻を設定"))
            {
                int parsedSeconds;
                if (TryParseClockTime(timetableStartTimeInput, out parsedSeconds))
                {
                    timetableStartSeconds = parsedSeconds;
                    timetableClockAvailable = true;
                    timetableStartTimeOverridden = true;
                    simulationElapsedSeconds = 0.0;
                }
                else
                {
                    statusMessage = "時刻は HH:mm:ss 形式で入力してください。";
                }
            }
            GUI.Label(new Rect(x, y + 54f * scale, labelWidthForPanel(width), 22f * scale),
                timetableClockAvailable ? "時刻表判定: 有効" : "時刻表判定: 未設定");
            y += 84f * scale;
            float labelWidth = width - 48f;
            GUI.Label(new Rect(x, y, labelWidth, 28f), "速度制限自動ブレーキ");
            automaticSpeedLimitProtectionEnabled = GUI.Toggle(
                new Rect(x + labelWidth - 48f, y, 42f, 28f),
                automaticSpeedLimitProtectionEnabled, "ON");
            y += row;

            string[] modes = { "OFF", "全駅", "ホームドア駅のみ" };
            GUI.Label(new Rect(x, y, labelWidth, 26f), "駅停車自動ブレーキ");
            int mode = GUI.SelectionGrid(new Rect(x, y + 20f, labelWidth, 28f * scale),
                (int)automaticBrakeMode, modes, 3);
            automaticBrakeMode = (BveAutomaticBrakeMode)Mathf.Clamp(mode, 0, 2);
            y += row + 10f * scale;

            GUI.Label(new Rect(x, y, labelWidth, 24f),
                "速度制限保護の減速度  " + automaticSpeedLimitDecelerationMps2.ToString("0.00") + " m/s²");
            automaticSpeedLimitDecelerationMps2 = GUI.HorizontalSlider(
                new Rect(x, y + 18f, labelWidth, 20f),
                automaticSpeedLimitDecelerationMps2, 0.1f, 1.2f);
            y += row + 8f * scale;

            GUI.Label(new Rect(x, y, labelWidth, 24f),
                "駅停車ブレーキの減速度  " + automaticBrakeDecelerationMps2.ToString("0.00") + " m/s²");
            automaticBrakeDecelerationMps2 = GUI.HorizontalSlider(
                new Rect(x, y + 18f, labelWidth, 20f),
                automaticBrakeDecelerationMps2, 0.1f, 1.0f);
            y += row + 8f * scale;

            GUI.Label(new Rect(x, y, labelWidth, 24f),
                "停車後ブレーキ保持率  " + (automaticBrakeHoldRatio * 100f).ToString("0") + "%");
            automaticBrakeHoldRatio = GUI.HorizontalSlider(
                new Rect(x, y + 25f, labelWidth, 24f),
                automaticBrakeHoldRatio, 0.1f, 1.0f);
            y += row + 8f * scale;

            GUI.Label(new Rect(x, y, labelWidth, 24f), "ホームドア駅名（カンマ区切り）");
            platformDoorStationNames = GUI.TextField(
                new Rect(x, y + 18f, labelWidth, 28f), platformDoorStationNames ?? String.Empty);
            if (routeRuntimeProfile != null)
                routeRuntimeProfile.SetPlatformDoorStations(platformDoorStationNames);
            float actionY = panel.yMax - 88f;
            if (GUI.Button(new Rect(x, actionY - 42f, labelWidth, 34f), "コントローラー設定"))
            {
                controllerPowerAxisPathInput = PlayerPrefs.GetString(
                    SettingsPrefix + "ControllerPowerAxis", String.Empty);
                controllerBrakeAxisPathInput = PlayerPrefs.GetString(
                    SettingsPrefix + "ControllerBrakeAxis", String.Empty);
                controllerSettingsScroll = Vector2.zero;
                controllerSettingsVisible = true;
            }
            BveAndroidRouteImportController routeImporter =
                GetComponent<BveAndroidRouteImportController>();
            if (routeImporter != null && GUI.Button(
                new Rect(x, actionY, labelWidth * 0.62f, 34f), "路線データを読み込む"))
            {
                settingsVisible = false;
                routeImporter.ShowImporter();
            }
            if (GUI.Button(new Rect(x + labelWidth * 0.65f, actionY,
                labelWidth * 0.35f, 34f), "閉じる"))
                settingsVisible = false;
        }

        private void DrawControllerSettingsWindow(float scale)
        {
            float width = Mathf.Min(Screen.width - 28f, 520f * scale);
            float height = Mathf.Min(Screen.height - 28f, 520f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            GUI.Box(panel, String.Empty);

            GUIStyle heading = new GUIStyle(GUI.skin.label);
            heading.fontSize = Mathf.RoundToInt(21f * scale);
            heading.fontStyle = FontStyle.Bold;
            GUI.Label(new Rect(panel.x + 16f, panel.y + 10f, width - 78f, 34f),
                "コントローラー設定", heading);
            if (GUI.Button(new Rect(panel.xMax - 54f, panel.y + 8f, 38f, 34f), "×"))
            {
                controllerSettingsVisible = false;
                return;
            }

            float x = panel.x + 16f;
            float contentWidth = width - 48f;
            float top = panel.y + 52f;
            float bottom = panel.yMax - 58f;
            Rect viewRect = new Rect(x, top, contentWidth, Mathf.Max(40f, bottom - top));
            Rect contentRect = new Rect(0f, 0f, contentWidth - 16f, 710f);
            controllerSettingsScroll = GUI.BeginScrollView(
                viewRect, controllerSettingsScroll, contentRect);

            GUIStyle body = new GUIStyle(GUI.skin.label);
            body.fontSize = Mathf.RoundToInt(14f * scale);
            body.wordWrap = true;
            GUI.Label(new Rect(0f, 0f, contentRect.width, 38f),
                inputRouter == null ? "入力機器を初期化していません。" :
                "接続機器: " + inputRouter.ActiveDeviceName +
                (inputRouter.HasUsableAxes ? "（軸を認識）" : "（操作軸を確認中）"), body);

            GUI.Label(new Rect(0f, 42f, contentRect.width, 24f),
                "検出した軸と現在値（レバーを動かすと数値が変わります）", body);
            string diagnostics = inputRouter != null
                ? inputRouter.GetAxisDiagnostics(16)
                : "入力機器がありません。";
            GUI.Box(new Rect(0f, 68f, contentRect.width, 150f), String.Empty);
            GUI.Label(new Rect(8f, 74f, contentRect.width - 16f, 138f),
                diagnostics, body);

            GUI.Label(new Rect(0f, 226f, contentRect.width, 24f),
                "マスコン（力行）軸のパス", body);
            controllerPowerAxisPathInput = GUI.TextField(
                new Rect(0f, 250f, contentRect.width, 32f),
                controllerPowerAxisPathInput ?? String.Empty);
            GUI.Label(new Rect(0f, 286f, contentRect.width, 24f),
                "ブレーキ軸のパス", body);
            controllerBrakeAxisPathInput = GUI.TextField(
                new Rect(0f, 310f, contentRect.width, 32f),
                controllerBrakeAxisPathInput ?? String.Empty);
            GUI.Label(new Rect(0f, 348f, contentRect.width, 54f),
                "軸のパスは上の一覧から入力します。空欄なら自動判定に戻ります。", body);

            if (inputRouter != null)
            {
                BveTrainInputState liveState = inputRouter.CurrentState;
                GUI.Label(new Rect(0f, 400f, contentRect.width, 24f),
                    "現在の入力  P " + liveState.Power.ToString("0.00") +
                    " / B " + liveState.Brake.ToString("0.00"), body);
            }
            GUI.Label(new Rect(0f, 426f, contentRect.width, 24f),
                "軸の向き・感度調整", body);
            controllerInvertPowerAxis = GUI.Toggle(
                new Rect(0f, 450f, contentRect.width, 26f),
                controllerInvertPowerAxis, "マスコン軸の向きを反転");
            controllerInvertBrakeAxis = GUI.Toggle(
                new Rect(0f, 478f, contentRect.width, 26f),
                controllerInvertBrakeAxis, "ブレーキ軸の向きを反転");
            GUI.Label(new Rect(0f, 506f, contentRect.width, 22f),
                "中立付近の無反応幅  " +
                (controllerAxisDeadZone * 100f).ToString("0") + "%", body);
            controllerAxisDeadZone = GUI.HorizontalSlider(
                new Rect(0f, 528f, contentRect.width, 22f),
                controllerAxisDeadZone, 0f, 0.3f);

            GUI.Label(new Rect(0f, 552f, contentRect.width, 22f),
                "マスコン軸の入力範囲  " +
                controllerPowerAxisMinimum.ToString("0.00") + " ～ " +
                controllerPowerAxisMaximum.ToString("0.00"), body);
            controllerPowerAxisMinimum = GUI.HorizontalSlider(
                new Rect(0f, 576f, contentRect.width, 22f),
                controllerPowerAxisMinimum, -1f, 1f);
            controllerPowerAxisMaximum = GUI.HorizontalSlider(
                new Rect(0f, 600f, contentRect.width, 22f),
                controllerPowerAxisMaximum, -1f, 1f);
            GUI.Label(new Rect(0f, 628f, contentRect.width, 22f),
                "ブレーキ軸の入力範囲  " +
                controllerBrakeAxisMinimum.ToString("0.00") + " ～ " +
                controllerBrakeAxisMaximum.ToString("0.00"), body);
            controllerBrakeAxisMinimum = GUI.HorizontalSlider(
                new Rect(0f, 652f, contentRect.width, 22f),
                controllerBrakeAxisMinimum, -1f, 1f);
            controllerBrakeAxisMaximum = GUI.HorizontalSlider(
                new Rect(0f, 676f, contentRect.width, 22f),
                controllerBrakeAxisMaximum, -1f, 1f);
            GUI.EndScrollView();

            if (GUI.Button(new Rect(panel.x + 16f, panel.yMax - 48f,
                contentWidth * 0.48f, 34f * scale), "設定を適用"))
            {
                if (inputRouter != null)
                {
                    inputRouter.SetCustomAxisPaths(
                        controllerPowerAxisPathInput, controllerBrakeAxisPathInput);
                    inputRouter.ConfigureAxisCalibration(controllerInvertPowerAxis,
                        controllerInvertBrakeAxis, controllerAxisDeadZone);
                    inputRouter.ConfigureAxisRanges(controllerPowerAxisMinimum,
                        controllerPowerAxisMaximum, controllerBrakeAxisMinimum,
                        controllerBrakeAxisMaximum);
                }
                PlayerPrefs.SetString(SettingsPrefix + "ControllerPowerAxis",
                    controllerPowerAxisPathInput ?? String.Empty);
                PlayerPrefs.SetString(SettingsPrefix + "ControllerBrakeAxis",
                    controllerBrakeAxisPathInput ?? String.Empty);
                PlayerPrefs.SetInt(SettingsPrefix + "ControllerInvertPower",
                    controllerInvertPowerAxis ? 1 : 0);
                PlayerPrefs.SetInt(SettingsPrefix + "ControllerInvertBrake",
                    controllerInvertBrakeAxis ? 1 : 0);
                PlayerPrefs.SetFloat(SettingsPrefix + "ControllerDeadZone",
                    controllerAxisDeadZone);
                PlayerPrefs.SetFloat(SettingsPrefix + "ControllerPowerAxisMinimum",
                    controllerPowerAxisMinimum);
                PlayerPrefs.SetFloat(SettingsPrefix + "ControllerPowerAxisMaximum",
                    controllerPowerAxisMaximum);
                PlayerPrefs.SetFloat(SettingsPrefix + "ControllerBrakeAxisMinimum",
                    controllerBrakeAxisMinimum);
                PlayerPrefs.SetFloat(SettingsPrefix + "ControllerBrakeAxisMaximum",
                    controllerBrakeAxisMaximum);
                PlayerPrefs.Save();
                statusMessage = "コントローラーの軸・感度設定を保存しました。";
            }
            if (GUI.Button(new Rect(panel.x + 16f + contentWidth * 0.52f,
                panel.yMax - 48f, contentWidth * 0.48f, 34f * scale), "自動判定に戻す"))
            {
                controllerPowerAxisPathInput = String.Empty;
                controllerBrakeAxisPathInput = String.Empty;
                controllerInvertPowerAxis = false;
                controllerInvertBrakeAxis = false;
                controllerAxisDeadZone = 0.06f;
                controllerPowerAxisMinimum = -1f;
                controllerPowerAxisMaximum = 1f;
                controllerBrakeAxisMinimum = 0f;
                controllerBrakeAxisMaximum = 1f;
                if (inputRouter != null)
                {
                    inputRouter.SetCustomAxisPaths(String.Empty, String.Empty);
                    inputRouter.ConfigureAxisCalibration(false, false, 0.06f);
                    inputRouter.ConfigureAxisRanges(-1f, 1f, 0f, 1f);
                }
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerPowerAxis");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerBrakeAxis");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerInvertPower");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerInvertBrake");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerDeadZone");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerPowerAxisMinimum");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerPowerAxisMaximum");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerBrakeAxisMinimum");
                PlayerPrefs.DeleteKey(SettingsPrefix + "ControllerBrakeAxisMaximum");
                PlayerPrefs.Save();
            }
        }

        private void BuildTrackPreview(BveTrackGeometry geometry, double routeLength)
        {
            if (generatedTrack != null) DestroyGenerated(generatedTrack);
            DestroyGeneratedMaterials();
            generatedTrack = new GameObject("BVE Generated Track");
            generatedTrack.transform.SetParent(transform, false);

            generatedTrack.AddComponent<MeshFilter>();
            var renderer = generatedTrack.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CreatePreviewMaterial("BVE Track", new Color(0.28f, 0.29f, 0.30f));

            generatedTrackRenderers.Clear();
            loadedTrackGeometry = geometry;
            loadedRouteLengthMeters = Math.Max(0.0, routeLength);
            double safeRouteLength = loadedRouteLengthMeters;
            double windowStart = Math.Max(0.0, Math.Min(visibleStartMeters, safeRouteLength));
            double windowEnd = Math.Max(windowStart + 10.0,
                Math.Min(Math.Max(visibleEndMeters, windowStart + 10.0),
                    Math.Max(safeRouteLength, windowStart + 10.0)));

            BveTrackMeshRenderer mainTrack = generatedTrack.AddComponent<BveTrackMeshRenderer>();
            ConfigureTrackRenderer(mainTrack, geometry, windowStart, windowEnd);
            generatedTrackRenderers.Add(mainTrack);

            if (loadedTrackGeometries != null)
            {
                foreach (KeyValuePair<string, BveTrackGeometry> entry in loadedTrackGeometries)
                {
                    if (String.Equals(entry.Key, "0", StringComparison.OrdinalIgnoreCase) ||
                        entry.Value == null) continue;

                    var secondaryObject = new GameObject("BVE Track " + entry.Key);
                    secondaryObject.transform.SetParent(generatedTrack.transform, false);
                    secondaryObject.AddComponent<MeshFilter>();
                    MeshRenderer secondaryMeshRenderer = secondaryObject.AddComponent<MeshRenderer>();
                    secondaryMeshRenderer.sharedMaterial = renderer.sharedMaterial;
                    BveTrackMeshRenderer secondaryTrack = secondaryObject.AddComponent<BveTrackMeshRenderer>();
                    ConfigureTrackRenderer(secondaryTrack, entry.Value, windowStart, windowEnd);
                    generatedTrackRenderers.Add(secondaryTrack);
                }
            }
            lastTrackWindowStartMeters = windowStart;
        }

        private void ConfigureTrackRenderer(BveTrackMeshRenderer track,
            BveTrackGeometry geometry, double windowStart, double windowEnd)
        {
            track.chainageStartMeters = (float)windowStart;
            track.lengthMeters = (float)Math.Max(0.1, windowEnd - windowStart);
            track.sampleSpacingMeters = Mathf.Clamp(trackSampleSpacingMeters, 0.1f, 2f);
            track.SetGeometry(geometry);
        }

        private void UpdateVisibleTrackWindow()
        {
            if (trainDynamics == null || loadedTrackGeometry == null || generatedTrack == null)
                return;
            if (generatedTrackRenderers.Count == 0) return;

            double start = Math.Max(0.0, Math.Min(loadedRouteLengthMeters,
                trainDynamics.DistanceMeters + Math.Max(0.0, visibleStartMeters)));
            double end = Math.Max(start, Math.Min(loadedRouteLengthMeters,
                trainDynamics.DistanceMeters + Math.Max(visibleEndMeters, visibleStartMeters + 10.0)));
            if (end - start < 10.0)
                start = Math.Max(0.0, end - Math.Min(10.0, loadedRouteLengthMeters));

            if (!Double.IsNaN(lastTrackWindowStartMeters) &&
                Math.Abs(start - lastTrackWindowStartMeters) < TrackWindowRebuildThresholdMeters)
                return;

            for (int i = 0; i < generatedTrackRenderers.Count; i++)
            {
                BveTrackMeshRenderer track = generatedTrackRenderers[i];
                if (track == null) continue;
                track.chainageStartMeters = (float)start;
                track.lengthMeters = (float)Math.Max(0.1, end - start);
                track.Rebuild();
            }
            lastTrackWindowStartMeters = start;
        }

        // Rebuild scenery and signal models around the moving cab. Track meshes already
        // stream their own window; without this companion window, every Structure.Put and
        // Repeater instance beyond the initial preview range disappears while driving.
        private void UpdateVisibleStructureWindow()
        {
            if (!operationStarted || trainDynamics == null || loadedRouteDocument == null ||
                loadedTrackGeometry == null || structureSceneRenderer == null)
                return;

            double start = Math.Max(0.0, Math.Min(loadedRouteLengthMeters,
                trainDynamics.DistanceMeters + Math.Max(0.0, visibleStartMeters)));
            double end = Math.Max(start, Math.Min(loadedRouteLengthMeters,
                trainDynamics.DistanceMeters + Math.Max(visibleEndMeters, visibleStartMeters + 10.0)));
            if (end - start < 10.0)
                start = Math.Max(0.0, end - Math.Min(10.0, loadedRouteLengthMeters));

            if (!Double.IsNaN(lastStructureWindowStartMeters) &&
                Math.Abs(start - lastStructureWindowStartMeters) <
                    StructureWindowRebuildThresholdMeters)
                return;

            structureSceneRenderer.Build(loadedRouteDocument, loadedTrackGeometry,
                loadedTrackGeometries, start, end);
            if (routeRuntimeProfile != null)
                structureSceneRenderer.BuildSignals(loadedRouteDocument, routeRuntimeProfile,
                    loadedTrackGeometry, loadedTrackGeometries, start, end);
            lastStructureWindowStartMeters = start;

            LogStructureDiagnostics();
            Debug.Log("[BVE Scene Stream] visible=" + start.ToString("0", CultureInfo.InvariantCulture) +
                "-" + end.ToString("0", CultureInfo.InvariantCulture) +
                " m / structures=" + structureSceneRenderer.LoadedStructureInstanceCount +
                " / signalModels=" + structureSceneRenderer.LoadedSignalModelInstanceCount, this);
            ApplyShadowCastingToGeneratedRenderers();
        }

        private void LogStructureDiagnostics()
        {
            if (structureSceneRenderer == null) return;
            foreach (string diagnostic in structureSceneRenderer.Diagnostics)
            {
                if (String.IsNullOrWhiteSpace(diagnostic) ||
                    !loggedStructureDiagnostics.Add(diagnostic)) continue;
                Debug.LogWarning("[BVE Structure] " + diagnostic, this);
            }
        }

        private Material CreatePreviewMaterial(string materialName, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var material = new Material(shader);
            material.name = materialName;
            material.color = color;
            generatedMaterials.Add(material);
            return material;
        }

        private void LoadUserSettings()
        {
            automaticSpeedLimitProtectionEnabled =
                PlayerPrefs.GetInt(SettingsPrefix + "SpeedProtection", automaticSpeedLimitProtectionEnabled ? 1 : 0) != 0;
            automaticSpeedLimitDecelerationMps2 =
                Mathf.Clamp(PlayerPrefs.GetFloat(SettingsPrefix + "SpeedDeceleration", automaticSpeedLimitDecelerationMps2), 0.1f, 1.2f);
            automaticBrakeMode = (BveAutomaticBrakeMode)Mathf.Clamp(
                PlayerPrefs.GetInt(SettingsPrefix + "StationBrakeMode", (int)automaticBrakeMode), 0, 2);
            automaticBrakeDecelerationMps2 =
                Mathf.Clamp(PlayerPrefs.GetFloat(SettingsPrefix + "StationDeceleration", automaticBrakeDecelerationMps2), 0.1f, 1.0f);
            automaticBrakeHoldRatio =
                Mathf.Clamp(PlayerPrefs.GetFloat(SettingsPrefix + "BrakeHoldRatio", automaticBrakeHoldRatio), 0.1f, 1.0f);
            platformDoorStationNames =
                PlayerPrefs.GetString(SettingsPrefix + "PlatformDoorStations", platformDoorStationNames ?? String.Empty);
            headlightsEnabled = PlayerPrefs.GetInt(SettingsPrefix + "Headlights", 0) != 0;
        }

        private void SaveUserSettings()
        {
            PlayerPrefs.SetInt(SettingsPrefix + "SpeedProtection", automaticSpeedLimitProtectionEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(SettingsPrefix + "SpeedDeceleration", automaticSpeedLimitDecelerationMps2);
            PlayerPrefs.SetInt(SettingsPrefix + "StationBrakeMode", (int)automaticBrakeMode);
            PlayerPrefs.SetFloat(SettingsPrefix + "StationDeceleration", automaticBrakeDecelerationMps2);
            PlayerPrefs.SetFloat(SettingsPrefix + "BrakeHoldRatio", automaticBrakeHoldRatio);
            PlayerPrefs.SetString(SettingsPrefix + "PlatformDoorStations", platformDoorStationNames ?? String.Empty);
            PlayerPrefs.SetInt(SettingsPrefix + "Headlights", headlightsEnabled ? 1 : 0);
            PlayerPrefs.Save();

            if (routeRuntimeProfile != null)
                routeRuntimeProfile.SetPlatformDoorStations(platformDoorStationNames);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveUserSettings();
        }

        private void UpdateHeadlightRig()
        {
            Camera cabCamera = Camera.main;
            if (cabCamera == null) return;

            Transform root = cabCamera.transform;
            Light left = root.Find("BVE Headlight Left") != null
                ? root.Find("BVE Headlight Left").GetComponent<Light>() : null;
            Light right = root.Find("BVE Headlight Right") != null
                ? root.Find("BVE Headlight Right").GetComponent<Light>() : null;

            if (left == null)
                left = CreateHeadlight(root, "BVE Headlight Left",
                    new Vector3(-0.22f, -0.12f, 0.35f));
            if (right == null)
                right = CreateHeadlight(root, "BVE Headlight Right",
                    new Vector3(0.22f, -0.12f, 0.35f));

            left.enabled = headlightsEnabled;
            right.enabled = headlightsEnabled;
        }

        private static Light CreateHeadlight(Transform parent, string objectName,
            Vector3 localPosition)
        {
            var lightObject = new GameObject(objectName);
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.localPosition = localPosition;
            lightObject.transform.localRotation = Quaternion.identity;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 48f;
            light.range = 85f;
            light.intensity = 3.0f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        private void EnsurePreviewCamera()
        {
            if (Camera.main == null)
            {
            var cameraObject = new GameObject("BVE Preview Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.position = new Vector3(0f, 3.2f, -8f);
            cameraObject.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 65f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 3000f;
            cameraObject.AddComponent<AudioListener>();
            }
            EnsureDirectionalShadowLight();
            ApplyRealtimeShadowSettings();
        }

        private void EnsureDirectionalShadowLight()
        {
            Light[] lights = FindObjectsOfType<Light>();
            Light directional = null;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    directional = lights[i];
                    break;
                }
            }

            if (directional == null)
            {
                var lightObject = new GameObject("BVE Preview Directional Light");
                lightObject.transform.SetParent(transform, false);
                lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                directional = lightObject.AddComponent<Light>();
                directional.type = LightType.Directional;
                directional.intensity = 1.1f;
            }

            directional.enabled = true;
            directional.shadows = enableRealtimeShadows ? realtimeShadowType : LightShadows.None;
            directional.shadowStrength = Mathf.Clamp01(realtimeShadowStrength);
            directional.shadowResolution = LightShadowResolution.Medium;
            directional.shadowBias = 0.05f;
            directional.shadowNormalBias = 0.4f;
            directional.shadowNearPlane = 0.2f;
        }

        private void ApplyRealtimeShadowSettings()
        {
            UniversalRenderPipelineAsset pipeline =
                GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null)
            {
                if (pipeline.supportsMainLightShadows)
                {
                    pipeline.shadowDistance = Mathf.Clamp(realtimeShadowDistanceMeters, 25f, 500f);
                    pipeline.shadowCascadeCount = Mathf.Clamp(realtimeShadowCascadeCount, 1, 4);
                }
                else if (enableRealtimeShadows)
                {
                    Debug.LogWarning("URPアセットでメインライトの影が無効です。URP Asset の Main Light > Cast Shadows を有効にしてください。", this);
                }
                if (realtimeShadowType == LightShadows.Soft && !pipeline.supportsSoftShadows)
                    realtimeShadowType = LightShadows.Hard;
            }
            else
            {
                // Built-in fallback. URP projects should configure shadow support in their URP Asset.
                QualitySettings.shadowDistance = Mathf.Clamp(realtimeShadowDistanceMeters, 25f, 500f);
            }

            EnsureDirectionalShadowLight();
        }

        private void ApplyShadowCastingToGeneratedRenderers()
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                renderer.shadowCastingMode = enableRealtimeShadows
                    ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = enableRealtimeShadows;
            }
        }

        private void EnsureGround(double routeLength)
        {
            if (generatedGround != null) DestroyGenerated(generatedGround);
            generatedGround = GameObject.CreatePrimitive(PrimitiveType.Plane);
            generatedGround.name = "BVE Preview Ground";
            generatedGround.transform.SetParent(transform, false);
            generatedGround.transform.position = new Vector3(0f, -0.15f, (float)Math.Max(100f, routeLength * 0.5));
            generatedGround.transform.localScale = new Vector3(300f, 1f, Mathf.Max(100f, (float)routeLength / 10f));
            MeshRenderer groundRenderer = generatedGround.GetComponent<MeshRenderer>();
            groundRenderer.sharedMaterial =
                CreatePreviewMaterial("BVE Ground", new Color(0.20f, 0.34f, 0.22f));
            groundRenderer.shadowCastingMode = ShadowCastingMode.On;
            groundRenderer.receiveShadows = true;
        }

        private static void DestroyGenerated(GameObject value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }

        private void DestroyGeneratedMaterials()
        {
            for (int i = 0; i < generatedMaterials.Count; i++)
                if (generatedMaterials[i] != null)
                {
                    if (Application.isPlaying) Destroy(generatedMaterials[i]);
                    else DestroyImmediate(generatedMaterials[i]);
                }
            generatedMaterials.Clear();
        }

        private void OnDestroy()
        {
            if (generatedTrack != null) DestroyGenerated(generatedTrack);
            if (generatedGround != null) DestroyGenerated(generatedGround);
            DestroyGeneratedMaterials();
        }

    }
}
