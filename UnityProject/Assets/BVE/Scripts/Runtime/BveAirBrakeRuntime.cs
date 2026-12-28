using System;

public enum BveAirBrakeType
{
    Ecb,
    Smee,
    Automatic
}

public enum BveAirBrakeBlendMode
{
    None,
    AirSupplement,
    LockoutValve
}

/// <summary>
/// Typed subset of Vehicle Parameters 2.01 used by the pressure simulation.
/// All pressure values are stored in pascals; Panel2 converts them to kPa.
/// </summary>
[Serializable]
public sealed class BveAirBrakeConfiguration
{
    public BveAirBrakeType Type;
    public int BrakeNotchCount = 8;
    public double MaximumPressurePa = 440000.0;
    public double[] PressureRates;
    public double SapBcRatio = 0.94;
    public double SapBcOffsetPa = 30000.0;
    public double BpInitialPressurePa = 490000.0;
    public double LeverDelaySeconds = 0.2;

    public double SapApplySpeed = 500.0;
    public double SapReleaseSpeed = 500.0;
    public double SapVolumeRatio = 20.0;

    public double ErApplySpeed = 500.0;
    public double ErReleaseSpeed = 500.0;
    public double ErRapidReleaseSpeed = 1000.0;
    public double ErVolumeRatio = 20.0;

    public double BpApplySpeed = 500.0;
    public double BpReleaseSpeed = 500.0;
    public double BpRapidReleaseSpeed = 1000.0;
    public double BpVolumeRatio = 20.0;

    // Runtime-only fault and protection tuning; these are not Vehicle
    // Parameters keys. Leaks default to zero unless a fault profile is enabled.
    public double BrakePipeLeakRatePaPerSecond;
    public double StraightAirPipeLeakRatePaPerSecond;
    public double MainReservoirLeakRatePaPerSecond;
    public double EmergencyValveTriggerRatePaPerSecond = 1500000.0;
    public double EmergencyValveMinimumDropPa = 70000.0;
    public double EmergencyValveResetPressureRatio = 0.98;
    public double EmergencyValveResetDelaySeconds = 2.0;

    public double BcApplySpeed = 500.0;
    public double BcReleaseSpeed = 500.0;
    public double BcVolumeRatio = 20.0;
    public double BcApplyStartPa = 20000.0;
    public double BcApplyStopPa;
    public double BcReleaseStartPa = 20000.0;
    public double BcReleaseStopPa;

    public double CompressorLowerPressurePa = 700000.0;
    public double CompressorUpperPressurePa = 800000.0;
    public double CompressorCompressionSpeedPaPerSecond = 5000.0;

    public BveAirBrakeBlendMode BlendMode;
    public double BlendMaximumPressurePa = 440000.0;
    public double BlendInitialPressurePa = 40000.0;
    public double RegenerationLimitKph = 5.0;
    public double AirSupplementShoeFriction = 0.18;

    public double BrakePistonAreaM2 = 0.4;
    public double BrakeShoeFrictionA = 0.26;
    public double BrakeShoeFrictionB = 0.01;
    public double BrakeShoeFrictionC = 0.025;

    public bool HasStraightAirPipe
    {
        get { return Type == BveAirBrakeType.Smee; }
    }

    public bool HasBrakePipe
    {
        get { return Type == BveAirBrakeType.Smee || Type == BveAirBrakeType.Automatic; }
    }

    public bool HasEquilibriumReservoir
    {
        get { return Type == BveAirBrakeType.Automatic; }
    }

