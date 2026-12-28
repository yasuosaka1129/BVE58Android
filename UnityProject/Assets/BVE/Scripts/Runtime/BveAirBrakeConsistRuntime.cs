using System;
using System.Collections.Generic;

/// <summary>
/// A driver's brake-handle command at a point in the consist propagation
/// timeline. Keeping command changes (rather than only the latest notch)
/// allows a later command to follow an earlier command through the train.
/// </summary>
[Serializable]
public sealed class BveAirBrakeConsistCommandEvent
{
    public double TimeSeconds;
    public int BrakeNotch;
    public bool Emergency;
}

/// <summary>
/// Independent pneumatic circuit state for every vehicle in a consist.
/// Cars are ordered from the first car (front) to the last car (rear).
/// </summary>
[Serializable]
public sealed class BveAirBrakePressureWaveEvent
{
    public double TimeSeconds;
    public double BrakePipePressurePa;
}

[Serializable]
public sealed class BveAirBrakeConsistPressureState
{
    public BveAirBrakePressureState[] Cars;
    public List<BveAirBrakeConsistCommandEvent> CommandHistory =
        new List<BveAirBrakeConsistCommandEvent>();
    public List<BveAirBrakePressureWaveEvent> BrakePipePressureWaves =
        new List<BveAirBrakePressureWaveEvent>();
    public double ElapsedSeconds;
    public double CarLengthM;
    public double PropagationSpeedMps;
    public int LastRequestedBrakeNotch;
    public bool LastEmergency;
    public bool HasCommand;
}

/// <summary>
/// Aggregate output plus per-car outputs from one pneumatic simulation tick.
/// The total force is the sum of the independently evaluated car forces.
/// </summary>
public sealed class BveAirBrakeConsistStepResult
{
    public BveAirBrakeStepResult[] Cars;
    public double TotalPneumaticBrakeForceN;
    public double TotalElectricBrakeForceN;
    public double TotalBrakeForceN;
    public double TotalEffectiveInertialMassKg;
    // Pneumatic-only deceleration is retained for compatibility with existing
    // telemetry. The total value includes the electric brake contribution.
    public double EquivalentBrakeDecelerationMps2;
    public double EquivalentTotalBrakeDecelerationMps2;
    public double MaximumCommandPropagationDelaySeconds;
    public int ActiveCarCount;
}

/// <summary>
/// Per-car air-brake simulation. Ecb commands are delivered electronically
/// without a pneumatic propagation delay. Smee and Cl commands are delivered
/// progressively from the first car to the rear using a configurable
/// propagation speed. Each car then advances its own SAP/BP/ER/BC/MR state
/// through the existing BVE pressure model.
/// </summary>
public static class BveAirBrakeConsistModel
{
    public const double DefaultPropagationSpeedMps = 180.0;
    public const double DefaultCarLengthM = 20.0;
    private const int MaximumCommandHistory = 512;
    private const int MaximumPressureWaveHistory = 8192;

    public static BveAirBrakeConsistPressureState CreateInitialState(
        BveAirBrakeConfiguration configuration,
        int carCount,
        double carLengthM,
        double propagationSpeedMps)
    {
        if (configuration == null || carCount < 1 || carCount > 100 ||
            !BveAirBrakeConfiguration.IsFinite(carLengthM) ||
            carLengthM < 5.0 || carLengthM > 50.0 ||
            !BveAirBrakeConfiguration.IsFinite(propagationSpeedMps) ||
            propagationSpeedMps < 1.0 || propagationSpeedMps > 1000.0)
            return null;

        string diagnostic;
        if (!configuration.IsValid(out diagnostic))
            return null;

        var state = new BveAirBrakeConsistPressureState
        {
            Cars = new BveAirBrakePressureState[carCount],
            CarLengthM = carLengthM,
            PropagationSpeedMps = propagationSpeedMps,
            ElapsedSeconds = 0.0,
            HasCommand = false
        };
        for (int i = 0; i < carCount; i++)
        {
            state.Cars[i] = BveAirBrakeModel.CreateInitialState(configuration);
            if (state.Cars[i] == null)
                return null;
        }
        if (configuration.HasBrakePipe)
        {
            state.BrakePipePressureWaves.Add(new BveAirBrakePressureWaveEvent
            {
                TimeSeconds = 0.0,
                BrakePipePressurePa = configuration.BpInitialPressurePa
            });
        }
        return state;
    }

