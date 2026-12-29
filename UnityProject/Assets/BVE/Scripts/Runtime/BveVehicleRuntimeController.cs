using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Connects the deterministic motion core to a Unity vehicle transform.
/// Call Step from the host fixed-step loop after supplying controller notches.
/// The controller samples loaded BVE performance tables and feeds selected
/// Power.Force / Brake.Force values into the motion model when available.
/// </summary>
public sealed class BveVehicleRuntimeController : MonoBehaviour
{
    private readonly List<BvePassengerMotionRuntime> passengerRuntimes =
        new List<BvePassengerMotionRuntime>();
    public BveTrackRailGeometry RailGeometry { get; private set; }
    public BveVehicleMotionConfig MotionConfig { get; private set; }
    public BveVehicleConsistLayout ConsistLayout { get; private set; }
    public BveVehicleMotionState MotionState { get; private set; }
    public BveVehiclePose CurrentPose { get; private set; }
    public GameObject VehicleObject { get; private set; }
    public double RouteStartTrackPosition { get; private set; }
    public int PowerNotch { get; private set; }
    public int BrakeNotch { get; private set; }
    public int Direction { get; private set; }
    public int LastTravelDirection { get; private set; }
    public BVE.Unity.BveVehicleAudioRuntime AudioRuntime { get; private set; }
    public BveVehiclePerformanceLoader.Result VehiclePerformance { get; private set; }
    public BveAirBrakeConfiguration AirBrakeConfiguration { get; private set; }
    public BveAirBrakePressureState AirBrakePressureState { get; private set; }
    public BveAirBrakeConsistPressureState AirBrakeConsistPressureState { get; private set; }
    public BveAirBrakeConsistStepResult AirBrakeConsistTelemetry { get; private set; }
    public double AirBrakeMaximumPropagationDelaySeconds { get; private set; }
    public double PneumaticBrakeForceN { get; private set; }
    public int AirBrakeCarCount { get; private set; }
    public BveAtsRuntime AtsRuntime { get; private set; }
    public double LastTractiveAccelerationKmhPerSecond { get; private set; }
    public BveRouteSafetyEventDispatcher RouteSafetyEventDispatcher { get; private set; }
    public BveRouteSignalRuntime RouteSignalRuntime { get; private set; }
    public BveSignalSceneController SignalSceneController { get; private set; }
    public BveBackgroundSceneController BackgroundSceneController { get; private set; }
    // Signed curve curvature [1/m] at the train (0 = straight),
    // derived from the sampled rail tangents each step; drives the
    // [Flange] squeal volume.
    public double CurrentCurveCurvature { get; private set; }
    /// <summary>Consist-averaged gradient [permille], signed in the
    /// direction of travel (+ = uphill). HUD diagnostic.</summary>
    public double CurrentGradientPermille { get; private set; }
    /// <summary>Curve radius [m] at the train centre; 0 = straight.</summary>
    public double CurrentCurveRadiusM { get; private set; }
    public BveStationStopRuntime StationStopRuntime { get; private set; }
    public BveRouteTimetableStop NextStationStop
    {
        get { return StationStopRuntime == null ? null : StationStopRuntime.NextStop; }
    }
    public double DistanceToNextStationStopMeters
    {
        get { return StationStopRuntime == null ? 0.0 : StationStopRuntime.DistanceToNextStopMeters; }
    }
    /// <summary>Signed distance to the stop target (positive = ahead,
    /// negative = passed); see BveStationStopRuntime. HUD stop bar.</summary>
    public double SignedDistanceToNextStationStopMeters
    {
        get { return StationStopRuntime == null ? 0.0 : StationStopRuntime.SignedDistanceToNextStopMeters; }
    }
    public double NextStationStopToleranceMinSignedMeters
    {
        get { return StationStopRuntime == null ? 0.0 : StationStopRuntime.NextStopToleranceMinSignedMeters; }
    }
    public double NextStationStopToleranceMaxSignedMeters
    {
        get { return StationStopRuntime == null ? 0.0 : StationStopRuntime.NextStopToleranceMaxSignedMeters; }
    }
    public bool IsWithinStationStopTolerance
    {
        get { return StationStopRuntime != null && StationStopRuntime.IsWithinStopTolerance; }
    }
    public bool IsStoppedAtStation
    {
        get { return StationStopRuntime != null && StationStopRuntime.IsStoppedAtStop; }
    }
    public double RemainingStationDwellSeconds
    {
        get { return StationStopRuntime == null ? 0.0 : StationStopRuntime.RemainingDwellSeconds; }
    }
    public bool CanDepartStation
    {
        get { return StationStopRuntime != null && StationStopRuntime.CanDepart; }
    }
    /// <summary>Passenger-door state machine (station stops + manual).</summary>
    public BveDoorRuntime DoorRuntime { get; private set; }
    /// <summary>
    /// Applied total brake deceleration [km/h/s] from the last step
    /// (electric + pneumatic, from authored data only; no nominal cap).
    /// HUD diagnostic.
    /// </summary>
    public double LastBrakeDecelerationKmhPerSecond { get; private set; }
    /// <summary>Applied electric brake force [N] from the last step.</summary>
    public double LastElectricBrakeForceN { get; private set; }
    private int lastAppliedSignalStateRevision = int.MinValue;
    public BveVehicleStepControlState PowerStepState { get; private set; }
    public BveVehicleStepControlState BrakeStepState { get; private set; }
    public BveVehiclePerformanceSample LastPowerSample { get; private set; }
    public BveVehiclePerformanceSample LastBrakeSample { get; private set; }
    public bool LoadCompensatingEnabled { get; private set; }
    public double LoadCompensationRatio { get; private set; }
    public int PassengerCount { get; private set; }
    public int PassengerCapacity { get; private set; }

    // Motion telemetry is sampled only after a successful simulation step.
    public bool HasMotionTelemetry { get; private set; }
    public double LongitudinalAccelerationMps2 { get; private set; }
    public bool HasBrakeForceTelemetry
    {
        get { return LastBrakeSample != null; }
    }
    public double BrakeForceN
    {
        get { return LastBrakeSample == null ? 0.0 : LastBrakeSample.AppliedForceN; }
    }

    // Read-only electrical telemetry for cab instruments and diagnostic UI.
    // Power and electric-brake currents remain separate because their sign
    // convention depends on the vehicle's electrical system.
    public bool HasCurrentTelemetrySource
    {
        get { return VehiclePerformance != null; }
    }
    public bool HasPowerCurrent
    {
        get { return LastPowerSample != null; }
    }
    public double PowerCurrentA
    {
        get { return LastPowerSample == null ? 0.0 : LastPowerSample.AppliedCurrentA; }
    }
    public bool HasBrakeCurrent
    {
        get { return LastBrakeSample != null; }
    }
    public double BrakeCurrentA
    {
        get { return LastBrakeSample == null ? 0.0 : LastBrakeSample.AppliedCurrentA; }
    }
    public bool HasPowerNoLoadCurrent
    {
        get { return LastPowerSample != null && LastPowerSample.HasNoLoadCurrent; }
    }
    public double PowerNoLoadCurrentA
    {
        get { return HasPowerNoLoadCurrent ? LastPowerSample.NoLoadCurrentA : 0.0; }
    }
    public bool HasBrakeNoLoadCurrent
    {
        get { return LastBrakeSample != null && LastBrakeSample.HasNoLoadCurrent; }
    }
    public double BrakeNoLoadCurrentA
    {
        get { return HasBrakeNoLoadCurrent ? LastBrakeSample.NoLoadCurrentA : 0.0; }
    }

    /// <summary>Registers a passenger rig so it reacts to this vehicle's acceleration.</summary>
    public bool RegisterPassengerRuntime(BvePassengerMotionRuntime passenger)
    {
        if (passenger == null) return false;
        if (!passengerRuntimes.Contains(passenger))
            passengerRuntimes.Add(passenger);
        return true;
    }

    public void ClearPassengerRuntimes()
    {
        passengerRuntimes.Clear();
    }