    public bool IsValid(out string diagnostic)
    {
        diagnostic = string.Empty;
        if (!Enum.IsDefined(typeof(BveAirBrakeType), Type) ||
            !Enum.IsDefined(typeof(BveAirBrakeBlendMode), BlendMode) ||
            BrakeNotchCount < 1 || BrakeNotchCount > 64 ||
            !IsFinite(MaximumPressurePa) || MaximumPressurePa <= 0.0 ||
            MaximumPressurePa > 2000000.0 ||
            !IsFinite(BpInitialPressurePa) || BpInitialPressurePa <= 0.0 ||
            BpInitialPressurePa > 2000000.0 ||
            !IsFinite(LeverDelaySeconds) || LeverDelaySeconds < 0.0 ||
            LeverDelaySeconds > 30.0 ||
            !IsFinite(SapBcRatio) || SapBcRatio < 0.0 || SapBcRatio > 5.0 ||
            !IsFinite(SapBcOffsetPa) || SapBcOffsetPa < 0.0 ||
            SapBcOffsetPa > 2000000.0)
        {
            diagnostic = "制動方式、最大圧力、圧力比またはハンドル遅延が不正です。";
            return false;
        }

        if (!ValidValve(SapApplySpeed, SapReleaseSpeed, SapVolumeRatio) ||
            !ValidValve(ErApplySpeed, ErReleaseSpeed, ErVolumeRatio) ||
            !ValidValve(BpApplySpeed, BpReleaseSpeed, BpVolumeRatio) ||
            !ValidValve(BcApplySpeed, BcReleaseSpeed, BcVolumeRatio) ||
            !IsFinite(ErRapidReleaseSpeed) || ErRapidReleaseSpeed < 0.0 ||
            !IsFinite(BpRapidReleaseSpeed) || BpRapidReleaseSpeed < 0.0 ||
            !IsFinite(BcApplyStartPa) || BcApplyStartPa < 0.0 ||
            !IsFinite(BcApplyStopPa) || BcApplyStopPa < 0.0 ||
            !IsFinite(BcReleaseStartPa) || BcReleaseStartPa < 0.0 ||
            !IsFinite(BcReleaseStopPa) || BcReleaseStopPa < 0.0 ||
            BcApplyStopPa > BcApplyStartPa ||
            BcReleaseStopPa > BcReleaseStartPa)
        {
            diagnostic = "制動弁の速度、容積比または作動しきい値が不正です。";
            return false;
        }

        if (!IsFinite(CompressorLowerPressurePa) ||
            !IsFinite(CompressorUpperPressurePa) ||
            !IsFinite(CompressorCompressionSpeedPaPerSecond) ||
            CompressorLowerPressurePa < 0.0 ||
            CompressorUpperPressurePa <= CompressorLowerPressurePa ||
            CompressorUpperPressurePa > 2000000.0 ||
            CompressorCompressionSpeedPaPerSecond <= 0.0 ||
            CompressorCompressionSpeedPaPerSecond > 1000000.0)
        {
            diagnostic = "空気圧縮機の圧力しきい値または圧縮速度が不正です。";
            return false;
        }

        if (!IsFinite(BrakePistonAreaM2) || BrakePistonAreaM2 <= 0.0 ||
            BrakePistonAreaM2 > 10.0 ||
            !IsFinite(BrakeShoeFrictionA) || BrakeShoeFrictionA < 0.0 ||
            !IsFinite(BrakeShoeFrictionB) || BrakeShoeFrictionB < 0.0 ||
            !IsFinite(BrakeShoeFrictionC) || BrakeShoeFrictionC < 0.0 ||
            !IsFinite(BlendMaximumPressurePa) || BlendMaximumPressurePa < 0.0 ||
            !IsFinite(BlendInitialPressurePa) || BlendInitialPressurePa < 0.0 ||
            !IsFinite(RegenerationLimitKph) || RegenerationLimitKph < 0.0 ||
            !IsFinite(AirSupplementShoeFriction) || AirSupplementShoeFriction < 0.0 ||
            (BlendMode == BveAirBrakeBlendMode.AirSupplement &&
             AirSupplementShoeFriction <= 0.0) ||
            (BlendMode != BveAirBrakeBlendMode.None &&
             BlendMaximumPressurePa <= 0.0) ||
            BlendInitialPressurePa > MaximumPressurePa)
        {
            diagnostic = "基本制動装置または電空協調の設定値が不正です。";
            return false;
        }

        if (!IsFinite(BrakePipeLeakRatePaPerSecond) ||
            BrakePipeLeakRatePaPerSecond < 0.0 ||
            BrakePipeLeakRatePaPerSecond > 1000000.0 ||
            !IsFinite(StraightAirPipeLeakRatePaPerSecond) ||
            StraightAirPipeLeakRatePaPerSecond < 0.0 ||
            StraightAirPipeLeakRatePaPerSecond > 1000000.0 ||
            !IsFinite(MainReservoirLeakRatePaPerSecond) ||
            MainReservoirLeakRatePaPerSecond < 0.0 ||
            MainReservoirLeakRatePaPerSecond > 1000000.0 ||
            !IsFinite(EmergencyValveTriggerRatePaPerSecond) ||
            EmergencyValveTriggerRatePaPerSecond <= 0.0 ||
            EmergencyValveTriggerRatePaPerSecond > 100000000.0 ||
            !IsFinite(EmergencyValveMinimumDropPa) ||
            EmergencyValveMinimumDropPa < 0.0 ||
            EmergencyValveMinimumDropPa > BpInitialPressurePa ||
            !IsFinite(EmergencyValveResetPressureRatio) ||
            EmergencyValveResetPressureRatio < 0.5 ||
            EmergencyValveResetPressureRatio > 1.0 ||
            !IsFinite(EmergencyValveResetDelaySeconds) ||
            EmergencyValveResetDelaySeconds < 0.0 ||
            EmergencyValveResetDelaySeconds > 60.0)
        {
            diagnostic = "空気漏れまたは非常弁の保護設定が不正です。";
            return false;
        }

        if (PressureRates != null)
        {
            if (PressureRates.Length > 66)
            {
                diagnostic = "PressureRates の要素数が上限を超えています。";
                return false;
            }
            for (int i = 0; i < PressureRates.Length; i++)
            {
                if (!IsFinite(PressureRates[i]) ||
                    PressureRates[i] < 0.0 || PressureRates[i] > 3.0)
                {
                    diagnostic = "PressureRates に範囲外の値があります。";
                    return false;
                }
            }
        }
        return true;
    }

    private static bool ValidValve(double apply, double release, double volumeRatio)
    {
        return IsFinite(apply) && apply >= 0.0 && apply <= 1000000.0 &&
            IsFinite(release) && release >= 0.0 && release <= 1000000.0 &&
            IsFinite(volumeRatio) && volumeRatio > 0.0 && volumeRatio <= 100000.0;
    }

    internal static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// One driver's-cab pneumatic circuit. Values are absolute pressure in Pa.
/// The object is immutable-by-convention during evaluation: TryStep returns
/// a candidate state, and the vehicle controller commits it only after the
/// corresponding rail pose and motion step have succeeded.
/// </summary>
[Serializable]
public sealed class BveAirBrakePressureState
{
    public double MainReservoirPressurePa;
    public double BrakePipePressurePa;
    public double EquilibriumReservoirPressurePa;
    public double StraightAirPipePressurePa;
    public double BrakeCylinderPressurePa;

    // Per-car reservoirs and distributor state are used by automatic (Cl)
    // braking. They are intentionally independent for every consist car.
    public double AuxiliaryReservoirPressurePa;
    public double EmergencyReservoirPressurePa;
    public double DistributorReferenceBrakePipePressurePa;
    public double DistributorBrakeDemandPressurePa;
    public bool DistributorApplying;
    public bool DistributorReleasing;
    public bool DistributorEmergencyActive;
    public bool EmergencyValveLatched;
    public double EmergencyValveResetElapsedSeconds;

