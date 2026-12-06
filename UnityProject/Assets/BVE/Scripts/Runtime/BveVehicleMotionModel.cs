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
}

/// <summary>
/// Integrates a bounded one-dimensional vehicle state. Direction is supplied
/// separately so reversing does not make speed negative.
/// </summary>
public static class BveVehicleMotionModel
{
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
        return TryStepInternal(config, state, powerNotch, brakeNotch,
            direction, deltaTimeSeconds, false, 0.0, 0.0, out next, out diagnostic);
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
        return TryStepInternal(config, state, 0, 0, direction,
            deltaTimeSeconds, true, tractiveForceN, brakingForceN,
            out next, out diagnostic);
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
                config.MaximumTractiveEffortN * powerRatio);
        double braking = usePerformanceForces
            ? brakingForceN / config.MassKg
            : config.MaximumBrakeDecelerationMps2 * brakeRatio;
        double resistance = state.SpeedMps <= 1e-9 ? 0.0 :
            config.RollingResistanceN +
            config.AerodynamicDragNPerMpsSquared * state.SpeedMps * state.SpeedMps;
        double acceleration = traction / config.MassKg -
            braking - resistance / config.MassKg;
        if (!IsFinite(acceleration))
        {
            diagnostic = "車両の加速度を計算できません。";
            return false;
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