    /// <summary>
    /// Evaluates the center pose of one car in the current consist. The consist
    /// root is treated as the geometric center; car offsets follow the train's
    /// current travel orientation. Returns false when a car extends beyond the
    /// available sampled rail.
    /// </summary>
    public bool TryGetConsistCarPose(
        int carIndex,
        out BveVehiclePose pose,
        out string diagnostic)
    {
        return TryGetConsistCarFeaturePose(
            carIndex, 0.0, 0.0, 0.0, out pose, out diagnostic);
    }

    /// <summary>
    /// Evaluates a feature point on one consist car. Longitudinal offset is
    /// measured from the car center (+ toward the train front); lateral and
    /// vertical offsets are measured in metres in the rail frame.
    /// </summary>
    public bool TryGetConsistCarFeaturePose(
        int carIndex,
        double longitudinalOffsetFromCarCenterM,
        double lateralOffsetM,
        double verticalOffsetM,
        out BveVehiclePose pose,
        out string diagnostic)
    {
        pose = null;
        diagnostic = string.Empty;
        if (ConsistLayout == null || CurrentPose == null ||
            RailGeometry == null || RailGeometry.Samples == null ||
            RailGeometry.Samples.Count < 2 || MotionState == null)
        {
            diagnostic = "編成または線路位置が初期化されていません。";
            return false;
        }
        if (carIndex < 0 || carIndex >= ConsistLayout.Cars.Count)
        {
            diagnostic = "指定された編成車両番号が範囲外です。";
            return false;
        }
        if (!IsFinitePoseOffset(longitudinalOffsetFromCarCenterM) ||
            !IsFinitePoseOffset(lateralOffsetM) ||
            !IsFinitePoseOffset(verticalOffsetM))
        {
            diagnostic = "車両部品の配置オフセットが不正です。";
            return false;
        }
        if (LastTravelDirection != 1 && LastTravelDirection != -1)
        {
            diagnostic = "列車の進行方向が確定していません。";
            return false;
        }

        double carTrackPosition = CurrentPose.TrackPosition +
            (ConsistLayout.Cars[carIndex].CenterOffsetFromConsistCenterM +
            longitudinalOffsetFromCarCenterM) * LastTravelDirection;
        // Keep the full consist and its optional running gear on the loaded
        // rail range. Short routes may not have enough room for every car.
        double routeStart = RailGeometry.Samples[0].TrackPosition;
        double routeEnd = RailGeometry.Samples[RailGeometry.Samples.Count - 1].TrackPosition;
        carTrackPosition = Math.Max(routeStart, Math.Min(routeEnd, carTrackPosition));

        var placement = new BveStructurePlacement
        {
            TrackPosition = carTrackPosition,
            X = lateralOffsetM,
            Y = verticalOffsetM,
            Z = 0.0
        };
        BveRouteVector3 position;
        BveRouteVector3 forward;
        BveRouteVector3 up;
        if (!BveStructurePlacementTransform.TryEvaluate(
            RailGeometry, placement, out position, out forward, out up,
            out diagnostic))
            return false;
        if (LastTravelDirection < 0)
            forward = forward * -1.0;

        pose = new BveVehiclePose
        {
            Position = position,
            Forward = forward,
            Up = up,
            TrackPosition = carTrackPosition
        };
        return true;
    }