    public bool CompressorRunning;

    public int RequestedBrakeNotch;
    public int AppliedBrakeNotch;
    public double LeverDelayElapsedSeconds;
    public bool BrakeCylinderApplying;
    public bool BrakeCylinderReleasing;
}

public sealed class BveAirBrakeStepResult
{
    public int CarIndex = -1;
    public double BrakeCylinderPressurePa;
    public double BrakePistonAreaM2;
    public double ShoeFrictionCoefficient;
    public double PerCarPneumaticBrakeForceN;
    public double PneumaticBrakeForceN;
    public double ElectricBrakeForceN;
    public double EffectiveInertialMassKg;
    // BrakeDecelerationMps2 remains pneumatic-only for compatibility.
    public double BrakeDecelerationMps2;
    public double TotalBrakeDecelerationMps2;
    public int AppliedBrakeNotch;
    public bool CompressorRunning;
}

/// <summary>
/// Deterministic pressure model for the BVE 5.8 Ecb, Smee and Cl brake
/// families. Valve ApplySpeed / ReleaseSpeed values are integrated in square
/// root pressure space (Pa^1/2/s), while compressor speed is Pa/s.
/// </summary>
public static class BveAirBrakeModel
{
    public static BveAirBrakePressureState CreateInitialState(
        BveAirBrakeConfiguration config)
    {
        if (config == null) return null;
        return new BveAirBrakePressureState
        {
            MainReservoirPressurePa = config.CompressorUpperPressurePa,
            BrakePipePressurePa = config.HasBrakePipe
                ? config.BpInitialPressurePa : 0.0,
            EquilibriumReservoirPressurePa = config.HasEquilibriumReservoir
                ? config.BpInitialPressurePa : 0.0,
            StraightAirPipePressurePa = 0.0,
            BrakeCylinderPressurePa = 0.0,
            AuxiliaryReservoirPressurePa = config.HasBrakePipe
                ? config.BpInitialPressurePa : 0.0,
            EmergencyReservoirPressurePa = config.HasBrakePipe
                ? config.BpInitialPressurePa : 0.0,
            DistributorReferenceBrakePipePressurePa = config.HasBrakePipe
                ? config.BpInitialPressurePa : 0.0,
            DistributorBrakeDemandPressurePa = 0.0,
            DistributorApplying = false,
            DistributorReleasing = false,
            DistributorEmergencyActive = false,
            EmergencyValveLatched = false,
            EmergencyValveResetElapsedSeconds = 0.0,
            CompressorRunning = false,
            RequestedBrakeNotch = 0,
            AppliedBrakeNotch = 0,
            LeverDelayElapsedSeconds = 0.0
        };
    }

    public static bool TryStep(
        BveAirBrakeConfiguration config,
        BveAirBrakePressureState current,
        int requestedBrakeNotch,
        bool emergency,
        double electricBrakeForceN,
        double speedKph,
        int carCount,
        double deltaTimeSeconds,
        out BveAirBrakePressureState next,
        out BveAirBrakeStepResult result,
        out string diagnostic)
    {
        return TryStepInternal(
            config, current, requestedBrakeNotch, emergency,
            electricBrakeForceN, speedKph, carCount, deltaTimeSeconds,
            false, 0.0, out next, out result, out diagnostic);
    }

    /// <summary>
    /// Advances one car using a brake-pipe pressure wave delivered from the
    /// preceding car. The pressure is a moving target, not an instantaneous
    /// assignment, so local valve speed and pipe leakage are still applied.
    /// </summary>
    public static bool TryStepWithBrakePipePressure(
        BveAirBrakeConfiguration config,
        BveAirBrakePressureState current,
        int requestedBrakeNotch,
        bool emergency,
        double electricBrakeForceN,
        double speedKph,
        int carCount,
        double deltaTimeSeconds,
        double deliveredBrakePipePressurePa,
        out BveAirBrakePressureState next,
        out BveAirBrakeStepResult result,
        out string diagnostic)
    {
        if (!BveAirBrakeConfiguration.IsFinite(deliveredBrakePipePressurePa) ||
            deliveredBrakePipePressurePa < 0.0 ||
            deliveredBrakePipePressurePa > 5000000.0)
        {
            next = null;
            result = null;
            diagnostic = "伝播してきたブレーキ管圧力が不正です。";
            return false;
        }
        return TryStepInternal(
            config, current, requestedBrakeNotch, emergency,
            electricBrakeForceN, speedKph, carCount, deltaTimeSeconds,
            true, deliveredBrakePipePressurePa,
            out next, out result, out diagnostic);
    }

