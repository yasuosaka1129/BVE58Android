using System;
using UnityEngine;

namespace BVE.Unity.Simulation
{
    /// <summary>
    /// Frame-rate independent starter dynamics model. Vehicle data parsing will replace
    /// these fallback values; this class is not a claim of full BVE vehicle compatibility.
    /// </summary>
    [Serializable]
    public sealed class BveVehiclePerformanceCurve
    {
        public readonly float[] SpeedsKmh;
        public readonly float[][] ValuesByCurve;

        public BveVehiclePerformanceCurve(float[] speedsKmh, float[][] valuesByCurve)
        {
            SpeedsKmh = speedsKmh ?? new float[0];
            ValuesByCurve = valuesByCurve ?? new float[0][];
        }

        public float Evaluate(float speedKmh, float normalizedStep)
        {
            if (SpeedsKmh.Length == 0 || ValuesByCurve.Length == 0) return 0f;
            int curveIndex = Mathf.Clamp(Mathf.RoundToInt(
                Mathf.Clamp01(normalizedStep) * (ValuesByCurve.Length - 1)), 0, ValuesByCurve.Length - 1);
            float[] values = ValuesByCurve[curveIndex];
            if (values == null || values.Length != SpeedsKmh.Length) return 0f;
            if (speedKmh <= SpeedsKmh[0]) return values[0];
            int last = SpeedsKmh.Length - 1;
            if (speedKmh >= SpeedsKmh[last]) return values[last];
            for (int i = 1; i < SpeedsKmh.Length; i++)
            {
                if (speedKmh > SpeedsKmh[i]) continue;
                float span = SpeedsKmh[i] - SpeedsKmh[i - 1];
                float t = span <= 0f ? 0f : (speedKmh - SpeedsKmh[i - 1]) / span;
                return Mathf.Lerp(values[i - 1], values[i], t);
            }
            return values[last];
        }
    }

    [Serializable]
    public sealed class BveVehiclePerformance
    {
        public BveVehiclePerformanceCurve TractiveForceCurve;
        public BveVehiclePerformanceCurve ElectricBrakeForceCurve;
        public int MotorcarCount = 1;
        public float MassKg = 180000f;
        public float MaximumTractiveEffortN = 150000f;
        public float MaximumServiceBrakeForceN = 260000f;
        public float MaximumSpeedMps = 55f;
        public float RollingResistanceN = 1800f;
        public float SpeedResistanceNsPerM = 85f;
        public int PowerNotches = 5;
        public int BrakeNotches = 8;
    }

    public sealed class BveTrainDynamics
    {
        public float DistanceMeters { get; private set; }
        public float SpeedMps { get; private set; }
        public float AccelerationMps2 { get; private set; }
        public int PowerNotch { get; private set; }
        public int BrakeNotch { get; private set; }
        public bool DoorsClosed { get; private set; } = true;

        private readonly BveVehiclePerformance vehicle;
        public BveTrainDynamics(BveVehiclePerformance performance) { vehicle = performance; }

        public void SetPower(int notch)
        {
            PowerNotch = Mathf.Clamp(notch, 0, vehicle.PowerNotches);
            if (PowerNotch > 0) BrakeNotch = 0;
        }

        public void SetBrake(int notch)
        {
            BrakeNotch = Mathf.Clamp(notch, 0, vehicle.BrakeNotches);
            if (BrakeNotch > 0) PowerNotch = 0;
        }

        public bool SetDoorsClosed(bool closed)
        {
            if (!closed && (SpeedMps > 0.15f || BrakeNotch < Mathf.CeilToInt(vehicle.BrakeNotches * 0.625f)))
                return false;
            DoorsClosed = closed;
            return true;
        }

        public void Step(float deltaTime, float gradePermille, float speedLimitKmh)
        {
            float dt = Mathf.Clamp(deltaTime, 0.001f, 0.05f);
            float powerRatio = (float)PowerNotch / Mathf.Max(1, vehicle.PowerNotches);
            float brakeRatio = (float)BrakeNotch / Mathf.Max(1, vehicle.BrakeNotches);
            float speedKmh = SpeedMps * 3.6f;
            float tractionPerMotor = vehicle.TractiveForceCurve != null
                ? vehicle.TractiveForceCurve.Evaluate(speedKmh, powerRatio)
                : vehicle.MaximumTractiveEffortN * powerRatio *
                    (1f - Mathf.Clamp01(SpeedMps / vehicle.MaximumSpeedMps) * 0.75f);
            float brakePerMotor = vehicle.ElectricBrakeForceCurve != null
                ? vehicle.ElectricBrakeForceCurve.Evaluate(speedKmh, brakeRatio)
                : vehicle.MaximumServiceBrakeForceN * brakeRatio;
            float motorCount = Mathf.Max(1, vehicle.MotorcarCount);
            float traction = tractionPerMotor * motorCount;
            // The BVE Brake/Force table describes the electric-brake characteristic.
            // Until pneumatic brake-system dynamics are implemented, retain the starter
            // service-brake floor rather than allowing a low-speed electric-brake taper
            // to remove all service braking.
            float brake = Mathf.Max(vehicle.MaximumServiceBrakeForceN * brakeRatio,
                brakePerMotor * motorCount);
            if (!DoorsClosed) { traction = 0; brake = Mathf.Max(brake, vehicle.MaximumServiceBrakeForceN * 0.7f); }
            float resistance = vehicle.RollingResistanceN + vehicle.SpeedResistanceNsPerM * SpeedMps;
            float gradeForce = vehicle.MassKg * 9.80665f * gradePermille / 1000f;
            float force = traction - brake - resistance - gradeForce;
            float acceleration = Mathf.Clamp(force / Mathf.Max(1, vehicle.MassKg), -1.2f, 1.0f);
            float nextSpeed = Mathf.Max(0, SpeedMps + acceleration * dt);
            nextSpeed = Mathf.Min(nextSpeed, Mathf.Min(vehicle.MaximumSpeedMps, speedLimitKmh / 3.6f));
            DistanceMeters += (SpeedMps + nextSpeed) * 0.5f * dt;
            SpeedMps = nextSpeed;
            AccelerationMps2 = acceleration;
        }
    }
}
