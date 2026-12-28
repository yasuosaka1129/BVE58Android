using System;

/// <summary>
/// Small deterministic vehicle-motion core for the Unity driving prototype.
/// This is a generic approximation, not the complete BVE vehicle physics model.
/// Forces are evaluated from normalized controller notch ratios.
/// </summary>
[Serializable]
public sealed class BveVehicleMotionState
{
    public double SpeedMps;
    public double TrackDistanceM;
}

[Serializable]
public sealed class BveVehicleMotionConfig
{
    public double MassKg = 30000.0;
    public double MaximumTractiveEffortN = 90000.0;
    public double MaximumBrakeDecelerationMps2 = 1.0;
    public double RollingResistanceN = 1200.0;
    public double AerodynamicDragNPerMpsSquared = 12.0;
    public int PowerNotchCount = 5;
    public int BrakeNotchCount = 8;
    /// <summary>
    /// Number of motor cars in the consist. BVE performance tables give
    /// tractive / electric-braking force per motor car, so the runtime
    /// multiplies table forces by this count against the whole-consist
    /// mass. Omitting the factor made acceleration collapse above
    /// ~30 km/h on device (2026-12-27 report).
    /// </summary>
    public int MotorcarCount = 1;
    /// <summary>
    /// Total cars in the consist, for the Davis-style running resistance.
    /// Zero derives an estimate from the consist mass.
    /// </summary>
    public int TotalCarCount = 0;
    /// <summary>
    /// Running resistance follows a Davis-style consist formula
    /// (mass-proportional rolling term plus per-car linear and quadratic
    /// terms) instead of the fixed RollingResistanceN /
    /// AerodynamicDragNPerMpsSquared pair, which under-resisted long
    /// consists and let table forces reach 130-140 km/h. Disable only
    /// for legacy configurations that set the fixed pair explicitly.
    /// </summary>
    public bool UseDavisResistance = true;
    /// <summary>
    /// Nominal starting acceleration [km/h/s] for the simplified fallback
    /// model used when no usable BVE performance table is loaded (for
    /// example the Hankyu 3300-series dummy plugin tables). The fallback
    /// synthesizes a force curve from this value and the consist mass
    /// instead of applying a fixed tractive effort at every speed, which
    /// gave roughly 1.17 km/h/s forever and unbounded speed. Zero or
    /// negative restores the legacy fixed-effort behaviour.
    /// </summary>
    public double NominalAccelerationKmhPerSecond = 2.6;
    /// <summary>
    /// Safety cap for the simplified fallback model. Zero/negative
    /// disables the cap for legacy configurations; performance-table
    /// forces are bounded by their own table taper instead.
    /// </summary>
    public double MaximumSpeedKph = 120.0;
}

/// <summary>
/// Integrates a bounded one-dimensional vehicle state. Direction is supplied
/// separately so reversing does not make speed negative.
/// </summary>
public static class BveVehicleMotionModel
{
    public const double GravityMps2 = 9.80665;

    public static bool TryStep(
        BveVehicleMotionConfig config,
        BveVehicleMotionState state,
        int powerNotch,
        int brakeNotch,
        int direction,
        double deltaTimeSeconds,
        out BveVehicleMotionState next,
        out string diagnostic)
    {
        return TryStep(config, state, powerNotch, brakeNotch, direction,
            deltaTimeSeconds, 0.0, 0.0, out next, out diagnostic);
    }

    /// <summary>
    /// Advances the simplified notch model with track gradient and curve
    /// resistance. <paramref name="gradientRatio"/> is rise/run signed in
    /// the direction of travel (+ = uphill); curvature is 1/radius [1/m]
    /// and only its magnitude matters.
    /// </summary>
    public static bool TryStep(
        BveVehicleMotionConfig config,
        BveVehicleMotionState state,
        int powerNotch,
        int brakeNotch,
        int direction,
        double deltaTimeSeconds,
        double gradientRatio,
        double curvaturePerMeter,
        out BveVehicleMotionState next,
        out string diagnostic)
    {
        return TryStepInternal(config, state, powerNotch, brakeNotch,
            direction, deltaTimeSeconds, false, 0.0, 0.0,
            gradientRatio, curvaturePerMeter, out next, out diagnostic);
    }