    private static bool TryStepInternal(
        BveAirBrakeConfiguration config,
        BveAirBrakePressureState current,
        int requestedBrakeNotch,
        bool emergency,
        double electricBrakeForceN,
        double speedKph,
        int carCount,
        double deltaTimeSeconds,
        bool hasDeliveredBrakePipePressure,
        double deliveredBrakePipePressurePa,
        out BveAirBrakePressureState next,
        out BveAirBrakeStepResult result,
        out string diagnostic)
    {
        next = null;
        result = null;
        diagnostic = string.Empty;
        if (config == null || current == null ||
            !config.IsValid(out diagnostic))
        {
            if (string.IsNullOrEmpty(diagnostic))
                diagnostic = "空気ブレーキ設定または圧力状態がありません。";
            return false;
        }
        if (!IsFiniteState(current) ||
            !BveAirBrakeConfiguration.IsFinite(electricBrakeForceN) ||
            electricBrakeForceN < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(speedKph) ||
            speedKph < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(deltaTimeSeconds) ||
            deltaTimeSeconds <= 0.0 || deltaTimeSeconds > 1.0 ||
            carCount < 1 || carCount > 100)
        {
            diagnostic = "空気ブレーキへの入力値または圧力状態が不正です。";
            return false;
        }

        next = Copy(current);
        requestedBrakeNotch = Clamp(requestedBrakeNotch, 0, config.BrakeNotchCount);
        next.RequestedBrakeNotch = requestedBrakeNotch;
        double dt = deltaTimeSeconds;

        if (emergency)
        {
            next.AppliedBrakeNotch = config.BrakeNotchCount;
            next.LeverDelayElapsedSeconds = config.LeverDelaySeconds;
        }
        else
        {
            if (requestedBrakeNotch != current.RequestedBrakeNotch)
                next.LeverDelayElapsedSeconds = Math.Min(
                    config.LeverDelaySeconds, dt);
            else
                next.LeverDelayElapsedSeconds = Math.Min(
                    config.LeverDelaySeconds,
                    current.LeverDelayElapsedSeconds + dt);

            if (config.LeverDelaySeconds <= 0.0 ||
                next.LeverDelayElapsedSeconds >= config.LeverDelaySeconds)
                next.AppliedBrakeNotch = requestedBrakeNotch;
        }

        double rate = emergency ? GetEmergencyRate(config) :
            GetNotchRate(config, next.AppliedBrakeNotch);
        double maximumCommandPressure = config.MaximumPressurePa * rate;
        double targetBcPressure = 0.0;
        double targetSapPressure = 0.0;
        double targetErPressure = 0.0;
        double targetBpPressure = config.HasBrakePipe
            ? config.BpInitialPressurePa : 0.0;

        if (config.Type == BveAirBrakeType.Ecb)
        {
            // Ecb is electrically commanded pneumatic braking: the handle
            // commands brake-cylinder pressure directly.
            targetBcPressure = maximumCommandPressure;
        }
        else if (config.Type == BveAirBrakeType.Smee)
        {
            // Smee is an electrically commanded straight-air system. The
            // straight-air pipe is the pressure command for the cylinder.
            targetSapPressure = maximumCommandPressure;
            // The cylinder follows the measured SAP pressure after the pipe
            // regulator has moved it, not the driver's notched target.
        }
        else
        {
            // Cl is automatic air braking. The handle changes the equalizing
            // reservoir target; the brake pipe follows it, and the cylinder
            // responds to the pressure reduction in that pipe.
            targetErPressure = Math.Max(0.0,
                config.BpInitialPressurePa - maximumCommandPressure);
            targetBpPressure = targetErPressure;
        }

        double reservoirConsumption = 0.0;
        if (config.HasEquilibriumReservoir)
        {
            double old = next.EquilibriumReservoirPressurePa;
            next.EquilibriumReservoirPressurePa = MovePressure(
                old, targetErPressure, config.ErApplySpeed,
                emergency ? config.ErRapidReleaseSpeed : config.ErReleaseSpeed,
                dt, next.MainReservoirPressurePa);
            if (next.EquilibriumReservoirPressurePa > old)
                reservoirConsumption +=
                    (next.EquilibriumReservoirPressurePa - old) /
                    config.ErVolumeRatio;
        }

        if (config.HasBrakePipe)
        {
            double old = next.BrakePipePressurePa;
            if (hasDeliveredBrakePipePressure)
            {
                double requestedDrop = Math.Max(
                    0.0, old - deliveredBrakePipePressurePa);
                bool rapidWave = emergency ||
                    current.EmergencyValveLatched ||
                    (requestedDrop >= config.EmergencyValveMinimumDropPa &&
                     requestedDrop / dt >=
                        config.EmergencyValveTriggerRatePaPerSecond);
                next.BrakePipePressurePa = MovePressure(
                    old, deliveredBrakePipePressurePa,
                    config.BpApplySpeed,
                    rapidWave ? config.BpRapidReleaseSpeed : config.BpReleaseSpeed,
                    dt, next.MainReservoirPressurePa);
            }
            else
            {
                next.BrakePipePressurePa = MovePressure(
                    old, targetBpPressure, config.BpApplySpeed,
                    emergency ? config.BpRapidReleaseSpeed : config.BpReleaseSpeed,
                    dt, next.MainReservoirPressurePa);
                if (next.BrakePipePressurePa > old)
                    reservoirConsumption +=
                        (next.BrakePipePressurePa - old) / config.BpVolumeRatio;
            }
            next.BrakePipePressurePa = Math.Max(0.0,
                next.BrakePipePressurePa -
                    config.BrakePipeLeakRatePaPerSecond * dt);
        }

        if (config.HasStraightAirPipe)
        {
            double old = next.StraightAirPipePressurePa;
            next.StraightAirPipePressurePa = MovePressure(
                old, targetSapPressure, config.SapApplySpeed,
                config.SapReleaseSpeed, dt, next.MainReservoirPressurePa);
            next.StraightAirPipePressurePa = Math.Max(0.0,
                next.StraightAirPipePressurePa -
                    config.StraightAirPipeLeakRatePaPerSecond * dt);
            if (next.StraightAirPipePressurePa > old)
                reservoirConsumption +=
                    (next.StraightAirPipePressurePa - old) /
                    config.SapVolumeRatio;
        }

        if (config.Type == BveAirBrakeType.Smee)
        {
            targetBcPressure = Math.Max(0.0,
                (next.StraightAirPipePressurePa - config.SapBcOffsetPa) *
                    config.SapBcRatio);
        }
        else if (config.Type == BveAirBrakeType.Automatic)
        {
            // Each car's distributor compares its local brake-pipe pressure
            // with the charged reference pressure. Service braking draws air
            // from that car's auxiliary reservoir; emergency braking uses its
            // separate emergency reservoir.
            double bpReduction = Math.Max(0.0,
                next.DistributorReferenceBrakePipePressurePa -
                next.BrakePipePressurePa);
            double measuredBpDrop = Math.Max(0.0,
                current.BrakePipePressurePa - next.BrakePipePressurePa);
            if (emergency ||
                (measuredBpDrop >= config.EmergencyValveMinimumDropPa &&
                 measuredBpDrop / dt >=
                    config.EmergencyValveTriggerRatePaPerSecond))
            {
                next.EmergencyValveLatched = true;
                next.EmergencyValveResetElapsedSeconds = 0.0;
            }
            else if (next.BrakePipePressurePa >=
                config.BpInitialPressurePa *
                    config.EmergencyValveResetPressureRatio)
            {
                next.EmergencyValveResetElapsedSeconds += dt;
                if (next.EmergencyValveResetElapsedSeconds >=
                    config.EmergencyValveResetDelaySeconds)
                {
                    next.EmergencyValveLatched = false;
                    next.EmergencyValveResetElapsedSeconds = 0.0;
                }
            }
            else
            {
                next.EmergencyValveResetElapsedSeconds = 0.0;
            }

            bool localEmergency = emergency || next.EmergencyValveLatched;
            next.DistributorBrakeDemandPressurePa = Math.Min(
                config.MaximumPressurePa, bpReduction);
            next.DistributorEmergencyActive = localEmergency;
            targetBcPressure = localEmergency
                ? config.MaximumPressurePa
                : next.DistributorBrakeDemandPressurePa;

            double distributorDifference = targetBcPressure -
                next.BrakeCylinderPressurePa;
            if (distributorDifference > config.BcApplyStartPa)
            {
                next.DistributorApplying = true;
                next.DistributorReleasing = false;
            }
            if (distributorDifference <= config.BcApplyStopPa)
                next.DistributorApplying = false;
            if (-distributorDifference > config.BcReleaseStartPa)
            {
                next.DistributorReleasing = true;
                next.DistributorApplying = false;
            }
            if (-distributorDifference <= config.BcReleaseStopPa)
                next.DistributorReleasing = false;

            // The auxiliary reservoir is a one-way charge from the brake
            // pipe. It must not discharge back into a depleted brake pipe.
            // During release, recovered BP pressure replenishes each car's
            // auxiliary and emergency reservoirs independently.
            double auxiliaryBeforeCharge =
                next.AuxiliaryReservoirPressurePa;
            if (next.BrakePipePressurePa >
                next.AuxiliaryReservoirPressurePa)
            {
                next.AuxiliaryReservoirPressurePa = MovePressure(
                    next.AuxiliaryReservoirPressurePa,
                    next.BrakePipePressurePa,
                    config.BpApplySpeed, config.BpReleaseSpeed,
                    dt, next.BrakePipePressurePa);
            }
            double auxiliaryCharge = Math.Max(0.0,
                next.AuxiliaryReservoirPressurePa - auxiliaryBeforeCharge);
            if (auxiliaryCharge > 0.0)
            {
                next.BrakePipePressurePa = Math.Max(0.0,
                    next.BrakePipePressurePa -
                    auxiliaryCharge / config.BpVolumeRatio);
            }

            double emergencyBeforeCharge =
                next.EmergencyReservoirPressurePa;
            if (next.BrakePipePressurePa >
                next.EmergencyReservoirPressurePa)
            {
                next.EmergencyReservoirPressurePa = MovePressure(
                    next.EmergencyReservoirPressurePa,
                    next.BrakePipePressurePa,
                    config.BpApplySpeed, config.BpReleaseSpeed,
                    dt, next.BrakePipePressurePa);
            }
            double emergencyCharge = Math.Max(0.0,
                next.EmergencyReservoirPressurePa - emergencyBeforeCharge);
            if (emergencyCharge > 0.0)
            {
                next.BrakePipePressurePa = Math.Max(0.0,
                    next.BrakePipePressurePa -
                    emergencyCharge / config.BpVolumeRatio);
            }
        }

        if (config.BlendMode == BveAirBrakeBlendMode.AirSupplement &&
            targetBcPressure > 0.0 &&
            electricBrakeForceN > 1.0 &&
            speedKph >= config.RegenerationLimitKph)
        {
            // The AirSupplement ShoeFriction coefficient is the value BVE
            // uses to convert the measured electric-brake force into an
            // equivalent cylinder-pressure contribution. The conversion
            // is consist-wide: electricBrakeForceN is the whole-consist
            // electric force (the consist runtime passes each car its
            // equal share with carCount = 1), so dividing by
            // piston area x shoe friction x carCount gives the pressure
            // whose pneumatic force on every car equals the electric
            // force. Converting the per-motorcar force instead removed
            // roughly cars/motorcars times too much pneumatic force as
            // the notch rose, which made total braking non-monotonic
            // (9300 series B3 weaker than B2, 2026-12-28 report). The
            // ordinary speed-dependent shoe-friction curve remains for
            // actual wheel braking force below.
            double blendArea = config.BrakePistonAreaM2 *
                config.AirSupplementShoeFriction * carCount;
            if (blendArea > 1e-9)
            {
                double electricEquivalentPressure = Math.Min(
                    config.BlendMaximumPressurePa,
                    electricBrakeForceN / blendArea);
                targetBcPressure = Math.Max(
                    config.BlendInitialPressurePa,
                    targetBcPressure - electricEquivalentPressure);
            }
        }
        else if (config.BlendMode == BveAirBrakeBlendMode.LockoutValve &&
            electricBrakeForceN > 1.0 && speedKph >= config.RegenerationLimitKph)
        {
            // The lockout valve holds the initial fill pressure while the
            // electric brake covers the pressure demand up to MaximumPressure.
            // Any demand above that threshold becomes delayed pneumatic fill.
            // When the electric brake is weaker than the demand (low
            // notch on a chopper table, fading regeneration), the delayed
            // fill also covers the shortfall: without it B2 on the
            // 5300 series braked weaker than B1, where no electric
            // brake meant full pneumatic pressure for the notch.
            double lockoutShoeFriction = CalculateShoeFriction(speedKph,
                config.BrakeShoeFrictionA, config.BrakeShoeFrictionB,
                config.BrakeShoeFrictionC);
            double blendArea = config.BrakePistonAreaM2 *
                lockoutShoeFriction * carCount;
            double electricEquivalentPressure = blendArea > 1e-9
                ? electricBrakeForceN / blendArea : 0.0;
            double delayedFill = Math.Max(
                Math.Max(0.0,
                    targetBcPressure - config.BlendMaximumPressurePa),
                targetBcPressure - electricEquivalentPressure);
            // Never fill beyond the notch's own pressure demand (the
            // initial fill alone may exceed a low notch's demand).
            targetBcPressure = Math.Min(
                Math.Max(config.BlendInitialPressurePa, targetBcPressure),
                config.BlendInitialPressurePa + delayedFill);
        }

        // MaximumPressure is the full-service command (empty car), not a
        // ceiling: an authored emergency PressureRate above 1 commands
        // more than MaximumPressure, and Smee cylinder pressure follows
        // (SAP - SapBcOffset) x SapBcRatio, which may also exceed it.
        // Capping the target at MaximumPressure made emergency braking
        // pneumatic-only equal to full service. The supply-pressure
        // limit in MovePressure below remains the physical ceiling.
        double targetBcCeilingPa = config.Type == BveAirBrakeType.Ecb
            ? Math.Max(config.MaximumPressurePa, maximumCommandPressure)
            : double.MaxValue;
        targetBcPressure = Math.Max(0.0, Math.Min(
            targetBcCeilingPa, targetBcPressure));
        double bcDifference = targetBcPressure -
            next.BrakeCylinderPressurePa;
        if (bcDifference > config.BcApplyStartPa)
        {
            next.BrakeCylinderApplying = true;
            next.BrakeCylinderReleasing = false;
        }
        if (bcDifference <= config.BcApplyStopPa)
            next.BrakeCylinderApplying = false;
        if (-bcDifference > config.BcReleaseStartPa)
        {
            next.BrakeCylinderReleasing = true;
            next.BrakeCylinderApplying = false;
        }
        if (-bcDifference <= config.BcReleaseStopPa)
            next.BrakeCylinderReleasing = false;

        double oldBc = next.BrakeCylinderPressurePa;
        double brakeCylinderSupplyPressurePa = next.MainReservoirPressurePa;
        bool useEmergencyReservoir = emergency ||
            (config.Type == BveAirBrakeType.Automatic &&
             next.EmergencyValveLatched);
        if (config.Type == BveAirBrakeType.Smee)
            brakeCylinderSupplyPressurePa =
                next.StraightAirPipePressurePa;
        else if (config.Type == BveAirBrakeType.Automatic)
            brakeCylinderSupplyPressurePa = useEmergencyReservoir
                ? next.EmergencyReservoirPressurePa
                : next.AuxiliaryReservoirPressurePa;

        if (next.BrakeCylinderApplying)
        {
            next.BrakeCylinderPressurePa = MovePressure(
                oldBc, targetBcPressure, config.BcApplySpeed,
                config.BcReleaseSpeed, dt, brakeCylinderSupplyPressurePa);
        }
        else if (next.BrakeCylinderReleasing)
        {
            next.BrakeCylinderPressurePa = MovePressure(
                oldBc, targetBcPressure, config.BcApplySpeed,
                config.BcReleaseSpeed, dt, brakeCylinderSupplyPressurePa);
        }
        else
        {
            next.BrakeCylinderPressurePa = oldBc;
        }
        if (next.BrakeCylinderPressurePa > oldBc)
        {
            double cylinderAirConsumption =
                (next.BrakeCylinderPressurePa - oldBc) /
                config.BcVolumeRatio;
            if (config.Type == BveAirBrakeType.Automatic)
            {
                if (useEmergencyReservoir)
                    next.EmergencyReservoirPressurePa = Math.Max(
                        0.0, next.EmergencyReservoirPressurePa -
                            cylinderAirConsumption);
                else
                    next.AuxiliaryReservoirPressurePa = Math.Max(
                        0.0, next.AuxiliaryReservoirPressurePa -
                            cylinderAirConsumption);
            }
            else if (config.Type == BveAirBrakeType.Smee)
            {
                // SAP is the source for the straight-air cylinder.
                next.StraightAirPipePressurePa = Math.Max(
                    0.0, next.StraightAirPipePressurePa -
                        cylinderAirConsumption);
            }
            else
            {
                reservoirConsumption += cylinderAirConsumption;
            }
        }

        next.MainReservoirPressurePa = Math.Max(0.0,
            next.MainReservoirPressurePa - reservoirConsumption -
                config.MainReservoirLeakRatePaPerSecond * dt);

        if (!next.CompressorRunning &&
            next.MainReservoirPressurePa < config.CompressorLowerPressurePa)
            next.CompressorRunning = true;
        if (next.CompressorRunning)
        {
            next.MainReservoirPressurePa = Math.Min(
                config.CompressorUpperPressurePa,
                next.MainReservoirPressurePa +
                    config.CompressorCompressionSpeedPaPerSecond * dt);
            if (next.MainReservoirPressurePa >= config.CompressorUpperPressurePa)
                next.CompressorRunning = false;
        }

        if (!IsFiniteState(next))
        {
            next = null;
            diagnostic = "空気ブレーキ計算の結果が不正な圧力値になりました。";
            return false;
        }

        double shoeFriction = CalculateShoeFriction(
            speedKph, config.BrakeShoeFrictionA,
            config.BrakeShoeFrictionB, config.BrakeShoeFrictionC);
        // PistonArea is the equivalent receiving area for one car.
        // The consist runtime calls this with carCount=1 and sums each car.
        double perCarForce = next.BrakeCylinderPressurePa *
            config.BrakePistonAreaM2 * shoeFriction;
        double force = perCarForce * carCount;
        if (!BveAirBrakeConfiguration.IsFinite(force) || force < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(perCarForce))
        {
            next = null;
            diagnostic = "空気ブレーキの制動力計算結果が不正です。";
            return false;
        }

        result = new BveAirBrakeStepResult
        {
            BrakeCylinderPressurePa = next.BrakeCylinderPressurePa,
            BrakePistonAreaM2 = config.BrakePistonAreaM2,
            ShoeFrictionCoefficient = shoeFriction,
            PerCarPneumaticBrakeForceN = perCarForce,
            PneumaticBrakeForceN = force,
            AppliedBrakeNotch = next.AppliedBrakeNotch,
            CompressorRunning = next.CompressorRunning
        };
        return true;
    }