    public static bool TryStep(
        BveAirBrakeConfiguration configuration,
        BveAirBrakeConsistPressureState current,
        int requestedBrakeNotch,
        bool emergency,
        double electricBrakeForceN,
        double speedKph,
        double deltaTimeSeconds,
        out BveAirBrakeConsistPressureState next,
        out BveAirBrakeConsistStepResult result,
        out string diagnostic)
    {
        return TryStep(
            configuration, current, requestedBrakeNotch, emergency,
            electricBrakeForceN, speedKph, deltaTimeSeconds, null,
            out next, out result, out diagnostic);
    }

    public static bool TryStep(
        BveAirBrakeConfiguration configuration,
        BveAirBrakeConsistPressureState current,
        int requestedBrakeNotch,
        bool emergency,
        double electricBrakeForceN,
        double speedKph,
        double deltaTimeSeconds,
        BveVehicleConsistLayout consistLayout,
        out BveAirBrakeConsistPressureState next,
        out BveAirBrakeConsistStepResult result,
        out string diagnostic)
    {
        next = null;
        result = null;
        diagnostic = string.Empty;
        if (configuration == null || current == null || current.Cars == null ||
            current.Cars.Length < 1 || current.Cars.Length > 100 ||
            !configuration.IsValid(out diagnostic))
        {
            if (string.IsNullOrEmpty(diagnostic))
                diagnostic = "編成空気ブレーキ設定または車両別圧力状態がありません。";
            return false;
        }
        if (consistLayout != null &&
            (consistLayout.Cars == null ||
             consistLayout.Cars.Count != current.Cars.Length ||
             !BveAirBrakeConfiguration.IsFinite(consistLayout.EffectiveInertialMassKg) ||
             consistLayout.EffectiveInertialMassKg <= 0.0))
        {
            diagnostic = "編成レイアウトと空気ブレーキ対象車両数または実効質量が一致しません。";
            return false;
        }
        if (!BveAirBrakeConfiguration.IsFinite(current.ElapsedSeconds) ||
            current.ElapsedSeconds < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(current.CarLengthM) ||
            current.CarLengthM < 5.0 || current.CarLengthM > 50.0 ||
            !BveAirBrakeConfiguration.IsFinite(current.PropagationSpeedMps) ||
            current.PropagationSpeedMps < 1.0 ||
            current.PropagationSpeedMps > 1000.0 ||
            !BveAirBrakeConfiguration.IsFinite(electricBrakeForceN) ||
            electricBrakeForceN < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(speedKph) || speedKph < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(deltaTimeSeconds) ||
            deltaTimeSeconds <= 0.0 || deltaTimeSeconds > 1.0 ||
            current.CommandHistory == null ||
            current.BrakePipePressureWaves == null)
        {
            diagnostic = "編成空気ブレーキの入力値または伝播設定が不正です。";
            return false;
        }

        for (int i = 0; i < current.Cars.Length; i++)
        {
            if (current.Cars[i] == null)
            {
                diagnostic = "編成内に圧力状態のない車両があります。";
                return false;
            }
        }
        double previousCommandTime = -1.0;
        for (int i = 0; i < current.CommandHistory.Count; i++)
        {
            BveAirBrakeConsistCommandEvent item = current.CommandHistory[i];
            if (item == null ||
                !BveAirBrakeConfiguration.IsFinite(item.TimeSeconds) ||
                item.TimeSeconds < 0.0 ||
                item.TimeSeconds < previousCommandTime ||
                item.TimeSeconds > current.ElapsedSeconds ||
                item.BrakeNotch < 0 ||
                item.BrakeNotch > configuration.BrakeNotchCount)
            {
                diagnostic = "編成ブレーキ指令履歴が不正です。";
                return false;
            }
            previousCommandTime = item.TimeSeconds;
        }

        double previousWaveTime = -1.0;
        for (int i = 0; i < current.BrakePipePressureWaves.Count; i++)
        {
            BveAirBrakePressureWaveEvent wave = current.BrakePipePressureWaves[i];
            if (wave == null ||
                !BveAirBrakeConfiguration.IsFinite(wave.TimeSeconds) ||
                wave.TimeSeconds < 0.0 ||
                wave.TimeSeconds < previousWaveTime ||
                wave.TimeSeconds > current.ElapsedSeconds ||
                !BveAirBrakeConfiguration.IsFinite(wave.BrakePipePressurePa) ||
                wave.BrakePipePressurePa < 0.0 ||
                wave.BrakePipePressurePa > 5000000.0)
            {
                diagnostic = "ブレーキ管圧力波の履歴が不正です。";
                return false;
            }
            previousWaveTime = wave.TimeSeconds;
        }

        int carCount = current.Cars.Length;
        next = Copy(current);
        if (next == null)
        {
            diagnostic = "編成空気ブレーキ状態を複製できません。";
            return false;
        }
        requestedBrakeNotch = Math.Max(0,
            Math.Min(configuration.BrakeNotchCount, requestedBrakeNotch));

        if (!current.HasCommand ||
            requestedBrakeNotch != current.LastRequestedBrakeNotch ||
            emergency != current.LastEmergency)
        {
            if (next.CommandHistory.Count >= MaximumCommandHistory)
            {
                next = null;
                diagnostic = "ブレーキ指令履歴の上限に達しました。";
                return false;
            }
            next.CommandHistory.Add(new BveAirBrakeConsistCommandEvent
            {
                TimeSeconds = current.ElapsedSeconds,
                BrakeNotch = requestedBrakeNotch,
                Emergency = emergency
            });
            next.LastRequestedBrakeNotch = requestedBrakeNotch;
            next.LastEmergency = emergency;
            next.HasCommand = true;
        }

        next.ElapsedSeconds = current.ElapsedSeconds + deltaTimeSeconds;
        double maximumDelay = configuration.Type == BveAirBrakeType.Ecb
            ? 0.0
            : (carCount - 1) * current.CarLengthM /
                current.PropagationSpeedMps;
        var carResults = new BveAirBrakeStepResult[carCount];
        double totalForce = 0.0;
        double totalElectricForce = 0.0;
        double totalEffectiveInertialMass = 0.0;
        var electricForceByCar = new double[carCount];
        if (consistLayout == null)
        {
            // Unclassified consists retain the previous equal-share behavior.
            for (int i = 0; i < carCount; i++)
                electricForceByCar[i] = electricBrakeForceN / carCount;
        }
        else
        {
            double motorcarEffectiveMass = 0.0;
            for (int i = 0; i < carCount; i++)
            {
                BveVehicleConsistCar car = consistLayout.Cars[i];
                if (car == null ||
                    !BveAirBrakeConfiguration.IsFinite(car.EffectiveInertialMassKg) ||
                    car.EffectiveInertialMassKg <= 0.0)
                {
                    next = null;
                    diagnostic = "編成内車両の実効慣性質量が不正です。";
                    return false;
                }
                if (car.IsMotorcar)
                    motorcarEffectiveMass += car.EffectiveInertialMassKg;
            }
            // The electric-brake force table is shared only by powered cars.
            // Mass weighting gives motorcars a consistent deceleration share.
            if (motorcarEffectiveMass > 0.0)
            {
                for (int i = 0; i < carCount; i++)
                {
                    BveVehicleConsistCar car = consistLayout.Cars[i];
                    if (car.IsMotorcar)
                        electricForceByCar[i] = electricBrakeForceN *
                            car.EffectiveInertialMassKg / motorcarEffectiveMass;
                }
            }
        }
        // Electro-pneumatic blending (AirSupplement / LockoutValve) is a
        // consist-wide BC-pressure command in BVE: the whole-consist
        // electric brake force is converted to an equivalent cylinder
        // pressure and every car, trailers included, receives the same
        // reduced BC target, so pneumatic force fills exactly the
        // shortfall between the pressure demand and the electric brake.
        // Each car therefore receives an equal share of the total
        // electric force for the conversion (carCount = 1 in the per-car
        // model). Feeding the per-motorcar force instead overstated the
        // electric coverage by cars/motorcars: on the 7300 series
        // (4M4T, lockout valve) the air never filled and full service
        // braked at only 2.20 km/h/s, and on the 9300 series the
        // over-subtraction made B3 weaker than B2 (2026-12-28 report).
        // The per-car electric force accounting below still assigns the
        // force itself to motor cars only.
        double blendElectricForcePerCarN =
            electricBrakeForceN / carCount;

        BveAirBrakePressureState frontPreview = null;
        BveAirBrakeStepResult frontPreviewResult = null;

        if (configuration.Type == BveAirBrakeType.Automatic)
        {
            // The driver's equalizing reservoir is represented at the first
            // car. Its actual brake-pipe pressure becomes the wave sent down
            // the train; trailing cars respond to their local measured BP.
            if (!BveAirBrakeModel.TryStep(
                configuration, current.Cars[0],
                requestedBrakeNotch, emergency,
                blendElectricForcePerCarN, speedKph, 1, deltaTimeSeconds,
                out frontPreview, out frontPreviewResult, out diagnostic))
            {
                next = null;
                diagnostic = "先頭車のブレーキ管圧力波を計算できません: " +
                    diagnostic;
                return false;
            }

            double lastWavePressure = next.BrakePipePressureWaves.Count > 0
                ? next.BrakePipePressureWaves[
                    next.BrakePipePressureWaves.Count - 1].BrakePipePressurePa
                : configuration.BpInitialPressurePa;
            if (Math.Abs(frontPreview.BrakePipePressurePa -
                lastWavePressure) > 0.5)
            {
                if (next.BrakePipePressureWaves.Count >=
                    MaximumPressureWaveHistory)
                {
                    next = null;
                    diagnostic = "ブレーキ管圧力波の履歴上限に達しました。";
                    return false;
                }
                next.BrakePipePressureWaves.Add(
                    new BveAirBrakePressureWaveEvent
                    {
                        TimeSeconds = next.ElapsedSeconds,
                        BrakePipePressurePa = frontPreview.BrakePipePressurePa
                    });
            }
        }

        for (int i = 0; i < carCount; i++)
        {
            BveAirBrakePressureState carNext;
            BveAirBrakeStepResult carResult;
            if (configuration.Type == BveAirBrakeType.Automatic)
            {
                if (i == 0)
                {
                    // Do not advance the leading vehicle twice in one tick.
                    carNext = frontPreview;
                    carResult = frontPreviewResult;
                }
                else
                {
                    double delay = i * current.CarLengthM /
                        current.PropagationSpeedMps;
                    double queryTime = next.ElapsedSeconds - delay;
                    double deliveredPressure = GetBrakePipePressureAtTime(
                        next.BrakePipePressureWaves, queryTime,
                        configuration.BpInitialPressurePa);
                    if (!BveAirBrakeModel.TryStepWithBrakePipePressure(
                        configuration, current.Cars[i],
                        0, false, blendElectricForcePerCarN, speedKph, 1,
                        deltaTimeSeconds, deliveredPressure,
                        out carNext, out carResult, out diagnostic))
                    {
                        next = null;
                        diagnostic = "編成 " + (i + 1) +
                            " 両目のブレーキ管圧力波を処理できません: " +
                            diagnostic;
                        return false;
                    }
                }
            }
            else
            {
                // Ecb remains electrically commanded. Smee retains its
                // command delay on the straight-air pipe.
                double delay = configuration.Type == BveAirBrakeType.Ecb
                    ? 0.0
                    : i * current.CarLengthM / current.PropagationSpeedMps;
                double deliveredAt = next.ElapsedSeconds - delay;
                int deliveredNotch;
                bool deliveredEmergency;
                GetCommandAtTime(next.CommandHistory, deliveredAt,
                    out deliveredNotch, out deliveredEmergency);

                if (!BveAirBrakeModel.TryStep(
                    configuration, current.Cars[i],
                    deliveredNotch, deliveredEmergency,
                        blendElectricForcePerCarN, speedKph, 1, deltaTimeSeconds,
                    out carNext, out carResult, out diagnostic))
                {
                    next = null;
                    diagnostic = "編成 " + (i + 1) +
                        " 両目の空気ブレーキ計算に失敗しました: " +
                        diagnostic;
                    return false;
                }
            }
            carResult.CarIndex = i;
            carResult.ElectricBrakeForceN = electricForceByCar[i];
            if (consistLayout != null)
            {
                double effectiveMass =
                    consistLayout.Cars[i].EffectiveInertialMassKg;
                carResult.EffectiveInertialMassKg = effectiveMass;
                carResult.BrakeDecelerationMps2 =
                    carResult.PerCarPneumaticBrakeForceN / effectiveMass;
                carResult.TotalBrakeDecelerationMps2 =
                    (carResult.PerCarPneumaticBrakeForceN +
                        carResult.ElectricBrakeForceN) / effectiveMass;
                totalEffectiveInertialMass += effectiveMass;
            }
            if (!BveAirBrakeConfiguration.IsFinite(
                    carResult.BrakeDecelerationMps2) ||
                carResult.BrakeDecelerationMps2 < 0.0 ||
                !BveAirBrakeConfiguration.IsFinite(
                    carResult.TotalBrakeDecelerationMps2) ||
                carResult.TotalBrakeDecelerationMps2 < 0.0)
            {
                next = null;
                diagnostic = "編成 " + (i + 1) +
                    " 両目の空気制動減速度が不正です。";
                return false;
            }
            next.Cars[i] = carNext;
            carResults[i] = carResult;
            totalForce += carResult.PneumaticBrakeForceN;
            totalElectricForce += carResult.ElectricBrakeForceN;
        }

        if (!BveAirBrakeConfiguration.IsFinite(totalForce) ||
            totalForce < 0.0 ||
            !BveAirBrakeConfiguration.IsFinite(totalElectricForce) ||
            totalElectricForce < 0.0)
        {
            next = null;
            diagnostic = "編成全体の空気ブレーキ力が不正です。";
            return false;
        }

        TrimCommandHistory(next, maximumDelay);
        TrimPressureWaveHistory(next, maximumDelay);
        result = new BveAirBrakeConsistStepResult
        {
            Cars = carResults,
            TotalPneumaticBrakeForceN = totalForce,
            TotalElectricBrakeForceN = totalElectricForce,
            TotalBrakeForceN = totalForce + totalElectricForce,
            TotalEffectiveInertialMassKg = totalEffectiveInertialMass,
            EquivalentBrakeDecelerationMps2 =
                totalEffectiveInertialMass > 0.0
                    ? totalForce / totalEffectiveInertialMass : 0.0,
            EquivalentTotalBrakeDecelerationMps2 =
                totalEffectiveInertialMass > 0.0
                    ? (totalForce + totalElectricForce) /
                        totalEffectiveInertialMass : 0.0,
            MaximumCommandPropagationDelaySeconds = maximumDelay,
            ActiveCarCount = carCount
        };
        return true;
    }