    /// <summary>
    /// Advances motion using force values sampled from the vehicle's BVE
    /// performance tables. Forces are in Newtons and must be non-negative.
    /// </summary>
    public static bool TryStepWithForces(
        BveVehicleMotionConfig config,
        BveVehicleMotionState state,
        double tractiveForceN,
        double brakingForceN,
        int direction,
        double deltaTimeSeconds,
        out BveVehicleMotionState next,
        out string diagnostic)
    {
        return TryStepWithForces(config, state, tractiveForceN,
            brakingForceN, direction, deltaTimeSeconds, 0.0, 0.0,
            out next, out diagnostic);
    }

    public static bool TryStepWithForces(
        BveVehicleMotionConfig config,
        BveVehicleMotionState state,
        double tractiveForceN,
        double brakingForceN,
        int direction,
        double deltaTimeSeconds,
        double gradientRatio,
        double curvaturePerMeter,
        out BveVehicleMotionState next,
        out string diagnostic)
    {
        return TryStepInternal(config, state, 0, 0, direction,
            deltaTimeSeconds, true, tractiveForceN, brakingForceN,
            gradientRatio, curvaturePerMeter, out next, out diagnostic);
    }

    /// <summary>
    /// Davis-style running resistance [N] for the consist: a
    /// mass-proportional rolling term plus per-car speed-linear and
    /// speed-quadratic terms. An 8-car 250 t consist sees roughly
    /// 17 kN at 100 km/h (about 0.25 km/h/s of coasting deceleration).
    /// </summary>
    public static double RunningResistanceN(
        BveVehicleMotionConfig config, double speedMps)
    {
        if (config == null || !(speedMps > 1e-9))
            return 0.0;
        if (!config.UseDavisResistance)
            return config.RollingResistanceN +
                config.AerodynamicDragNPerMpsSquared * speedMps * speedMps;
        int cars = config.TotalCarCount > 0
            ? config.TotalCarCount
            : Math.Max(1, (int)Math.Round(config.MassKg / 30000.0));
        double rolling = 0.0016 * config.MassKg * GravityMps2;
        double linear = 25.0 * cars * speedMps;
        double quadratic = 1.2 * cars * speedMps * speedMps;
        return rolling + linear + quadratic;
    }

    /// <summary>
    /// Synthesized fallback tractive force [N] for the whole consist:
    /// nominal starting acceleration scaled by notch, constant to
    /// 35 km/h, then power-limited (proportional to 1/speed) with a
    /// taper to zero at 130 km/h, so a typical consist reaches roughly
    /// 115 km/h against Davis resistance instead of accelerating without
    /// bound. Shared by the notch model and the air-brake-connected
    /// fallback branch, which previously skipped the speed taper.
    /// </summary>
    public static double FallbackTractiveForceN(
        BveVehicleMotionConfig config, double powerRatio, double speedKph)
    {
        if (config == null || powerRatio <= 0.0)
            return 0.0;
        double ratio = Math.Min(1.0, powerRatio);
        if (!(config.NominalAccelerationKmhPerSecond > 0.0))
            return config.MaximumTractiveEffortN * ratio;
        double notchFactor = 0.45 + 0.55 * ratio;
        double speedFactor = 1.0;
        if (speedKph > 35.0)
        {
            double taper = (130.0 - speedKph) / 35.0;
            taper = taper <= 0.0 ? 0.0 : (taper >= 1.0 ? 1.0 : taper);
            speedFactor = 35.0 / speedKph * taper;
        }
        return config.MassKg *
            (config.NominalAccelerationKmhPerSecond / 3.6) *
            notchFactor * speedFactor;
    }