    public static double CalculateShoeFriction(
        double speedKph, double a, double b, double c)
    {
        if (!BveAirBrakeConfiguration.IsFinite(speedKph) || speedKph < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(a) || a < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(b) || b < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(c) || c < 0.0)
            return 0.0;
        // Evaluate the BVE shoe-friction curve without overflowing the
        // intermediate products at very high (but finite) input speeds.
        // For v > 1 km/h, divide numerator and denominator by v:
        //   a * (1 + b*v) / (1 + c*v)
        // = a * (1/v + b) / (1/v + c).
        // This is algebraically identical to the documented curve and keeps
        // ordinary-speed results unchanged.
        if (speedKph > 1.0)
        {
            double inverseSpeed = 1.0 / speedKph;
            double denominator = inverseSpeed + c;
            if (denominator <= 0.0) return 0.0;
            return a * (inverseSpeed + b) / denominator;
        }

        double directDenominator = 1.0 + c * speedKph;
        if (directDenominator <= 0.0) return 0.0;
        return a * (1.0 + b * speedKph) / directDenominator;
    }

    public static bool TryGetPressureKPa(
        BveAirBrakeConfiguration config,
        BveAirBrakePressureState state,
        string subject,
        out double pressureKPa)
    {
        pressureKPa = 0.0;
        if (config == null || state == null || string.IsNullOrWhiteSpace(subject))
            return false;
        string key = subject.Trim().ToLowerInvariant();
        double value;
        if (key == "bc") value = state.BrakeCylinderPressurePa;
        else if (key == "mr") value = state.MainReservoirPressurePa;
        else if (key == "sap" && config.HasStraightAirPipe)
            value = state.StraightAirPipePressurePa;
        else if (key == "bp" && config.HasBrakePipe)
            value = state.BrakePipePressurePa;
        else if (key == "er" && config.HasEquilibriumReservoir)
            value = state.EquilibriumReservoirPressurePa;
        else return false;

        pressureKPa = value / 1000.0;
        return BveAirBrakeConfiguration.IsFinite(pressureKPa);
    }

