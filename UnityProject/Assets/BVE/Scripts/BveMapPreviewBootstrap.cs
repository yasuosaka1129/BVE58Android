using System;
using BVE.Unity.Core;
using BVE.Unity.Geometry;
using BVE.Unity.Import;
using BVE.Unity.Input;
using BVE.Unity.Simulation;
using BVE.Unity.Rendering;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
        private BveRouteRuntimeProfile routeRuntimeProfile;
        private string importedPackageRoot = String.Empty;
        private BveTrackGeometry loadedTrackGeometry;
        private SortedDictionary<string, BveTrackGeometry> loadedTrackGeometries;
        private readonly List<BveTrackMeshRenderer> generatedTrackRenderers =
            new List<BveTrackMeshRenderer>();
        private double loadedRouteLengthMeters;
        private double lastTrackWindowStartMeters = Double.NaN;
        private const double TrackWindowRebuildThresholdMeters = 25.0;

        private void Start()
        {
            if (Application.platform == RuntimePlatform.Android &&
                GetComponent<BveAndroidRouteImportController>() == null)
                gameObject.AddComponent<BveAndroidRouteImportController>();

            if (loadOnStart) LoadRoutePreview();
        }

        private void Update()
        {
            if (!enablePrototypeDynamics || trainDynamics == null) return;
            if (inputRouter != null) inputRouter.ApplyTo(trainDynamics);
            float grade = routeRuntimeProfile != null
                ? routeRuntimeProfile.GetGradePermille(trainDynamics.DistanceMeters)
                : previewGradePermille;
            float speedLimit = routeRuntimeProfile != null
                ? routeRuntimeProfile.GetSpeedLimitKmh(trainDynamics.DistanceMeters, previewSpeedLimitKmh)
                : Mathf.Max(1f, previewSpeedLimitKmh);
            float automaticBrake = Mathf.Max(
                CalculateAutomaticStationBrakeRatio(),
                CalculateAutomaticSpeedLimitBrakeRatio(speedLimit));
            trainDynamics.SetAutomaticBrakeRatio(automaticBrake);
            trainDynamics.Step(Time.deltaTime, grade, speedLimit);
            UpdateVisibleTrackWindow();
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
                // Keep the train secured after it reaches the station stop window.
                // If it is still moving, retain a stronger request until it settles.
                return trainDynamics.SpeedMps > 0.15f
                    ? Mathf.Max(0.7f, Mathf.Clamp01(automaticBrakeHoldRatio))
                    : Mathf.Clamp01(automaticBrakeHoldRatio);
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

        private void InitializeTrainRuntime(BveVehiclePerformance performance)
        {
            if (!enablePrototypeDynamics) return;
            trainDynamics = new BveTrainDynamics(performance ?? new BveVehiclePerformance());
            inputRouter = GetComponent<BveControllerInputRouter>();
            if (inputRouter == null)
                inputRouter = gameObject.AddComponent<BveControllerInputRouter>();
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
            loadedTrackGeometries = null;
            generatedTrackRenderers.Clear();
            try
            {
                if (createPreviewCameraIfMissing) EnsurePreviewCamera();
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

                vehicleSummary = String.Empty;
                trainDynamics = null;
                routeRuntimeProfile = null;
                if (!String.IsNullOrEmpty(route.VehicleFilePath))
                {
                    BveVehicleDocument vehicle = new BveVehicleParser().Load(route.VehicleFilePath, importedPackageRoot);
                    InitializeTrainRuntime(vehicle.FallbackPerformance);
                    vehicleSummary = "車両: " + vehicle.Title + " / 参照 " + vehicle.References.Count + " 件";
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
                routeRuntimeProfile = new BveRouteRuntimeProfile(route, geometry);
                routeRuntimeProfile.SetPlatformDoorStations(platformDoorStationNames);
                statusMessage = "読み込み完了: " + route.Title + " / " + route.Events.Count + " commands";
                BuildTrackPreview(geometry, route.LengthMeters);
                if (createPreviewCameraIfMissing) EnsurePreviewCamera();
                if (createGround) EnsureGround(route.LengthMeters);
                BveStructureSceneRenderer structureRenderer =
                    GetComponent<BveStructureSceneRenderer>();
                if (structureRenderer == null)
                    structureRenderer = gameObject.AddComponent<BveStructureSceneRenderer>();

                structureRenderer.Build(route, geometry, loadedTrackGeometries,
                    Math.Max(0.0, visibleStartMeters),
                    Math.Max(visibleStartMeters, visibleEndMeters));

                foreach (string diagnostic in structureRenderer.Diagnostics)
                    Debug.LogWarning("[BVE Structure Preview] " + diagnostic, this);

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
            if (!String.IsNullOrEmpty(statusMessage))
            {
                GUIStyle style = new GUIStyle(GUI.skin.box);
                style.fontSize = Mathf.Clamp(Screen.width / 32, 18, 30);
                style.alignment = TextAnchor.UpperLeft;
                style.wordWrap = true;
                float width = Mathf.Min(Screen.width - 32f, 760f);
                GUI.Box(new Rect(16f, 16f, width, 160f),
                    statusMessage + (String.IsNullOrEmpty(vehicleSummary) ? String.Empty : "\n" + vehicleSummary), style);
            }

            if (trainDynamics != null)
            {
                float speedKmh = trainDynamics.SpeedMps * 3.6f;
                string drivingStatus = "速度 " + speedKmh.ToString("0.0") + " km/h"
                    + "   制限 " + trainDynamics.CurrentSpeedLimitKmh.ToString("0") + " km/h"
                    + "\n力行 " + trainDynamics.PowerNotch
                    + "   ブレーキ " + trainDynamics.BrakeNotch
                    + "\nブレーキ圧力応答 " + (trainDynamics.ServiceBrakePressureRatio * 100f).ToString("0") + "%"
                    + " / 自動制動 " + (trainDynamics.AutomaticBrakeRatio * 100f).ToString("0") + "%"
                    + (automaticSpeedLimitProtectionEnabled ? " / 速度制限保護ON" : " / 速度制限保護OFF")
                    + (trainDynamics.EmergencyBrakeApplied ? " / 非常ブレーキ" : String.Empty)
                    + "\nブレーキ方式 " + (String.IsNullOrEmpty(trainDynamics.BrakeSystemType)
                        ? "未指定" : trainDynamics.BrakeSystemType)
                    + " / 最大圧力設定 " + trainDynamics.MaximumBrakePressurePa.ToString("0") + " Pa";
                if (routeRuntimeProfile != null)
                {
                    BveStationStopInfo station;
                    if (routeRuntimeProfile.TryGetNextStationStop(trainDynamics.DistanceMeters, out station))
                    {
                        double remaining = station.DistanceMeters - trainDynamics.DistanceMeters;
                        string door = station.DoorSide < 0 ? "左側" :
                            (station.DoorSide > 0 ? "右側" : "開扉指定なし");
                        bool withinStopArea = remaining <= station.RearToleranceMeters &&
                            remaining >= -station.FrontToleranceMeters;
                        string stationState = withinStopArea && trainDynamics.SpeedMps < 0.3f
                            ? "停車範囲内・停車中" : "停車位置まで " + remaining.ToString("0") + " m";
                        string stationName = String.IsNullOrEmpty(station.DisplayName)
                            ? station.StationKey : station.DisplayName;
                        drivingStatus += "\n駅 " + stationName + " / " + door
                            + "\n" + stationState;
                        if (!String.IsNullOrEmpty(station.ArrivalTime) ||
                            !String.IsNullOrEmpty(station.DepartureTime))
                            drivingStatus += "\n到着 " + station.ParsedArrivalTime.ToDisplayString()
                                + "  発車 " + station.ParsedDepartureTime.ToDisplayString();
                        if (station.StoppageSeconds > 0.0)
                            drivingStatus += "\n標準停車 " + station.StoppageSeconds.ToString("0.#") + " 秒";
                    }
                }
                GUIStyle driveStyle = new GUIStyle(GUI.skin.box);
                driveStyle.fontSize = Mathf.Clamp(Screen.width / 36, 16, 26);
                driveStyle.alignment = TextAnchor.MiddleLeft;
                driveStyle.normal.textColor = trainDynamics.IsOverspeed
                    ? new Color(1f, 0.35f, 0.25f) : Color.white;
                driveStyle.wordWrap = true;
                float driveWidth = Mathf.Min(Screen.width - 32f, 420f);
                GUI.Box(new Rect(Screen.width - driveWidth - 16f, 16f, driveWidth, 210f),
                    drivingStatus + (trainDynamics.IsOverspeed
                        ? "\n速度超過 +" + trainDynamics.OverspeedKmh.ToString("0.0") + " km/h"
                        : String.Empty), driveStyle);
            }

            string autoModeLabel = automaticBrakeMode == BveAutomaticBrakeMode.Off ? "OFF" :
                (automaticBrakeMode == BveAutomaticBrakeMode.AllStations ? "全駅" : "ホームドア駅のみ");
            Rect speedProtectionButton = new Rect(16f, Screen.height - 120f, 300f, 48f);
            if (GUI.Button(speedProtectionButton, "速度制限自動ブレーキ: " +
                (automaticSpeedLimitProtectionEnabled ? "ON" : "OFF") + "  (切替)"))
            {
                automaticSpeedLimitProtectionEnabled = !automaticSpeedLimitProtectionEnabled;
            }

            Rect autoBrakeButton = new Rect(16f, Screen.height - 64f, 300f, 48f);
            if (GUI.Button(autoBrakeButton, "停車自動ブレーキ: " + autoModeLabel + "  (切替)"))
            {
                automaticBrakeMode = (BveAutomaticBrakeMode)(((int)automaticBrakeMode + 1) % 3);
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
            if (FindObjectOfType<Light>() == null)
            {
                var lightObject = new GameObject("BVE Preview Directional Light");
                lightObject.transform.SetParent(transform, false);
                lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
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
            generatedGround.GetComponent<MeshRenderer>().sharedMaterial =
                CreatePreviewMaterial("BVE Ground", new Color(0.20f, 0.34f, 0.22f));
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
