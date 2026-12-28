using System;

/// <summary>
/// Deterministic vehicle-motion core. Every force fed into it comes
/// from the scenario source files (performance tables, air-brake
/// pressures, authored resistance factors, track gradient); this class
/// synthesizes no performance values of its own.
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
    // Mass and notch counts come from the vehicle Parameters file (or
    // the official BVE defaults when a key is absent). There are no
    // synthesized tractive-effort / brake-deceleration / nominal
    // acceleration defaults any more: without performance tables the
    // corresponding force is zero, per the 2026-12-28 instruction to
    // take every performance value from the scenario source files.
    public double MassKg;
    public int PowerNotchCount;
    public int BrakeNotchCount;
    /// <summary>
    /// Number of motor cars in the consist. BVE performance tables give
    /// tractive / electric-braking force per motor car, so the runtime
    /// multiplies table forces by this count against the whole-consist
    /// mass.
    /// </summary>
    public int MotorcarCount = 1;
    /// <summary>Total cars in the consist.</summary>
    public int TotalCarCount = 0;
    /// <summary>
    /// [Dynamics] RunningResistanceFactor values from the Parameters
    /// file, or null when the file does not author them. Vehicles
    /// without the key get zero running resistance; no Davis-style
    /// estimated coefficients are substituted.
    /// </summary>
    public double[] RunningResistanceFactors;
    /// <summary>
    /// [Dynamics] CurveResistanceFactor from the Parameters file.
    /// HasCurveResistanceFactor is false when unauthored, in which case
    /// curve resistance is zero (the old fixed 700/R estimate is gone).
    /// </summary>
    public bool HasCurveResistanceFactor;
    public double CurveResistanceFactor;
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
    /// Running resistance [N] from the authored
    /// RunningResistanceFactor coefficients only. The BVE core formula
    /// is not documented in the scenario files; the interpretation used
    /// here is R = a*v^2 + b*v + c with v in m/s and the coefficients
    /// in file order (for the Hankyu 1000 series 0.86, 40, 2950 this
    /// gives about 3.9 kN at 60 km/h and 4.7 kN at 100 km/h for the
    /// whole consist). This interpretation is reported as retained
    /// estimation in the performance-source audit; vehicles without
    /// the key get exactly zero.
    /// </summary>
    public static double RunningResistanceN(
        BveVehicleMotionConfig config, double speedMps)
    {
        if (config == null || !(speedMps > 1e-9) ||
            config.RunningResistanceFactors == null ||
            config.RunningResistanceFactors.Length == 0)
            return 0.0;
        double[] f = config.RunningResistanceFactors;
        double a = f.Length > 0 ? f[0] : 0.0;
        double b = f.Length > 1 ? f[1] : 0.0;
        double c = f.Length > 2 ? f[2] : 0.0;
        double resistance = a * speedMps * speedMps + b * speedMps + c;
        return resistance > 0.0 && IsFinite(resistance) ? resistance : 0.0;
    }

    /// <summary>
    /// Curve resistance acceleration [m/s^2] from the authored
    /// CurveResistanceFactor only, interpreted as the permille
    /// equivalent gradient factor/R (so a factor of 700 reproduces the
    /// classic 700/R value, but only when the vehicle file authors
    /// it). Zero when unauthored or at standstill.
    /// </summary>
    public static double CurveResistanceAccelerationMps2(
        BveVehicleMotionConfig config, double speedMps,
        double curvaturePerMeter)
    {
        if (config == null || !config.HasCurveResistanceFactor ||
            !(speedMps > 1e-9) || !IsFinite(curvaturePerMeter))
            return 0.0;
        return -GravityMps2 * config.CurveResistanceFactor *
            Math.Abs(curvaturePerMeter) / 1000.0;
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
            !IsFinite(config.CurveResistanceFactor) ||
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

        // The notch-only entry point carries no authored force data,
        // so it applies no traction or braking force at all; only
        // gradient and authored resistance act. Real driving always
        // goes through TryStepWithForces with table/air-brake forces.
        double traction = direction == 0 || !usePerformanceForces
            ? 0.0 : tractiveForceN;
        double braking = usePerformanceForces
            ? brakingForceN / config.MassKg : 0.0;
        double resistance = RunningResistanceN(config, state.SpeedMps);
        // Gradient resistance is g times the authored gradient. Curve
        // resistance exists only when the vehicle file authors a
        // CurveResistanceFactor, and only opposes motion.
        double gradientAcceleration = -GravityMps2 * gradientRatio;
        double curveAcceleration = CurveResistanceAccelerationMps2(
            config, state.SpeedMps, curvaturePerMeter);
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