    /// <summary>
    /// Brake-handle command ratio for a notch: the authored
    /// PressureRates value normalized so the maximum service notch is
    /// 1. Diagnostic only; it no longer scales electric-brake force
    /// (that proportional staging was an estimate).
    /// </summary>
    public static double BrakeCommandRatio(
        BveAirBrakeConfiguration config, int notch)
    {
        if (config == null || notch <= 0)
            return 0.0;
        double maximumRate = GetNotchRate(config, config.BrakeNotchCount);
        if (!(maximumRate > 0.0))
            return Math.Min(1.0,
                (double)notch / Math.Max(1, config.BrakeNotchCount));
        double ratio = GetNotchRate(config, notch) / maximumRate;
        return ratio < 0.0 ? 0.0 : (ratio > 1.0 ? 1.0 : ratio);
    }

    /// <summary>
    /// Authored pressure command [Pa] for a brake notch:
    /// MaximumPressure x PressureRates[notch] (emergency rate when
    /// emergency). For Smee this is the straight-air-pipe command.
    /// </summary>
    public static double CommandPressurePa(
        BveAirBrakeConfiguration config, int notch, bool emergency)
    {
        if (config == null)
            return 0.0;
        double rate = emergency
            ? GetEmergencyRate(config) : GetNotchRate(config, notch);
        double pressure = config.MaximumPressurePa * rate;
        return BveAirBrakeConfiguration.IsFinite(pressure) &&
            pressure > 0.0 ? pressure : 0.0;
    }