    private static bool IsFinitePoseOffset(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value) &&
            Math.Abs(value) <= 10000.0;
    }

    /// <summary>
    /// Attaches already-loaded BVE performance tables. Curve 0 is the safe
    /// initial state; step tables determine later transitions.
    /// </summary>
    public bool ConfigurePerformance(
        BveVehiclePerformanceLoader.Result performance,
        out string diagnostic)
    {
        return ConfigurePerformance(performance, false, out diagnostic);
    }

    public bool ConfigurePerformance(
        BveVehiclePerformanceLoader.Result performance,
        bool loadCompensatingEnabled,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (performance == null || performance.Tables == null)
        {
            diagnostic = "車両性能データがありません。";
            return false;
        }
        // Dummy (plugin-only) tables no longer reject the whole
        // vehicle: the dummy section contributes zero force and the
        // real section (for example the 3300-series Brake table) is
        // used as authored. No nominal-acceleration substitute.
        BveVehiclePerformanceTable powerForce = null;
        BveVehiclePerformanceTable powerCurrent = null;
        bool hasPower = !performance.HasDummyPowerTable &&
            performance.Tables.TryGetValue("Power.Force", out powerForce) &&
            performance.Tables.TryGetValue("Power.Current", out powerCurrent) &&
            powerForce.CurveCount >= 1 &&
            powerForce.CurveCount == powerCurrent.CurveCount;
        BveVehiclePerformanceTable brakeForce = null;
        BveVehiclePerformanceTable brakeCurrent = null;
        bool hasBrake = !performance.HasDummyBrakeTable &&
            performance.Tables.TryGetValue("Brake.Force", out brakeForce) &&
            performance.Tables.TryGetValue("Brake.Current", out brakeCurrent) &&
            brakeForce.CurveCount >= 1 &&
            brakeForce.CurveCount == brakeCurrent.CurveCount;

        BveVehicleStepParameterTable powerParameters;
        BveVehicleStepParameterTable brakeParameters;
        performance.StepParameters.TryGetValue("Power.Params", out powerParameters);
        performance.StepParameters.TryGetValue("Brake.Params", out brakeParameters);
        if ((hasPower && powerParameters != null &&
                powerParameters.CurveCount != powerForce.CurveCount) ||
            (hasBrake && brakeParameters != null &&
                brakeParameters.CurveCount != brakeForce.CurveCount))
        {
            diagnostic = "Params と性能テーブルの特性曲線数が一致しません。";
            return false;
        }

        // Plugin configuration (RC_*.csv) replaces the Power.Params
        // rows it authors; rows it does not author (Jerk, ResetTime)
        // keep the Params.csv values.
        BvePluginPerformanceConfig plugin = performance.PluginConfig;
        if (hasPower && plugin != null &&
            plugin.PowerStepParameters != null &&
            plugin.PowerStepParameters.CurveCount == powerForce.CurveCount)
        {
            var merged = new BveVehicleStepParameterTable
            {
                SourcePath = plugin.PowerStepParameters.SourcePath,
                Header = plugin.PowerStepParameters.Header,
                CurveCount = powerForce.CurveCount
            };
            if (powerParameters != null)
                foreach (KeyValuePair<string, BveVehicleStepParameterRow> row
                        in powerParameters.Rows)
                    merged.Rows[row.Key] = row.Value;
            foreach (KeyValuePair<string, BveVehicleStepParameterRow> row
                    in plugin.PowerStepParameters.Rows)
                merged.Rows[row.Key] = row.Value;
            performance.StepParameters["Power.Params"] = merged;
        }

        VehiclePerformance = performance;
        LoadCompensatingEnabled = loadCompensatingEnabled;
        LoadCompensationRatio = 0.0;
        PassengerCount = 0;
        PassengerCapacity = 0;
        PowerStepState = new BveVehicleStepControlState();
        BrakeStepState = new BveVehicleStepControlState();
        LastPowerSample = null;
        LastBrakeSample = null;
        if (performance.HasDummyPowerTable)
            diagnostic = "性能: 力行表なし（DLL内のみ）";
        return true;
    }

    /// <summary>
    /// One-line provenance of the performance values in use, for the
    /// HUD diagnostic: which source files drive traction/braking and
    /// whether any section is a plugin dummy. There is no nominal
    /// fallback; unauthored performance is zero.
    /// </summary>
    public string PerformanceSourceDiagnosticText()
    {
        if (VehiclePerformance == null)
            return "性能: 元ファイル参照なし（引張力・電気制動力0）";
        string power = VehiclePerformance.HasDummyPowerTable
            ? "力行表なし（DLL内のみ）" : "Power表";
        string brake = VehiclePerformance.HasDummyBrakeTable
            ? "電気ブレーキ表なし（DLL内のみ）" : "Brake表";
        string plugin = VehiclePerformance.PluginConfig == null
            ? "プラグイン設定なし"
            : VehiclePerformance.PluginConfig.SourceDescription;
        string resistance = MotionConfig != null &&
                MotionConfig.RunningResistanceFactors != null
            ? "走行抵抗係数あり" : "走行抵抗0";
        string curve = MotionConfig != null &&
                MotionConfig.HasCurveResistanceFactor
            ? "曲線抵抗係数あり" : "曲線抵抗0";
        return "性能: 元ファイル参照 " + power + "/" + brake +
            " " + plugin + " " + resistance + "/" + curve +
            " 公称フォールバックなし";
    }

    /// <summary>Applies the authored [Door] CloseTime.</summary>
    public void ConfigureDoors(double doorCloseTimeSeconds)
    {
        if (DoorRuntime == null) DoorRuntime = new BveDoorRuntime();
        DoorRuntime.Configure(doorCloseTimeSeconds);
    }

    /// <summary>
    /// Updates the load ratio from the current passenger count and rated capacity.
    /// Over-capacity counts are accepted but the compensation ratio is capped at 1.
    /// </summary>
    public bool SetPassengerLoad(int passengerCount, int passengerCapacity)
    {
        if (passengerCount < 0 || passengerCapacity <= 0)
            return false;
        PassengerCount = passengerCount;
        PassengerCapacity = passengerCapacity;
        double ratio = Math.Min(1.0,
            (double)passengerCount / passengerCapacity);
        LoadCompensationRatio = ratio;
        return true;
    }

    /// <summary>
    /// Configures the controller from the selected scenario's loaded vehicle
    /// data, including the Vehicle Parameters load-compensation switch.
    /// Passenger occupancy remains a separate runtime input.
    /// </summary>
    public bool ConfigureFromScenarioLoadResult(
        BveScenarioWorldLoadResult loadResult,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (loadResult == null || !loadResult.Success)
        {
            diagnostic = "正常に読み込まれたシナリオ結果が必要です。";
            return false;
        }
        if (loadResult.VehiclePerformance == null)
        {
            diagnostic = "選択車両の PerformanceCurve が読み込まれていません。";
            return false;
        }

        bool loadCompensatingEnabled =
            loadResult.VehicleParameters != null &&
            loadResult.VehicleParameters.LoadCompensating;
        ConfigureDoors(loadResult.VehicleParameters == null
            ? 0.0 : loadResult.VehicleParameters.DoorCloseTimeSeconds);
        return ConfigurePerformance(
            loadResult.VehiclePerformance,
            loadCompensatingEnabled,
            out diagnostic);
    }

    /// <summary>
    /// Initializes this controller directly from a successfully loaded scenario.
    /// This connects the parsed Dynamics mass and PerformanceCurve data to the
    /// actual runtime instead of requiring callers to copy them manually.
    /// </summary>
    public bool InitializeFromScenarioLoadResult(
        GameObject vehicleObject,
        BveTrackRailGeometry railGeometry,
        double routeStartTrackPosition,
        BveScenarioWorldLoadResult loadResult,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (loadResult == null || !loadResult.Success)
        {
            diagnostic = "正常に読み込まれたシナリオ結果が必要です。";
            return false;
        }
        if (loadResult.VehicleMotionConfig == null)
        {
            diagnostic = "車両 Parameters の Dynamics から走行設定を作成できません。";
            return false;
        }
        if (loadResult.Plan == null || !loadResult.Plan.HasVehicle ||
            loadResult.Vehicle == null)
        {
            diagnostic = "シナリオに有効な車両ファイルが選択されていません。";
            return false;
        }
        if (loadResult.VehiclePerformance == null)
        {
            diagnostic = "選択車両の PerformanceCurve が読み込まれていません。";
            return false;
        }

        BveVehicleMotionConfig config = loadResult.VehicleMotionConfig;
        BveVehicleConsistLayout consistLayout = null;
        if (loadResult.VehicleParameters != null &&
            !BveVehicleConsistLayout.TryCreate(
                loadResult.VehicleParameters, out consistLayout, out diagnostic))
        {
            diagnostic = "編成レイアウトを作成できません: " + diagnostic;
            return false;
        }
        if (!ConfigureFromScenarioLoadResult(loadResult, out diagnostic))
            return false;
        if (!Initialize(vehicleObject, railGeometry, routeStartTrackPosition,
            config))
        {
            diagnostic = "シナリオの車両設定でランタイムを初期化できませんでした。";
            return false;
        }
        ConsistLayout = consistLayout;
        ConfigureRouteSafetyEvents(loadResult.RouteSafetyEvents);
        ConfigureRouteSignalRuntime(
            loadResult.RouteSafetyEvents, loadResult.SignalAspects);
        return true;
    }

    public bool SetLoadCompensationRatio(double ratio)
    {
        if (!IsFinite(ratio) || ratio < 0.0 || ratio > 1.0)
            return false;
        LoadCompensationRatio = ratio;
        return true;
    }

    public bool Initialize(
        GameObject vehicleObject,
        BveTrackRailGeometry railGeometry,
        double routeStartTrackPosition,
        BveVehicleMotionConfig motionConfig)
    {
        if (vehicleObject == null || railGeometry == null ||
            railGeometry.Samples == null || railGeometry.Samples.Count < 2 ||
            motionConfig == null || !IsFinite(routeStartTrackPosition) ||
            routeStartTrackPosition < railGeometry.Samples[0].TrackPosition ||
            routeStartTrackPosition > railGeometry.Samples[railGeometry.Samples.Count - 1].TrackPosition)
            return false;

        VehicleObject = vehicleObject;
        AtsRuntime = new BveAtsRuntime();
        RouteSignalRuntime = null;
        SignalSceneController = null;
        BackgroundSceneController = null;
        StationStopRuntime = null;
        if (DoorRuntime == null) DoorRuntime = new BveDoorRuntime();
        else DoorRuntime.Reset();
        LastBrakeDecelerationKmhPerSecond = 0.0;
        LastElectricBrakeForceN = 0.0;
        lastAppliedSignalStateRevision = int.MinValue;
        AudioRuntime = vehicleObject.GetComponent<BVE.Unity.BveVehicleAudioRuntime>();
        AirBrakeConfiguration = null;
        AirBrakePressureState = null;
        AirBrakeConsistPressureState = null;
        AirBrakeConsistTelemetry = null;
        AirBrakeMaximumPropagationDelaySeconds = 0.0;
        PneumaticBrakeForceN = 0.0;
        AirBrakeCarCount = 1;
        RailGeometry = railGeometry;
        RouteStartTrackPosition = routeStartTrackPosition;
        // Keep the scenario-load result's parsed configuration immutable.
        // SetConsistLayout may upgrade this runtime copy to inertia-inclusive
        // mass, but must not mutate the source document returned to the UI.
        MotionConfig = new BveVehicleMotionConfig
        {
            MassKg = motionConfig.MassKg,
            PowerNotchCount = motionConfig.PowerNotchCount,
            BrakeNotchCount = motionConfig.BrakeNotchCount,
            MotorcarCount = Math.Max(1, motionConfig.MotorcarCount),
            TotalCarCount = motionConfig.TotalCarCount,
            RunningResistanceFactors = motionConfig.RunningResistanceFactors,
            HasCurveResistanceFactor = motionConfig.HasCurveResistanceFactor,
            CurveResistanceFactor = motionConfig.CurveResistanceFactor
        };
        ConsistLayout = null;
        MotionState = new BveVehicleMotionState
        {
            SpeedMps = 0.0,
            TrackDistanceM = 0.0
        };
        PowerNotch = 0;
        BrakeNotch = 0;
        Direction = 0;
        LastTravelDirection = 1;
        HasMotionTelemetry = false;
        LongitudinalAccelerationMps2 = 0.0;
        LastPowerSample = null;
        LastBrakeSample = null;
        PowerStepState = null;
        BrakeStepState = null;
        CurrentPose = null;
        return ApplyPose();
    }

    /// <summary>
    /// Connects the parsed Vehicle Parameters pneumatic brake configuration.
    /// The model runs alongside the electric brake performance table and feeds
    /// its cylinder force into the same longitudinal motion step.
    /// </summary>
    public bool ConfigureAirBrakeSystem(
        BveAirBrakeConfiguration configuration,
        int carCount,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (configuration == null)
        {
            diagnostic = "Vehicle Parameters に対応する Ecb / Smee / Cl 設定がありません。";
            return false;
        }
        if (carCount < 1 || carCount > 100)
        {
            diagnostic = "空気ブレーキの編成車両数が範囲外です。";
            return false;
        }
        if (!configuration.IsValid(out diagnostic))
            return false;

        double carLengthM = ConsistLayout != null
            ? ConsistLayout.CarLengthM
            : BveAirBrakeConsistModel.DefaultCarLengthM;
        BveAirBrakeConsistPressureState initial =
            BveAirBrakeConsistModel.CreateInitialState(
                configuration, carCount, carLengthM,
                BveAirBrakeConsistModel.DefaultPropagationSpeedMps);
        if (initial == null)
        {
            diagnostic = "車両ごとの空気ブレーキ初期圧力状態を作成できません。";
            return false;
        }
        AirBrakeConfiguration = configuration;
        AirBrakeConsistPressureState = initial;
        AirBrakePressureState = initial.Cars[0];
        AirBrakeCarCount = carCount;
        AirBrakeMaximumPropagationDelaySeconds =
            configuration.Type == BveAirBrakeType.Ecb ? 0.0 :
            Math.Max(0, carCount - 1) * carLengthM /
                BveAirBrakeConsistModel.DefaultPropagationSpeedMps;
        PneumaticBrakeForceN = 0.0;
        return true;
    }

    public bool TryGetAirBrakePressureKPa(string subject, out double pressureKPa)
    {
        return BveAirBrakeModel.TryGetPressureKPa(
            AirBrakeConfiguration, AirBrakePressureState,
            subject, out pressureKPa);
    }

    public bool TryGetAirBrakeCarPressureKPa(
        int carIndex, string subject, out double pressureKPa)
    {
        return BveAirBrakeConsistModel.TryGetCarPressureKPa(
            AirBrakeConfiguration, AirBrakeConsistPressureState,
            carIndex, subject, out pressureKPa);
    }

    public bool TryGetAirBrakeCarBrakeTelemetry(
        int carIndex, out BveAirBrakeStepResult telemetry)
    {
        telemetry = null;
        if (AirBrakeConsistTelemetry == null ||
            AirBrakeConsistTelemetry.Cars == null ||
            carIndex < 0 || carIndex >= AirBrakeConsistTelemetry.Cars.Length)
            return false;
        telemetry = AirBrakeConsistTelemetry.Cars[carIndex];
        return telemetry != null;
    }

    /// <summary>Sets optional parsed consist geometry for car and passenger placement.</summary>
    public void SetConsistLayout(BveVehicleConsistLayout layout)
    {
        ConsistLayout = layout;
        if (layout != null && MotionConfig != null &&
            BveAirBrakeConfiguration.IsFinite(layout.EffectiveInertialMassKg) &&
            layout.EffectiveInertialMassKg > 0.0)
        {
            // Dynamics inertia factors represent rotating mass. Motion and
            // per-car brake telemetry use the same effective-mass basis.
            MotionConfig.MassKg = layout.EffectiveInertialMassKg;
            if (layout.Cars != null && layout.Cars.Count > 0)
                MotionConfig.TotalCarCount = layout.Cars.Count;
        }
        // The world launcher attaches the aggregate consist metadata after
        // creating the train controller. Rebuild the not-yet-stepped brake
        // state with the real car length so rear-car command timing is correct.
        if (layout == null || AirBrakeConfiguration == null ||
            layout.Cars == null || layout.Cars.Count != AirBrakeCarCount)
            return;

        BveAirBrakeConsistPressureState initial =
            BveAirBrakeConsistModel.CreateInitialState(
                AirBrakeConfiguration, AirBrakeCarCount,
                layout.CarLengthM,
                BveAirBrakeConsistModel.DefaultPropagationSpeedMps);
        if (initial == null)
            return;

        AirBrakeConsistPressureState = initial;
        AirBrakePressureState = initial.Cars[0];
        AirBrakeMaximumPropagationDelaySeconds =
            AirBrakeConfiguration.Type == BveAirBrakeType.Ecb ? 0.0 :
            Math.Max(0, AirBrakeCarCount - 1) * layout.CarLengthM /
                BveAirBrakeConsistModel.DefaultPropagationSpeedMps;
        PneumaticBrakeForceN = 0.0;
    }

    /// <summary>Sets normalized controller inputs; actual limits are clamped by the motion model.</summary>
    public void SetController(int powerNotch, int brakeNotch, int direction)
    {
        PowerNotch = powerNotch;
        BrakeNotch = brakeNotch;
        if (direction == 0)
        {
            Direction = 0;
            return;
        }
        if (direction != -1 && direction != 1)
            return;

        // Direction changes are only accepted at standstill. Re-anchor the
        // distance accumulator at the train's current absolute track position;
        // otherwise reversing would measure backwards from the original spawn
        // point and could teleport the train outside the route.
        if (direction != LastTravelDirection)
        {
            if (MotionState == null || MotionState.SpeedMps >= 0.05)
                return;
            if (CurrentPose != null)
                RouteStartTrackPosition = CurrentPose.TrackPosition;
            if (MotionState != null)
                MotionState.TrackDistanceM = 0.0;
            LastTravelDirection = direction;
        }
        Direction = direction;
    }

    public void SetAtsMode(BveAtsMode mode)
    {
        if (AtsRuntime == null) AtsRuntime = new BveAtsRuntime();
        AtsRuntime.SetMode(mode);
    }

    public bool SetAtsSignalAspect(BveAtsSignalAspect aspect)
    {
        if (AtsRuntime == null) AtsRuntime = new BveAtsRuntime();
        return AtsRuntime.SetSignalAspect(aspect);
    }

    public bool NotifyAtsStopSignalBeacon()
    {
        if (AtsRuntime == null) AtsRuntime = new BveAtsRuntime();
        return AtsRuntime.NotifyStopSignalBeacon();
    }

    public void ConfigureRouteSafetyEvents(BveRouteSafetyEventCatalog catalog)
    {
        RouteSafetyEventDispatcher = catalog == null
            ? null : new BveRouteSafetyEventDispatcher(catalog);
    }

    public void ConfigureSignalSceneController(
        BveSignalSceneController sceneController)
    {
        SignalSceneController = sceneController;
        lastAppliedSignalStateRevision = int.MinValue;
        if (SignalSceneController != null && RouteSignalRuntime != null)
        {
            SignalSceneController.ApplyStates(RouteSignalRuntime.States);
            lastAppliedSignalStateRevision = RouteSignalRuntime.StateRevision;
        }
    }

    public void ConfigureRouteSignalRuntime(
        BveRouteSafetyEventCatalog catalog,
        BveSignalAspectLoadResult signalAspects)
    {
        RouteSignalRuntime = catalog == null
            ? null : new BveRouteSignalRuntime(catalog, signalAspects);
        lastAppliedSignalStateRevision = int.MinValue;
        if (SignalSceneController != null && RouteSignalRuntime != null)
        {
            SignalSceneController.ApplyStates(RouteSignalRuntime.States);
            lastAppliedSignalStateRevision = RouteSignalRuntime.StateRevision;
        }
    }

    public void ConfigureBackgroundSceneController(
        BveBackgroundSceneController backgroundController)
    {
        BackgroundSceneController = backgroundController;
        if (BackgroundSceneController != null && CurrentPose != null)
        {
            BackgroundSceneController.ApplyTrackPosition(CurrentPose.TrackPosition);
            BackgroundSceneController.SetTrackHeading(
                Math.Atan2(CurrentPose.Forward.X, CurrentPose.Forward.Z));
        }
    }

    public void ConfigureStationStops(
        IList<BveRouteTimetableStop> stationStops)
    {
        if (stationStops == null || stationStops.Count == 0)
        {
            StationStopRuntime = null;
            return;
        }
        var runtime = new BveStationStopRuntime();
        runtime.Configure(stationStops);
        StationStopRuntime = runtime;
        if (DoorRuntime == null) DoorRuntime = new BveDoorRuntime();
        if (CurrentPose != null && MotionState != null)
            StationStopRuntime.Update(CurrentPose.TrackPosition,
                LastTravelDirection, MotionState.SpeedMps, 0.0);
    }

    /// <summary>Driver door button (HUD / key): toggle doors at a standstill.</summary>
    public void ToggleDoors()
    {
        if (DoorRuntime == null) DoorRuntime = new BveDoorRuntime();
        DoorRuntime.RequestToggle();
    }

    public bool ResetAts()
    {
        return AtsRuntime != null && MotionState != null &&
            AtsRuntime.TryReset(MotionState.SpeedMps);
    }

    public bool ConfirmAts()
    {
        return AtsRuntime != null && AtsRuntime.Confirm();
    }

    /// <summary>Advances motion and updates the visible vehicle transform atomically.</summary>
    public bool Step(double deltaTimeSeconds, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (MotionState == null || MotionConfig == null ||
            RailGeometry == null || VehicleObject == null)
        {
            diagnostic = "車両ランタイムが初期化されていません。";
            return false;
        }

        if (AtsRuntime == null) AtsRuntime = new BveAtsRuntime();
        double currentTrackPosition = RouteStartTrackPosition +
            MotionState.TrackDistanceM * LastTravelDirection;
        if (RouteSafetyEventDispatcher != null)
            RouteSafetyEventDispatcher.AdvanceTo(currentTrackPosition, AtsRuntime);
        double trainFrontPosition = currentTrackPosition;
        if (RouteSignalRuntime != null)
        {
            // Keep the block occupied until the rear of the consist clears it.
            double consistLength = ConsistLayout != null
                ? ConsistLayout.CarLengthM * ConsistLayout.Cars.Count : 0.0;
            double halfConsistLength = consistLength * 0.5;
            trainFrontPosition = currentTrackPosition +
                halfConsistLength * LastTravelDirection;
            double trainRearPosition = currentTrackPosition -
                halfConsistLength * LastTravelDirection;
            RouteSignalRuntime.Update(trainFrontPosition, trainRearPosition);
            if (SignalSceneController != null &&
                lastAppliedSignalStateRevision != RouteSignalRuntime.StateRevision)
            {
                SignalSceneController.ApplyStates(RouteSignalRuntime.States);
                lastAppliedSignalStateRevision = RouteSignalRuntime.StateRevision;
            }
            // Feed ATS the aspect of the next signal ahead of the train
            // front. The previous code fed the occupied (rear) block's
            // signal, which is the stop aspect for the train's own
            // block, so ATS saw a permanent stop indication.
            int nextAspect = -1;
            double nextDistance = double.MaxValue;
            for (int i = 0; i < RouteSignalRuntime.States.Count; i++)
            {
                BveRouteSignalState state = RouteSignalRuntime.States[i];
                if (state == null) continue;
                double ahead = (state.StartTrackPosition -
                    trainFrontPosition) * LastTravelDirection;
                if (ahead > 1e-7 && ahead < nextDistance)
                {
                    nextDistance = ahead;
                    nextAspect = state.AspectIndex;
                }
            }
            if (nextAspect >= 0)
            {
                AtsRuntime.CurrentSignalIndex = nextAspect;
                AtsRuntime.SetSignalAspect(nextAspect == 0
                    ? BveAtsSignalAspect.Stop : BveAtsSignalAspect.Clear);
            }
        }
        AtsRuntime.Update(MotionState.SpeedMps);
        bool atsBrakeOverride = AtsRuntime.IsBrakeInterventionActive;
        // Door interlock: no traction until the doors are fully closed.
        bool doorInterlock = DoorRuntime != null &&
            DoorRuntime.IsNotFullyClosed;
        int effectivePowerNotch = atsBrakeOverride || doorInterlock
            ? 0 : PowerNotch;
        int effectiveBrakeNotch = atsBrakeOverride
            ? MotionConfig.BrakeNotchCount : BrakeNotch;

        BveVehicleStepControlState nextPowerStep = PowerStepState;
        BveVehicleStepControlState nextBrakeStep = BrakeStepState;
        BveVehiclePerformanceSample nextPowerSample = null;
        BveVehiclePerformanceSample nextBrakeSample = null;
        // Regulated force per motor car (current limiting + jerk
        // regulation + sentinel guard applied); see
        // BveVehicleCurrentRegulator.
        double regulatedPowerForcePerMotorcarN = 0.0;
        double regulatedBrakeForcePerMotorcarN = 0.0;
        if (VehiclePerformance != null)
        {
            if (!AdvancePerformanceStep("Power", PowerStepState,
                    effectivePowerNotch, MotionConfig.PowerNotchCount,
                    true, false, deltaTimeSeconds,
                    out nextPowerStep, out nextPowerSample,
                    out regulatedPowerForcePerMotorcarN, out diagnostic))
                return false;
            if (!AdvancePerformanceStep("Brake", BrakeStepState,
                    effectiveBrakeNotch, MotionConfig.BrakeNotchCount,
                    false, atsBrakeOverride, deltaTimeSeconds,
                    out nextBrakeStep, out nextBrakeSample,
                    out regulatedBrakeForcePerMotorcarN, out diagnostic))
                return false;
        }

        BveAirBrakeConsistPressureState nextAirBrakeConsistState =
            AirBrakeConsistPressureState;
        BveAirBrakeConsistStepResult nextAirBrakeConsistResult = null;
        double pneumaticBrakeForceN = 0.0;
        if (AirBrakeConfiguration != null)
        {
            // Performance-table forces are per motor car (see
            // BveVehicleMotionConfig.MotorcarCount).
            double electricBrakeForceN =
                regulatedBrakeForcePerMotorcarN *
                    Math.Max(1, MotionConfig.MotorcarCount);
            if (!BveAirBrakeConsistModel.TryStep(
                AirBrakeConfiguration, AirBrakeConsistPressureState,
                effectiveBrakeNotch, atsBrakeOverride,
                electricBrakeForceN,
                Math.Abs(MotionState.SpeedMps) * 3.6,
                deltaTimeSeconds, ConsistLayout,
                out nextAirBrakeConsistState, out nextAirBrakeConsistResult,
                out diagnostic))
                return false;
            pneumaticBrakeForceN =
                nextAirBrakeConsistResult.TotalPneumaticBrakeForceN;
        }

        double gradientRatio;
        double curvaturePerMeter;
        SampleGradientAndCurvature(currentTrackPosition,
            out gradientRatio, out curvaturePerMeter);

        BveVehicleMotionState nextState;
        {
            // Every force comes from authored data: performance-table
            // traction/electric brake (zero for dummy sections or when
            // no table is loaded) plus pneumatic brake force. No
            // nominal-acceleration fallback, adhesion cap or brake
            // deceleration cap is applied.
            double tractiveForceN = regulatedPowerForcePerMotorcarN *
                Math.Max(1, MotionConfig.MotorcarCount);
            double electricBrakeForceN =
                regulatedBrakeForcePerMotorcarN *
                    Math.Max(1, MotionConfig.MotorcarCount);
            double brakingForceN = electricBrakeForceN + pneumaticBrakeForceN;
            LastTractiveAccelerationKmhPerSecond = MotionConfig.MassKg > 0.0
                ? tractiveForceN / MotionConfig.MassKg * 3.6 : 0.0;
            LastElectricBrakeForceN = electricBrakeForceN;
            LastBrakeDecelerationKmhPerSecond = MotionConfig.MassKg > 0.0
                ? brakingForceN / MotionConfig.MassKg * 3.6 : 0.0;
            if (!BveVehicleMotionModel.TryStepWithForces(
                MotionConfig, MotionState, tractiveForceN, brakingForceN,
                Direction, deltaTimeSeconds, gradientRatio,
                curvaturePerMeter, out nextState, out diagnostic))
                return false;
        }

        // Stop at the end of the sampled route instead of letting the
        // accumulated travel distance move the train beyond available geometry.
        double routeMinimum = RailGeometry.Samples[0].TrackPosition;
        double routeMaximum = RailGeometry.Samples[RailGeometry.Samples.Count - 1].TrackPosition;
        double maximumTravel = LastTravelDirection > 0
            ? routeMaximum - RouteStartTrackPosition
            : RouteStartTrackPosition - routeMinimum;
        if (nextState.TrackDistanceM >= maximumTravel)
        {
            nextState.TrackDistanceM = Math.Max(0.0, maximumTravel);
            nextState.SpeedMps = 0.0;
        }

        BveVehiclePose nextPose;
        if (!BveVehicleTrackPose.TryEvaluate(
            RailGeometry, RouteStartTrackPosition,
            nextState.TrackDistanceM, LastTravelDirection,
            out nextPose, out diagnostic))
            return false;

        // Commit simulation state only after the new track pose is valid.
        double longitudinalAcceleration =
            (nextState.SpeedMps - MotionState.SpeedMps) / deltaTimeSeconds;
        LongitudinalAccelerationMps2 = longitudinalAcceleration;
        HasMotionTelemetry = true;
        MotionState = nextState;
        CurrentPose = nextPose;
        if (BackgroundSceneController != null)
        {
            BackgroundSceneController.ApplyTrackPosition(nextPose.TrackPosition);
            // The background panorama is authored relative to the
            // direction of travel, so its yaw follows the track
            // heading (not the camera look direction).
            BackgroundSceneController.SetTrackHeading(
                Math.Atan2(nextPose.Forward.X, nextPose.Forward.Z));
        }
        if (StationStopRuntime != null)
        {
            BveDayNightLightingRuntime clock =
                BveDayNightLightingRuntime.Active;
            double currentTimeSeconds = clock != null && clock.ScheduleLinked
                ? clock.TimeOfDayHours * 3600.0 : -1.0;
            StationStopRuntime.Update(
                nextPose.TrackPosition, LastTravelDirection,
                nextState.SpeedMps, deltaTimeSeconds, currentTimeSeconds);
        }
        if (DoorRuntime != null)
        {
            DoorRuntime.Update(deltaTimeSeconds, nextState.SpeedMps,
                StationStopRuntime == null
                    ? null : StationStopRuntime.NextStop,
                StationStopRuntime != null &&
                    StationStopRuntime.IsStoppedAtStop,
                StationStopRuntime == null
                    ? 0.0 : StationStopRuntime.RemainingDwellSeconds,
                LastTravelDirection);
            bool doorOpening;
            int doorSide;
            if (AudioRuntime != null &&
                DoorRuntime.TryConsumeSoundRequest(
                    out doorOpening, out doorSide))
                AudioRuntime.PlayDoorSound(doorOpening, doorSide);
            else
                DoorRuntime.TryConsumeSoundRequest(
                    out doorOpening, out doorSide);
        }
        double lateralAcceleration = EstimateLateralAcceleration(
            nextPose.TrackPosition, nextState.SpeedMps, LastTravelDirection);
        for (int i = 0; i < passengerRuntimes.Count; i++)
            if (passengerRuntimes[i] != null)
                passengerRuntimes[i].Step(
                    longitudinalAcceleration, lateralAcceleration, deltaTimeSeconds);
        if (VehiclePerformance != null)
        {
            PowerStepState = nextPowerStep;
            BrakeStepState = nextBrakeStep;
            LastPowerSample = nextPowerSample;
            LastBrakeSample = nextBrakeSample;
        }
        if (AirBrakeConfiguration != null)
        {
            AirBrakeConsistPressureState = nextAirBrakeConsistState;
            AirBrakeConsistTelemetry = nextAirBrakeConsistResult;
            AirBrakePressureState = nextAirBrakeConsistState.Cars[0];
            AirBrakeMaximumPropagationDelaySeconds =
                nextAirBrakeConsistResult.MaximumCommandPropagationDelaySeconds;
            PneumaticBrakeForceN = pneumaticBrakeForceN;
        }
        VehicleObject.transform.position = ToUnity(nextPose.Position);
        VehicleObject.transform.rotation = Quaternion.LookRotation(
            ToUnity(nextPose.Forward), ToUnity(nextPose.Up));
        if (AudioRuntime != null)
        {
            AudioRuntime.SetCurveCurvature(CurrentCurveCurvature);
            AudioRuntime.UpdateTrainState(
                (float)MotionState.SpeedMps, PowerNotch, BrakeNotch);
        }
        return true;
    }

    /// <summary>Forwards the driver's horn button state to the attached audio runtime.</summary>
    public void SetHornHeld(bool held)
    {
        if (AudioRuntime != null)
            AudioRuntime.SetHornHeld(held);
    }

    public void SetAudioPaused(bool paused)
    {
        if (AudioRuntime != null)
            AudioRuntime.SetPaused(paused);
    }

    /// <summary>
    /// Advances one performance-table section (Power or Brake) by one
    /// runtime step using authored values only: RequiredNotch /
    /// StepDelay / current limit from Params.csv or the plugin
    /// configuration file, then current limiting / jerk regulation /
    /// sentinel handling on the selected curve's force. The returned
    /// state is not committed by this helper; Step commits it only
    /// after the whole motion step succeeds.
    /// </summary>
    private bool AdvancePerformanceStep(
        string section,
        BveVehicleStepControlState state,
        int effectiveNotch,
        int handleNotchCount,
        bool isPower,
        bool emergencyBrake,
        double deltaTimeSeconds,
        out BveVehicleStepControlState nextState,
        out BveVehiclePerformanceSample sample,
        out double regulatedForcePerMotorcarN,
        out string diagnostic)
    {
        // Clone so current-ramp mutation cannot leak into the committed
        // state if a later part of Step rejects the motion.
        nextState = state == null
            ? new BveVehicleStepControlState()
            : state.Clone();
        sample = null;
        regulatedForcePerMotorcarN = 0.0;
        diagnostic = string.Empty;
        double loadRatio = LoadCompensatingEnabled
            ? LoadCompensationRatio : 0.0;
        double speedKph = MotionState.SpeedMps * 3.6;

        BveVehicleStepParameterTable parameters;
        bool hasParameters = VehiclePerformance.StepParameters.TryGetValue(
            section + ".Params", out parameters);
        BveVehiclePerformanceTable currentTable = null;
        BveVehiclePerformanceTable forceTable = null;
        BveVehiclePerformanceTable noLoadTable = null;
        VehiclePerformance.Tables.TryGetValue(
            section + ".Current", out currentTable);
        VehiclePerformance.Tables.TryGetValue(
            section + ".Force", out forceTable);
        VehiclePerformance.Tables.TryGetValue(
            section + ".NoLoadCurrent", out noLoadTable);
        bool dummySection = isPower
            ? VehiclePerformance.HasDummyPowerTable
            : VehiclePerformance.HasDummyBrakeTable;
        if (dummySection || forceTable == null || currentTable == null ||
            forceTable.CurveCount < 1 ||
            forceTable.CurveCount != currentTable.CurveCount)
        {
            // Plugin-only performance: zero force, no estimate. The
            // other section and the air brake still work as authored.
            nextState.LastRequestedNotch = effectiveNotch;
            nextState.HasRequestedNotch = true;
            return true;
        }
        if (nextState.CurveIndex >= forceTable.CurveCount)
            nextState.CurveIndex = forceTable.CurveCount - 1;

        BvePluginPerformanceConfig plugin = VehiclePerformance.PluginConfig;
        double currentLimitA = 0.0;
        if (hasParameters)
            currentLimitA = BveVehicleStepController.ResolveCurrentLimitA(
                parameters, nextState.CurveIndex, loadRatio);
        if (isPower && plugin != null && plugin.HasFwCh && hasParameters)
        {
            double requiredNotch;
            double fwLimit = BveVehicleStepController
                .TryGetStepParameterValue(parameters, "RequiredNotch_Up",
                    nextState.CurveIndex, out requiredNotch)
                ? plugin.FwCurrentLimitForInternalNotch(requiredNotch)
                : 0.0;
            if (fwLimit > 0.0)
                currentLimitA = currentLimitA > 0.0
                    ? Math.Min(currentLimitA, fwLimit) : fwLimit;
        }
        if (isPower && plugin != null &&
            plugin.HasAdjustCurrentLimiting && currentLimitA > 0.0 &&
            effectiveNotch > 0)
            currentLimitA *= plugin.AdjustCurrentLimitFactor(effectiveNotch);

        if (!isPower && effectiveNotch > 0 &&
            AirBrakeConfiguration != null)
        {
            // Electro-pneumatic blending current limit. The official
            // Vehicle Parameters specification defines the
            // AirSupplement / LockoutValve MaximumPressure as the
            // brake-cylinder pressure command at which the electric
            // brake (current-limit value) becomes maximum, so the
            // available current limit scales with the authored
            // pressure command below that pressure. Without this, a
            // brake table whose curves stage ahead of the pressure
            // command (8300 series force 25/50/75/100% against command
            // 30.6/44.4/58.3/72.2%) over-covered the command at mid
            // notches and the initial-fill pneumatic force was added
            // on top, reaching full-service deceleration at B4
            // (2026-12-28c real-device report). No coefficient is
            // invented: the scale is command / BlendMaximumPressure
            // from the Parameters file, and the maximum limit is the
            // authored CurrentLimitingValue, or, when the pack authors
            // none (0), the largest current in its own brake Current
            // table at this speed. An authored limit scales above the
            // authored no-load current, which is the current at zero
            // force in the table's own force-current relation.
            double blendScale = BveAirBrakeModel.BlendCurrentLimitScale(
                AirBrakeConfiguration, effectiveNotch, emergencyBrake);
            if (blendScale < 1.0)
            {
                if (currentLimitA > 0.0)
                {
                    double noLoadCurrentA = 0.0;
                    if (noLoadTable != null &&
                        noLoadTable.CurveCount > 0)
                    {
                        double sampled;
                        string sampleDiagnostic;
                        if (noLoadTable.TrySample(speedKph,
                                Math.Min(nextState.CurveIndex,
                                    noLoadTable.CurveCount - 1),
                                out sampled, out sampleDiagnostic) &&
                            sampled > 0.0)
                            noLoadCurrentA = sampled;
                    }
                    currentLimitA = currentLimitA > noLoadCurrentA
                        ? noLoadCurrentA +
                            (currentLimitA - noLoadCurrentA) * blendScale
                        : currentLimitA * blendScale;
                }
                else
                {
                    double maximumTableCurrentA = 0.0;
                    for (int curve = 0;
                         curve < currentTable.CurveCount; curve++)
                    {
                        double sampled;
                        string sampleDiagnostic;
                        if (currentTable.TrySample(speedKph, curve,
                                out sampled, out sampleDiagnostic) &&
                            sampled > maximumTableCurrentA)
                            maximumTableCurrentA = sampled;
                    }
                    if (maximumTableCurrentA > 0.0)
                        currentLimitA =
                            maximumTableCurrentA * blendScale;
                }
            }
        }

        int previousRequestedNotch = nextState.HasRequestedNotch
            ? nextState.LastRequestedNotch : 0;

        // Re-application (切り直し) handling. ResetTime, BreakerDelay_On
        // and CurrentReducingTime were previously unimplemented: cutting
        // the notch stepped the internal curve straight down and the next
        // application had to climb every step again, so 90% force
        // recovery after a 3 s coast at 80 km/h took 2.7 s (1000 series)
        // to over 10 s (6000 series). Real equipment keeps the step for
        // ResetTime, decays current over CurrentReducingTime, and delays
        // re-application by BreakerDelay_On.
        bool wasOn = nextState.HasRequestedNotch &&
            nextState.LastRequestedNotch > 0;
        bool isOn = effectiveNotch > 0;
        if (wasOn && !isOn)
        {
            nextState.CurveIndexAtCoastStart = nextState.CurveIndex;
            nextState.CoastTimeSeconds = 0.0;
            nextState.CoastStartCurrentA = nextState.HasAppliedCurrent
                ? nextState.AppliedCurrentA : 0.0;
            nextState.CoastStartForcePerMotorcarN =
                nextState.LastRegulatedForcePerMotorcarN;
        }
        if (!wasOn && isOn && nextState.HasRequestedNotch)
        {
            // BreakerDelay_On is read at the curve held when coasting
            // began: some packs author a long delay only on curve 1.
            double breakerDelay;
            if (isPower && hasParameters &&
                BveVehicleStepController.TryGetStepParameterValue(
                    parameters, "BreakerDelay_On",
                    nextState.CurveIndexAtCoastStart, out breakerDelay) &&
                breakerDelay > 0.0)
                nextState.BreakerDelayRemainingSeconds = breakerDelay;
            // Re-application recovers through the authored ResetTime /
            // BreakerDelay_On / CurrentReducingTime / StepDelay / Jerk
            // only; the previous 85% current floor and step jump are
            // removed.
        }
        nextState.LastRequestedNotch = effectiveNotch;
        nextState.HasRequestedNotch = true;

        if (!isOn)
        {
            nextState.CoastTimeSeconds += deltaTimeSeconds;
            double resetTime = StepParameterOrDefault(parameters,
                "ResetTime", nextState.CurveIndexAtCoastStart, 0.0);
            double reducingTime = StepParameterOrDefault(parameters,
                "CurrentReducingTime", nextState.CurveIndexAtCoastStart,
                0.0);
            // Hold the internal step until the authored ResetTime
            // exactly; packs authoring none (0) reset immediately.
            double freezeTime = resetTime;
            if (nextState.CoastTimeSeconds > freezeTime)
                nextState.CurveIndex = 0;
            else
                nextState.CurveIndex = nextState.CurveIndexAtCoastStart;
            nextState.PendingDirection = 0;
            nextState.PendingTimeSeconds = 0.0;

            // Current (and with it force) decays over
            // CurrentReducingTime instead of vanishing instantly.
            double decayFactor = reducingTime > 0.0
                ? Math.Max(0.0, 1.0 -
                    nextState.CoastTimeSeconds / reducingTime)
                : 0.0;
            regulatedForcePerMotorcarN =
                nextState.CoastStartForcePerMotorcarN * decayFactor;
            if (decayFactor > 0.0 &&
                nextState.CoastStartForcePerMotorcarN > 0.0)
            {
                if (!BveVehiclePerformanceEvaluator.TryEvaluate(
                        VehiclePerformance, section, speedKph,
                        nextState.CurveIndexAtCoastStart, loadRatio,
                        out sample, out diagnostic))
                {
                    sample = null;
                    diagnostic = string.Empty;
                }
                else
                {
                    sample.AppliedCurrentA =
                        nextState.CoastStartCurrentA * decayFactor;
                    sample.AppliedForceN = regulatedForcePerMotorcarN;
                }
            }
            if (decayFactor <= 0.0)
            {
                nextState.HasAppliedCurrent = false;
                nextState.AppliedCurrentA = 0.0;
                nextState.LastRegulatedForcePerMotorcarN = 0.0;
                regulatedForcePerMotorcarN = 0.0;
                sample = null;
            }
            else
            {
                nextState.AppliedCurrentA =
                    nextState.CoastStartCurrentA * decayFactor;
                nextState.HasAppliedCurrent = true;
                nextState.LastRegulatedForcePerMotorcarN =
                    regulatedForcePerMotorcarN;
            }
            return true;
        }

        nextState.CoastTimeSeconds = 0.0;

        if (nextState.BreakerDelayRemainingSeconds > 0.0)
        {
            // Breaker still open: no force yet, step held.
            nextState.BreakerDelayRemainingSeconds =
                Math.Max(0.0, nextState.BreakerDelayRemainingSeconds -
                    deltaTimeSeconds);
            regulatedForcePerMotorcarN = 0.0;
            nextState.LastRegulatedForcePerMotorcarN = 0.0;
            return true;
        }

        if (hasParameters)
        {
            var context = new BveVehicleStepAdvanceContext
            {
                CurrentLimitA = currentLimitA
            };
            if (isPower && plugin != null && plugin.HasFwCh &&
                effectiveNotch >= 1 && effectiveNotch <= 5)
            {
                context.InternalNotchCeiling =
                    plugin.FwInternalNotchCeilingByHandle[effectiveNotch];
                context.StepDelayOverrideSeconds =
                    plugin.FwStepDelaySeconds;
            }
            if (currentLimitA > 0.0)
            {
                BveVehiclePerformanceSample presentSample;
                if (!BveVehiclePerformanceEvaluator.TryEvaluate(
                        VehiclePerformance, section, speedKph,
                        nextState.CurveIndex, loadRatio,
                        out presentSample, out diagnostic))
                    return false;
                context.CurrentA = presentSample.AppliedCurrentA;
                context.HasCurrent = true;
                sample = presentSample;
            }
            BveVehicleStepControlState advanced;
            if (!BveVehicleStepController.TryAdvance(
                    parameters, nextState, effectiveNotch,
                    deltaTimeSeconds, context,
                    out advanced, out diagnostic))
                return false;
            if (sample != null &&
                advanced.CurveIndex != sample.CurveIndex)
                sample = null;
            nextState = advanced;
        }

        if (sample == null &&
            !BveVehiclePerformanceEvaluator.TryEvaluate(
                VehiclePerformance, section, speedKph,
                nextState.CurveIndex, loadRatio,
                out sample, out diagnostic))
            return false;

        // Authored current limits both gate stepping and limit force.
        // The sentinel force is replaced by the table force at the
        // authored limit (0 when no limit is authored, so a sentinel
        // curve then contributes nothing instead of running away).
        double sentinelForceAtLimitN =
            BveVehicleStepController.ForceAtCurrentA(
                forceTable, currentTable, speedKph, currentLimitA);

        regulatedForcePerMotorcarN =
            BveVehicleCurrentRegulator.RegulateForceN(
                sample, nextState, currentLimitA, sentinelForceAtLimitN,
                deltaTimeSeconds);
        nextState.LastRegulatedForcePerMotorcarN =
            regulatedForcePerMotorcarN;
        // Cab ammeter telemetry follows the jerk-regulated current, not
        // the raw table value.
        if (nextState.HasAppliedCurrent)
            sample.AppliedCurrentA = nextState.AppliedCurrentA;
        return true;
    }

    private static double StepParameterOrDefault(
        BveVehicleStepParameterTable parameters,
        string name,
        int curveIndex,
        double fallback)
    {
        double value;
        return BveVehicleStepController.TryGetStepParameterValue(
            parameters, name, curveIndex, out value) && value > 0.0
            ? value : fallback;
    }

    /// <summary>
    /// Consist-averaged gradient and curve resistance inputs. Samples the
    /// rail over the consist length (rear to front) so a grade or curve
    /// under only part of the train counts proportionally. Gradient is
    /// signed in the direction of travel; curvature is the mean absolute
    /// value, while the HUD radius uses the centre curvature.
    /// </summary>
    private void SampleGradientAndCurvature(
        double trackPosition,
        out double gradientRatio,
        out double curvaturePerMeter)
    {
        gradientRatio = 0.0;
        curvaturePerMeter = 0.0;
        if (RailGeometry == null || RailGeometry.Samples == null ||
            RailGeometry.Samples.Count < 2)
        {
            CurrentGradientPermille = 0.0;
            CurrentCurveRadiusM = 0.0;
            return;
        }
        double consistLength = ConsistLayout != null &&
            ConsistLayout.Cars != null && ConsistLayout.Cars.Count > 0
            ? ConsistLayout.CarLengthM * ConsistLayout.Cars.Count
            : 20.0 * Math.Max(1, MotionConfig.TotalCarCount);
        double half = consistLength * 0.5;
        int sampleCount = Math.Max(2,
            Math.Min(21, (int)Math.Ceiling(consistLength / 10.0) + 1));
        double gradientSum = 0.0;
        double curvatureSum = 0.0;
        for (int i = 0; i < sampleCount; i++)
        {
            double offset = -half + consistLength * i / (sampleCount - 1);
            double position = trackPosition + offset;
            BveRailSample a;
            BveRailSample b;
            if (!TryBracketSamples(position, out a, out b))
                continue;
            double span = b.TrackPosition - a.TrackPosition;
            double gradient = span > 1e-6
                ? (b.Position.Y - a.Position.Y) / span : 0.0;
            gradientSum += gradient;
            curvatureSum += Math.Abs(EstimateCurveCurvature(position));
        }
        gradientRatio = gradientSum / sampleCount *
            (LastTravelDirection < 0 ? -1.0 : 1.0);
        curvaturePerMeter = curvatureSum / sampleCount;
        if (!IsFinite(gradientRatio)) gradientRatio = 0.0;
        if (!IsFinite(curvaturePerMeter)) curvaturePerMeter = 0.0;
        CurrentGradientPermille = gradientRatio * 1000.0;
        double centreCurvature = EstimateCurveCurvature(trackPosition);
        CurrentCurveCurvature = centreCurvature;
        CurrentCurveRadiusM = Math.Abs(centreCurvature) > 1e-9
            ? 1.0 / Math.Abs(centreCurvature) : 0.0;
    }

    private bool TryBracketSamples(
        double trackPosition, out BveRailSample before, out BveRailSample after)
    {
        before = null;
        after = null;
        List<BveRailSample> samples = RailGeometry.Samples;
        if (samples.Count < 2)
            return false;
        if (trackPosition <= samples[0].TrackPosition)
        {
            before = samples[0];
            after = samples[1];
            return true;
        }
        int last = samples.Count - 1;
        if (trackPosition >= samples[last].TrackPosition)
        {
            before = samples[last - 1];
            after = samples[last];
            return true;
        }
        int low = 0;
        int high = last;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (samples[middle].TrackPosition < trackPosition)
                low = middle + 1;
            else
                high = middle;
        }
        after = samples[low];
        before = samples[Math.Max(0, low - 1)];
        return true;
    }

    private double EstimateLateralAcceleration(
        double trackPosition, double speedMps, int travelDirection)
    {
        double curvature = EstimateCurveCurvature(trackPosition);
        CurrentCurveCurvature = curvature;
        if (speedMps <= 0.0) return 0.0;
        double directionSign = travelDirection < 0 ? -1.0 : 1.0;
        double lateral = speedMps * speedMps * curvature * directionSign;
        if (double.IsNaN(lateral) || double.IsInfinity(lateral))
            return 0.0;
        return Math.Max(-12.0, Math.Min(12.0, lateral));
    }

    // Signed curvature [1/m] from the heading change between the
    // rail samples bracketing the train. The sampled tangents
    // already include curve transitions, so this rises smoothly
    // through a transition instead of stepping at Curve.Begin.
    private double EstimateCurveCurvature(double trackPosition)
    {
        if (RailGeometry == null || RailGeometry.Samples == null ||
            RailGeometry.Samples.Count < 3)
            return 0.0;

        int low = 0;
        int high = RailGeometry.Samples.Count - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (RailGeometry.Samples[middle].TrackPosition < trackPosition)
                low = middle + 1;
            else
                high = middle;
        }

        int center = low;
        if (center > 0 &&
            Math.Abs(RailGeometry.Samples[center - 1].TrackPosition - trackPosition) <
            Math.Abs(RailGeometry.Samples[center].TrackPosition - trackPosition))
            center--;
        int previous = Math.Max(0, center - 1);
        int next = Math.Min(RailGeometry.Samples.Count - 1, center + 1);
        if (previous == next) return 0.0;

        BveRailSample a = RailGeometry.Samples[previous];
        BveRailSample b = RailGeometry.Samples[next];
        double distance = b.TrackPosition - a.TrackPosition;
        if (distance <= 1e-6) return 0.0;

        BveRouteVector3 cross = BveRouteVector3.Cross(a.Tangent, b.Tangent);
        double dot = a.Tangent.X * b.Tangent.X +
            a.Tangent.Y * b.Tangent.Y + a.Tangent.Z * b.Tangent.Z;
        double signedAngle = Math.Atan2(cross.Y, dot);
        double curvature = signedAngle / distance;
        if (double.IsNaN(curvature) || double.IsInfinity(curvature))
            return 0.0;
        return curvature;
    }

    private bool ApplyPose()
    {
        BveVehiclePose pose;
        string diagnostic;
        if (!BveVehicleTrackPose.TryEvaluate(
            RailGeometry, RouteStartTrackPosition, 0.0, 1,
            out pose, out diagnostic))
            return false;

        CurrentPose = pose;
        VehicleObject.transform.position = ToUnity(pose.Position);
        VehicleObject.transform.rotation = Quaternion.LookRotation(
            ToUnity(pose.Forward), ToUnity(pose.Up));
        return true;
    }

    private static Vector3 ToUnity(BveRouteVector3 value)
    {
        return new Vector3((float)value.X, (float)value.Y, (float)value.Z);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