    private static bool TryStepInternal(
        BveVehicleMotionConfig config,
        BveVehicleMotionState state,
        int powerNotch,
        int brakeNotch,
        int direction,
        double deltaTimeSeconds,
        bool usePerformanceForces,
        double tractiveForceN,
        double brakingForceN,
        double gradientRatio,
        double curvaturePerMeter,
        out BveVehicleMotionState next,
        out string diagnostic)
    {
        next = null;
        diagnostic = string.Empty;
        if (config == null || state == null)
        {
            diagnostic = "車両の設定または状態がありません。";
            return false;
        }
        if ((usePerformanceForces &&
                (!IsFinite(tractiveForceN) || tractiveForceN < 0.0 ||
                 !IsFinite(brakingForceN) || brakingForceN < 0.0)) ||
            !IsFinite(config.MassKg) || config.MassKg <= 0.0 ||
            !IsFinite(config.MaximumTractiveEffortN) || config.MaximumTractiveEffortN < 0.0 ||
            !IsFinite(config.MaximumBrakeDecelerationMps2) ||
                config.MaximumBrakeDecelerationMps2 < 0.0 ||
            !IsFinite(config.RollingResistanceN) || config.RollingResistanceN < 0.0 ||
            !IsFinite(config.AerodynamicDragNPerMpsSquared) ||
                config.AerodynamicDragNPerMpsSquared < 0.0 ||
            !IsFinite(config.NominalAccelerationKmhPerSecond) ||
            !IsFinite(config.MaximumSpeedKph) ||
            !IsFinite(gradientRatio) || !IsFinite(curvaturePerMeter) ||
            config.PowerNotchCount < 0 || config.BrakeNotchCount < 0)
        {
            diagnostic = "車両の質量・力・ノッチ設定が不正です。";
            return false;
        }
        if (!IsFinite(state.SpeedMps) || state.SpeedMps < 0.0 ||
            !IsFinite(state.TrackDistanceM) || state.TrackDistanceM < 0.0 ||
            !IsFinite(deltaTimeSeconds) || deltaTimeSeconds <= 0.0 ||
            deltaTimeSeconds > 1.0 ||
            (direction != -1 && direction != 0 && direction != 1))
        {
            diagnostic = "車両の速度・距離・時間・進行方向が不正です。";
            return false;
        }

        int power = Clamp(powerNotch, 0, config.PowerNotchCount);
        int brake = Clamp(brakeNotch, 0, config.BrakeNotchCount);
        double powerRatio = config.PowerNotchCount == 0 ? 0.0 :
            (double)power / config.PowerNotchCount;
        double brakeRatio = config.BrakeNotchCount == 0 ? 0.0 :
            (double)brake / config.BrakeNotchCount;

        double traction = direction == 0 ? 0.0 :
            (usePerformanceForces ? tractiveForceN :
                FallbackTractiveForceN(config, powerRatio,
                    state.SpeedMps * 3.6));
        double braking = usePerformanceForces
            ? brakingForceN / config.MassKg
            : config.MaximumBrakeDecelerationMps2 * brakeRatio;
        double resistance = RunningResistanceN(config, state.SpeedMps);
        // Gradient and curve resistance were missing entirely, so a
        // 30.3 permille Hankyu grade (worth about 1.07 km/h/s) had no
        // effect on acceleration. Curve resistance uses the standard
        // 700/R metre-equivalent gradient approximation and only opposes
        // motion, so it does not hold or start a stopped train.
        double gradientAcceleration = -GravityMps2 * gradientRatio;
        double curveAcceleration = state.SpeedMps <= 1e-9 ? 0.0 :
            -GravityMps2 * 0.7 * Math.Abs(curvaturePerMeter);
        double acceleration = traction / config.MassKg -
            braking - resistance / config.MassKg +
            gradientAcceleration + curveAcceleration;
        if (!IsFinite(acceleration))
        {
            diagnostic = "車両の加速度を計算できません。";
            return false;
        }

        if (state.SpeedMps <= 1e-9)
        {
            // At standstill the holding brake must win over the gradient:
            // a braked train on a grade stays put until traction exceeds
            // brake plus gradient. Without a brake, insufficient traction
            // on an uphill grade also stays put (this unsigned-speed model
            // cannot roll backwards); a downhill grade starts the train
            // rolling in the travel direction.
            double drivingAcceleration = traction / config.MassKg +
                gradientAcceleration;
            if (drivingAcceleration <= braking)
                acceleration = 0.0;
            else
                acceleration = drivingAcceleration - braking;
        }

        double newSpeed = Math.Max(0.0, state.SpeedMps + acceleration * deltaTimeSeconds);
        if (!usePerformanceForces && config.MaximumSpeedKph > 0.0)
        {
            // Hard cap as a backstop for large time steps; a state already
            // above the cap (e.g. after a configuration change) is left to
            // coast/brake down instead of snapping to the cap.
            double capMps = config.MaximumSpeedKph / 3.6;
            if (state.SpeedMps <= capMps && newSpeed > capMps)
                newSpeed = capMps;
        }
        // Trapezoidal integration reduces distance error during acceleration.
        double travelled = (state.SpeedMps + newSpeed) * 0.5 * deltaTimeSeconds;
        double newDistance = state.TrackDistanceM + travelled;
        if (!IsFinite(newSpeed) || !IsFinite(newDistance))
        {
            diagnostic = "車両の次状態が有限範囲を超えました。";
            return false;
        }

        next = new BveVehicleMotionState
        {
            SpeedMps = newSpeed,
            TrackDistanceM = newDistance
        };
        return true;
    }

    private static int Clamp(int value, int minimum, int maximum)
    {
        return value < minimum ? minimum : (value > maximum ? maximum : value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