    /// <summary>
    /// Fraction of the maximum electric-brake current limit available
    /// at a brake notch. The official Vehicle Parameters specification
    /// defines the AirSupplement / LockoutValve MaximumPressure as the
    /// brake-cylinder pressure command at which the electric brake
    /// (current-limit value) becomes maximum, so below that command
    /// the current limit scales with command / MaximumPressure and
    /// saturates at 1 above it. Returns 1 when no blending is
    /// authored (no scaling). This replaces the previous invented
    /// cap of electric force at the pressure-command-equivalent force,
    /// which no source file documents: with the cap, a multi-curve
    /// table whose curves stage ahead of the pressure command (8300
    /// series: 25/50/75/100% force against 30.6/44.4/58.3/72.2%
    /// command) still reached full-service deceleration at B4, and
    /// the initial-fill pressure was added on top of an electric
    /// force that already covered the command.
    /// </summary>
    public static double BlendCurrentLimitScale(
        BveAirBrakeConfiguration config, int notch, bool emergency)
    {
        if (config == null ||
            config.BlendMode == BveAirBrakeBlendMode.None ||
            !(config.BlendMaximumPressurePa > 0.0))
            return 1.0;
        double scale = CommandPressurePa(config, notch, emergency) /
            config.BlendMaximumPressurePa;
        if (!(scale > 0.0))
            return 0.0;
        return scale > 1.0 ? 1.0 : scale;
    }