    public static bool TryGetCarPressureKPa(
        BveAirBrakeConfiguration configuration,
        BveAirBrakeConsistPressureState state,
        int carIndex,
        string subject,
        out double pressureKPa)
    {
        pressureKPa = 0.0;
        if (state == null || state.Cars == null ||
            carIndex < 0 || carIndex >= state.Cars.Length)
            return false;
        return BveAirBrakeModel.TryGetPressureKPa(
            configuration, state.Cars[carIndex], subject, out pressureKPa);
    }

    private static double GetBrakePipePressureAtTime(
        List<BveAirBrakePressureWaveEvent> history,
        double timeSeconds,
        double defaultPressurePa)
    {
        if (history == null || history.Count == 0 || timeSeconds < 0.0)
            return defaultPressurePa;

        int low = 0;
        int high = history.Count - 1;
        int match = -1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (history[middle].TimeSeconds <= timeSeconds)
            {
                match = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return match >= 0
            ? history[match].BrakePipePressurePa
            : defaultPressurePa;
    }

    private static void TrimPressureWaveHistory(
        BveAirBrakeConsistPressureState state,
        double maximumDelay)
    {
        double oldestNeededTime = state.ElapsedSeconds - maximumDelay;
        int lastBaselineIndex = -1;
        for (int i = 0; i < state.BrakePipePressureWaves.Count; i++)
        {
            if (state.BrakePipePressureWaves[i].TimeSeconds <= oldestNeededTime)
                lastBaselineIndex = i;
            else
                break;
        }
        if (lastBaselineIndex > 0)
            state.BrakePipePressureWaves.RemoveRange(0, lastBaselineIndex);
    }

    private static void GetCommandAtTime(
        List<BveAirBrakeConsistCommandEvent> history,
        double timeSeconds,
        out int brakeNotch,
        out bool emergency)
    {
        brakeNotch = 0;
        emergency = false;
        for (int i = 0; i < history.Count; i++)
        {
            BveAirBrakeConsistCommandEvent item = history[i];
            if (item == null || item.TimeSeconds > timeSeconds)
                break;
            brakeNotch = item.BrakeNotch;
            emergency = item.Emergency;
        }
    }

    private static void TrimCommandHistory(
        BveAirBrakeConsistPressureState state,
        double maximumDelay)
    {
        double oldestNeededTime = state.ElapsedSeconds - maximumDelay;
        int lastBaselineIndex = -1;
        for (int i = 0; i < state.CommandHistory.Count; i++)
        {
            if (state.CommandHistory[i].TimeSeconds <= oldestNeededTime)
                lastBaselineIndex = i;
            else
                break;
        }
        // Retain the last event before the oldest car's query point as its
        // baseline, plus all newer events.
        if (lastBaselineIndex > 0)
            state.CommandHistory.RemoveRange(0, lastBaselineIndex);
    }

    private static BveAirBrakeConsistPressureState Copy(
        BveAirBrakeConsistPressureState source)
    {
        var copy = new BveAirBrakeConsistPressureState
        {
            Cars = new BveAirBrakePressureState[source.Cars.Length],
            CommandHistory = new List<BveAirBrakeConsistCommandEvent>(
                source.CommandHistory.Count),
            BrakePipePressureWaves = new List<BveAirBrakePressureWaveEvent>(
                source.BrakePipePressureWaves.Count),
            ElapsedSeconds = source.ElapsedSeconds,
            CarLengthM = source.CarLengthM,
            PropagationSpeedMps = source.PropagationSpeedMps,
            LastRequestedBrakeNotch = source.LastRequestedBrakeNotch,
            LastEmergency = source.LastEmergency,
            HasCommand = source.HasCommand
        };
        for (int i = 0; i < source.Cars.Length; i++)
        {
            BveAirBrakePressureState car = source.Cars[i];
            if (car == null) return null;
            copy.Cars[i] = new BveAirBrakePressureState
            {
                MainReservoirPressurePa = car.MainReservoirPressurePa,
                BrakePipePressurePa = car.BrakePipePressurePa,
                EquilibriumReservoirPressurePa = car.EquilibriumReservoirPressurePa,
                StraightAirPipePressurePa = car.StraightAirPipePressurePa,
                BrakeCylinderPressurePa = car.BrakeCylinderPressurePa,
                AuxiliaryReservoirPressurePa = car.AuxiliaryReservoirPressurePa,
                EmergencyReservoirPressurePa = car.EmergencyReservoirPressurePa,
                DistributorReferenceBrakePipePressurePa =
                    car.DistributorReferenceBrakePipePressurePa,
                DistributorBrakeDemandPressurePa =
                    car.DistributorBrakeDemandPressurePa,
                DistributorApplying = car.DistributorApplying,
                DistributorReleasing = car.DistributorReleasing,
                DistributorEmergencyActive = car.DistributorEmergencyActive,
                EmergencyValveLatched = car.EmergencyValveLatched,
                EmergencyValveResetElapsedSeconds =
                    car.EmergencyValveResetElapsedSeconds,
                CompressorRunning = car.CompressorRunning,
                RequestedBrakeNotch = car.RequestedBrakeNotch,
                AppliedBrakeNotch = car.AppliedBrakeNotch,
                LeverDelayElapsedSeconds = car.LeverDelayElapsedSeconds,
                BrakeCylinderApplying = car.BrakeCylinderApplying,
                BrakeCylinderReleasing = car.BrakeCylinderReleasing
            };
        }
        for (int i = 0; i < source.BrakePipePressureWaves.Count; i++)
        {
            BveAirBrakePressureWaveEvent wave = source.BrakePipePressureWaves[i];
            if (wave == null) return null;
            copy.BrakePipePressureWaves.Add(new BveAirBrakePressureWaveEvent
            {
                TimeSeconds = wave.TimeSeconds,
                BrakePipePressurePa = wave.BrakePipePressurePa
            });
        }
        for (int i = 0; i < source.CommandHistory.Count; i++)
        {
            BveAirBrakeConsistCommandEvent item = source.CommandHistory[i];
            if (item == null) return null;
            copy.CommandHistory.Add(new BveAirBrakeConsistCommandEvent
            {
                TimeSeconds = item.TimeSeconds,
                BrakeNotch = item.BrakeNotch,
                Emergency = item.Emergency
            });
        }
        return copy;
    }
}
