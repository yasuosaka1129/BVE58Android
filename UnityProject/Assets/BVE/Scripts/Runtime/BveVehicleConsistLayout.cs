using System;
using System.Collections.Generic;

/// <summary>
/// Expands the aggregate Dynamics counts into per-car runtime metadata.
/// BVE Parameters specifies the first car type and total M/T counts, but not
/// every intermediate car position; therefore the generated order is explicitly
/// marked as an estimate and must not be treated as an exact formation.
/// </summary>
[Serializable]
public sealed class BveVehicleConsistCar
{
    public int Index { get; internal set; }
    public bool IsMotorcar { get; internal set; }
    public double MassKg { get; internal set; }
    public double InertiaFactor { get; internal set; }
    public double EffectiveInertialMassKg { get; internal set; }
    public double CenterOffsetFromConsistCenterM { get; internal set; }
    public double FrontCouplerOffsetM { get; internal set; }
    public double RearCouplerOffsetM { get; internal set; }
}

/// <summary>
/// Geometry and mass summary for a vehicle consist described by Vehicle
/// Parameters [Dynamics]. Coordinates use +Z toward the first car.
/// </summary>
[Serializable]
public sealed class BveVehicleConsistLayout
{
    public readonly List<BveVehicleConsistCar> Cars =
        new List<BveVehicleConsistCar>();

    public double TotalMassKg { get; private set; }
    public double EffectiveInertialMassKg { get; private set; }
    public double CarLengthM { get; private set; }
    public bool IsCarOrderEstimated { get; private set; }
    public string CarOrderDescription { get; private set; }

    public static bool TryCreate(
        BveVehicleParametersDocument parameters,
        out BveVehicleConsistLayout layout,
        out string diagnostic)
    {
        layout = null;
        diagnostic = string.Empty;
        if (parameters == null)
        {
            diagnostic = "車両 Parameters がありません。";
            return false;
        }

        int motorcars = parameters.MotorcarCount;
        int trailers = parameters.TrailerCount;
        int totalCars = motorcars + trailers;
        if (motorcars < 0 || trailers < 0 || totalCars <= 0 ||
            totalCars > 200 || (parameters.FirstCar != "M" &&
            parameters.FirstCar != "T") ||
            (parameters.FirstCar == "M" && motorcars == 0) ||
            (parameters.FirstCar == "T" && trailers == 0) ||
            !IsFinitePositive(parameters.MotorcarWeightKg) ||
            !IsFinitePositive(parameters.TrailerWeightKg) ||
            !IsFinitePositive(parameters.CarLengthM) ||
            !IsFiniteNonNegative(parameters.MotorcarInertiaFactor) ||
            !IsFiniteNonNegative(parameters.TrailerInertiaFactor))
        {
            diagnostic = "Dynamics の編成両数・先頭車・質量・車長・慣性係数が不正です。";
            return false;
        }

        var types = new List<bool>(totalCars);
        if (parameters.FirstCar == "M")
        {
            types.Add(true);
            motorcars--;
        }
        else
        {
            types.Add(false);
            trailers--;
        }

        // The format supplies only FirstCar and aggregate M/T counts.
        // Keep a deterministic grouped remainder while exposing the uncertainty.
        for (int i = 0; i < motorcars; i++) types.Add(true);
        for (int i = 0; i < trailers; i++) types.Add(false);

        var result = new BveVehicleConsistLayout
        {
            CarLengthM = parameters.CarLengthM,
            IsCarOrderEstimated = totalCars > 1,
            CarOrderDescription = totalCars == 1
                ? "単車編成のため車両順序は確定"
                : "先頭車とM/T両数のみ確定。2両目以降は仮配置"
        };

        double centerOfFirstCar =
            (totalCars - 1) * parameters.CarLengthM * 0.5;
        for (int i = 0; i < types.Count; i++)
        {
            bool isMotorcar = types[i];
            double mass = isMotorcar
                ? parameters.MotorcarWeightKg : parameters.TrailerWeightKg;
            double inertia = isMotorcar
                ? parameters.MotorcarInertiaFactor : parameters.TrailerInertiaFactor;
            double effectiveMass = mass * (1.0 + inertia);
            if (!IsFinitePositive(effectiveMass))
            {
                diagnostic = "編成内車両の有効慣性質量を計算できません。";
                return false;
            }

            double centerOffset = centerOfFirstCar - i * parameters.CarLengthM;
            result.Cars.Add(new BveVehicleConsistCar
            {
                Index = i,
                IsMotorcar = isMotorcar,
                MassKg = mass,
                InertiaFactor = inertia,
                EffectiveInertialMassKg = effectiveMass,
                CenterOffsetFromConsistCenterM = centerOffset,
                FrontCouplerOffsetM = centerOffset + parameters.CarLengthM * 0.5,
                RearCouplerOffsetM = centerOffset - parameters.CarLengthM * 0.5
            });
            result.TotalMassKg += mass;
            result.EffectiveInertialMassKg += effectiveMass;
        }

        if (!IsFinitePositive(result.TotalMassKg) ||
            !IsFinitePositive(result.EffectiveInertialMassKg))
        {
            diagnostic = "編成の総質量を計算できません。";
            return false;
        }

        layout = result;
        diagnostic = result.CarOrderDescription;
        return true;
    }

    private static bool IsFinitePositive(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0;
    }

    private static bool IsFiniteNonNegative(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
    }
}