    private static double GetNotchRate(
        BveAirBrakeConfiguration config, int notch)
    {
        int maximum = Math.Max(1, config.BrakeNotchCount);
        if (notch <= 0) return 0.0;
        double[] rates = config.PressureRates;
        if (rates == null || rates.Length == 0)
            return (double)notch / maximum;
        // Authored PressureRates list one rate per handle position
        // (0 = neutral, 1..maximum = service notches) plus a trailing
        // emergency rate, e.g. Hankyu packs author 8 values for a
        // 6-notch handle. Index service notches directly; interpolating
        // across the whole array (the previous behaviour for the
        // trailing-emergency shape) inflated every demand pressure and
        // made full service command the emergency rate.
        if (rates.Length >= maximum + 1)
            return rates[Clamp(notch, 0, maximum)];

        double position = (double)notch / maximum * (rates.Length - 1);
        int lower = (int)Math.Floor(position);
        int upper = Math.Min(rates.Length - 1, lower + 1);
        double fraction = position - lower;
        return rates[lower] + (rates[upper] - rates[lower]) * fraction;
    }

    private static double GetEmergencyRate(BveAirBrakeConfiguration config)
    {
        double[] rates = config.PressureRates;
        if (rates != null && rates.Length > config.BrakeNotchCount + 1)
            return rates[rates.Length - 1];
        return 1.0;
    }

    private static double MovePressure(
        double currentPa, double targetPa, double applySpeed,
        double releaseSpeed, double deltaTimeSeconds, double supplyPressurePa)
    {
        if (targetPa > currentPa)
            targetPa = Math.Min(targetPa, Math.Max(currentPa, supplyPressurePa));
        targetPa = Math.Max(0.0, targetPa);
        if (Math.Abs(targetPa - currentPa) < 1e-6)
            return targetPa;

        double speed = targetPa > currentPa ? applySpeed : releaseSpeed;
        if (speed <= 0.0) return currentPa;
        double currentRoot = Math.Sqrt(Math.Max(0.0, currentPa));
        double targetRoot = Math.Sqrt(targetPa);
        double maximumRootChange = speed * deltaTimeSeconds;
        double nextRoot = currentRoot +
            Math.Max(-maximumRootChange,
                Math.Min(maximumRootChange, targetRoot - currentRoot));
        return Math.Max(0.0, nextRoot * nextRoot);
    }

    private static BveAirBrakePressureState Copy(BveAirBrakePressureState state)
    {
        return new BveAirBrakePressureState
        {
            MainReservoirPressurePa = state.MainReservoirPressurePa,
            BrakePipePressurePa = state.BrakePipePressurePa,
            EquilibriumReservoirPressurePa = state.EquilibriumReservoirPressurePa,
            StraightAirPipePressurePa = state.StraightAirPipePressurePa,
            BrakeCylinderPressurePa = state.BrakeCylinderPressurePa,
            AuxiliaryReservoirPressurePa = state.AuxiliaryReservoirPressurePa,
            EmergencyReservoirPressurePa = state.EmergencyReservoirPressurePa,
            DistributorReferenceBrakePipePressurePa =
                state.DistributorReferenceBrakePipePressurePa,
            DistributorBrakeDemandPressurePa =
                state.DistributorBrakeDemandPressurePa,
            DistributorApplying = state.DistributorApplying,
            DistributorReleasing = state.DistributorReleasing,
            DistributorEmergencyActive = state.DistributorEmergencyActive,
            EmergencyValveLatched = state.EmergencyValveLatched,
            EmergencyValveResetElapsedSeconds =
                state.EmergencyValveResetElapsedSeconds,
            CompressorRunning = state.CompressorRunning,
            RequestedBrakeNotch = state.RequestedBrakeNotch,
            AppliedBrakeNotch = state.AppliedBrakeNotch,
            LeverDelayElapsedSeconds = state.LeverDelayElapsedSeconds,
            BrakeCylinderApplying = state.BrakeCylinderApplying,
            BrakeCylinderReleasing = state.BrakeCylinderReleasing
        };
    }

    private static bool IsFiniteState(BveAirBrakePressureState state)
    {
        return state != null &&
            IsPressure(state.MainReservoirPressurePa) &&
            IsPressure(state.BrakePipePressurePa) &&
            IsPressure(state.EquilibriumReservoirPressurePa) &&
            IsPressure(state.StraightAirPipePressurePa) &&
            IsPressure(state.BrakeCylinderPressurePa) &&
            IsPressure(state.AuxiliaryReservoirPressurePa) &&
            IsPressure(state.EmergencyReservoirPressurePa) &&
            IsPressure(state.DistributorReferenceBrakePipePressurePa) &&
            IsPressure(state.DistributorBrakeDemandPressurePa) &&
            BveAirBrakeConfiguration.IsFinite(state.EmergencyValveResetElapsedSeconds) &&
            state.EmergencyValveResetElapsedSeconds >= 0.0 &&
            BveAirBrakeConfiguration.IsFinite(state.LeverDelayElapsedSeconds) &&
            state.LeverDelayElapsedSeconds >= 0.0;
    }

    private static bool IsPressure(double value)
    {
        return BveAirBrakeConfiguration.IsFinite(value) &&
            value >= 0.0 && value <= 5000000.0;
    }

    private static int Clamp(int value, int minimum, int maximum)
    {
        return value < minimum ? minimum : (value > maximum ? maximum : value);
    }
}
