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
            // Copy and validate incoming arrays so later caller mutations cannot corrupt
            // the runtime lookup table.
            if (speedsKmh == null || valuesByCurve == null ||
                speedsKmh.Length < 2 || valuesByCurve.Length == 0)
            {
                SpeedsKmh = new float[0];
                ValuesByCurve = new float[0][];
                return;
            }

            var safeSpeeds = new float[speedsKmh.Length];
            for (int i = 0; i < speedsKmh.Length; i++)
            {
                float speed = speedsKmh[i];
                if (Single.IsNaN(speed) || Single.IsInfinity(speed) || speed < 0f ||
                    (i > 0 && speed <= speedsKmh[i - 1]))
                {
                    SpeedsKmh = new float[0];
                    ValuesByCurve = new float[0][];
                    return;
                }
                safeSpeeds[i] = speed;
            }

            var safeCurves = new float[valuesByCurve.Length][];
            for (int curve = 0; curve < valuesByCurve.Length; curve++)
            {
                float[] source = valuesByCurve[curve];
                if (source == null || source.Length != safeSpeeds.Length)
                {
                    SpeedsKmh = new float[0];
                    ValuesByCurve = new float[0][];
                    return;
                }

                safeCurves[curve] = new float[source.Length];
                for (int row = 0; row < source.Length; row++)
                {
                    float force = source[row];
                    if (Single.IsNaN(force) || Single.IsInfinity(force) || force < 0f)
                    {
                        SpeedsKmh = new float[0];
                        ValuesByCurve = new float[0][];
                        return;
                    }
                    safeCurves[curve][row] = force;
                }
            }

            SpeedsKmh = safeSpeeds;
            ValuesByCurve = safeCurves;
        }

        public float Evaluate(float speedKmh, float normalizedStep)
        {
            if (SpeedsKmh.Length == 0 || ValuesByCurve.Length == 0 ||
                Single.IsNaN(speedKmh) || Single.IsInfinity(speedKmh)) return 0f;
            if (Single.IsNaN(normalizedStep) || Single.IsInfinity(normalizedStep))
                normalizedStep = 0f;

            // BVE force tables may contain a separate characteristic for each handle
            // step. Blend adjacent curves instead of snapping to the nearest row.
            float curvePosition = Mathf.Clamp01(normalizedStep) * (ValuesByCurve.Length - 1);
            int lowerCurve = Mathf.FloorToInt(curvePosition);
            int upperCurve = Mathf.Min(lowerCurve + 1, ValuesByCurve.Length - 1);
            float curveBlend = curvePosition - lowerCurve;
            float lowerValue = EvaluateSpeedRow(ValuesByCurve[lowerCurve], speedKmh);
            if (upperCurve == lowerCurve) return lowerValue;
            float upperValue = EvaluateSpeedRow(ValuesByCurve[upperCurve], speedKmh);
            return Mathf.Lerp(lowerValue, upperValue, curveBlend);
        }

        private float EvaluateSpeedRow(float[] values, float speedKmh)
        {
            if (values == null || values.Length != SpeedsKmh.Length ||
                SpeedsKmh.Length < 2) return 0f;

            int last = SpeedsKmh.Length - 1;
            if (!IsValidPoint(0, values)) return 0f;
            if (speedKmh <= SpeedsKmh[0]) return values[0];
            if (speedKmh >= SpeedsKmh[last])
                return IsValidPoint(last, values) ? values[last] : 0f;

            // The speed table is ordered by the parser; binary search keeps this
            // lookup inexpensive even for dense vehicle performance tables.
            int low = 1;
            int high = last;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (speedKmh <= SpeedsKmh[middle]) high = middle;
                else low = middle + 1;
            }

            int upper = low;
            int lower = upper - 1;
            if (!IsValidPoint(lower, values) || !IsValidPoint(upper, values))
                return 0f;

            float span = SpeedsKmh[upper] - SpeedsKmh[lower];
            if (Single.IsNaN(span) || Single.IsInfinity(span) || span <= 0f)
                return 0f;
            float t = Mathf.Clamp01((speedKmh - SpeedsKmh[lower]) / span);
            float force = Mathf.Lerp(values[lower], values[upper], t);
            return Single.IsNaN(force) || Single.IsInfinity(force) || force < 0f
                ? 0f : force;
        }

        private bool IsValidPoint(int index, float[] values)
        {
            float speed = SpeedsKmh[index];
            float force = values[index];
            return !Single.IsNaN(speed) && !Single.IsInfinity(speed) && speed >= 0f &&
                !Single.IsNaN(force) && !Single.IsInfinity(force) && force >= 0f;
        }
    }

    [Serializable]
    public sealed class BveVehiclePerformance
    {
        public BveVehiclePerformanceCurve TractiveForceCurve;
        public BveVehiclePerformanceCurve ElectricBrakeForceCurve;
        public int MotorcarCount = 1;
        public float MassKg = 180000f;
        // Equivalent inertial mass includes the rotating-mass allowance parsed from
        // BVE Dynamics parameters. Gravity and static weight still use MassKg.
        public float EffectiveInertialMassKg = 180000f;
        public float MaximumTractiveEffortN = 150000f;
        public float MaximumServiceBrakeForceN = 260000f;
        public float MaximumSpeedMps = 55f;
        public float RollingResistanceN = 1800f;
        public float SpeedResistanceNsPerM = 85f;
        public int PowerNotches = 5;
        public int BrakeNotches = 8;
        public string BrakeSystemType = String.Empty;
        public float MaximumBrakePressurePa = 440000f;
        public float[] BrakePressureRates = new float[0];
        public float SapBcRatio = 0.94f;
        public float SapBcOffsetPa = 30000f;
        public float BpInitialPressurePa = 490000f;
        public float BrakeLeverDelaySeconds = 0.2f;
        public float SapApplySpeed = 500f;
        public float SapReleaseSpeed = 500f;
        public float ErApplySpeed = 500f;
        public float ErReleaseSpeed = 500f;
        public float ErRapidReleaseSpeed = 1000f;
        public float BpApplySpeed = 500f;
        public float BpReleaseSpeed = 500f;
        public float BpRapidReleaseSpeed = 1000f;
        public float BcApplySpeed = 500f;
        public float BcReleaseSpeed = 500f;
        public float BcApplyStartPa = 20000f;
        public float BcApplyStopPa;
        public float BcReleaseStartPa = 20000f;
        public float BcReleaseStopPa;
        public float SapVolumeRatio = 20f;
        public float ErVolumeRatio = 20f;
        public float BpVolumeRatio = 20f;
        public float BcVolumeRatio = 20f;
        public float CompressorLowerPressurePa = 700000f;
        public float CompressorUpperPressurePa = 800000f;
        public float CompressorCompressionSpeedPaPerSecond = 5000f;
        public float DoorCloseTimeSeconds = 5f;
    }

    public sealed class BveTrainDynamics
    {
        public float DistanceMeters { get; private set; }
        public float SpeedMps { get; private set; }
        public float AccelerationMps2 { get; private set; }
        public int PowerNotch { get; private set; }
        public int BrakeNotch { get; private set; }
        public bool LeftDoorsClosed { get; private set; } = true;
        public bool RightDoorsClosed { get; private set; } = true;
        public bool LeftDoorsClosing { get; private set; }
        public bool RightDoorsClosing { get; private set; }
        public float LeftDoorCloseRemainingSeconds { get; private set; }
        public float RightDoorCloseRemainingSeconds { get; private set; }
        public bool DoorsClosed { get { return LeftDoorsClosed && RightDoorsClosed; } }
        public bool DoorsClosing { get { return LeftDoorsClosing || RightDoorsClosing; } }
        public float DoorCloseRemainingSeconds
        {
            get { return Mathf.Max(LeftDoorCloseRemainingSeconds, RightDoorCloseRemainingSeconds); }
        }
        public bool EmergencyBrakeApplied { get; private set; }
        public float ServiceBrakePressureRatio { get; private set; }
        public float BrakeCylinderPressurePa { get; private set; }
        public float BrakePipePressurePa { get; private set; }
        public float MainReservoirPressurePa { get; private set; }
        public float StraightAirPipePressurePa { get; private set; }
        public float EqualizingReservoirPressurePa { get; private set; }
        public float AutomaticBrakeRatio { get; private set; }
        public float CurrentSpeedLimitKmh { get; private set; } = 120f;
        public float OverspeedKmh { get; private set; }
        public bool IsOverspeed { get; private set; }
        /// <summary>Selected travel direction: -1 reverse, 0 neutral, +1 forward.</summary>
        public int ReverserPosition { get; private set; }
        public string BrakeSystemType { get { return vehicle.BrakeSystemType; } }
        public float MaximumBrakePressurePa { get { return vehicle.MaximumBrakePressurePa; } }
        public float DoorCloseTimeSeconds { get { return vehicle.DoorCloseTimeSeconds; } }
        public float VehicleMassKg { get { return vehicle.MassKg; } }
        public float MaximumServiceBrakeForceN { get { return vehicle.MaximumServiceBrakeForceN; } }
        public int PowerNotches { get { return vehicle.PowerNotches; } }
        public int BrakeNotches { get { return vehicle.BrakeNotches; } }

        private readonly BveVehiclePerformance vehicle;
        private int travelDirection = 1;
        private double routeLengthMeters = Double.PositiveInfinity;
        private float requestedBrakePressureRatio;
        private float delayedBrakePressureRatio;
        private float brakeLeverDelayRemainingSeconds;
        private bool previousEmergencyBrakeApplied;
        private bool brakeCylinderApplying;
        private bool brakeCylinderReleasing;

        public BveTrainDynamics(BveVehiclePerformance performance)
        {
            vehicle = performance ?? new BveVehiclePerformance();
            vehicle.MassKg = SanitizePositive(vehicle.MassKg, 180000f, 100000000f);
            vehicle.EffectiveInertialMassKg = SanitizePositive(
                vehicle.EffectiveInertialMassKg, vehicle.MassKg, 200000000f);
            vehicle.MaximumSpeedMps = SanitizePositive(vehicle.MaximumSpeedMps, 55f, 200f);
            vehicle.MaximumTractiveEffortN = SanitizeNonNegative(vehicle.MaximumTractiveEffortN, 150000f, 100000000f);
            vehicle.MaximumServiceBrakeForceN = SanitizePositive(vehicle.MaximumServiceBrakeForceN, 260000f, 100000000f);
            vehicle.RollingResistanceN = SanitizeNonNegative(vehicle.RollingResistanceN, 1800f, 10000000f);
            vehicle.SpeedResistanceNsPerM = SanitizeNonNegative(vehicle.SpeedResistanceNsPerM, 85f, 1000000f);
            vehicle.MotorcarCount = Mathf.Clamp(vehicle.MotorcarCount, 0, 100);
            vehicle.PowerNotches = Mathf.Clamp(vehicle.PowerNotches, 1, 32);
            vehicle.BrakeNotches = Mathf.Clamp(vehicle.BrakeNotches, 1, 32);
            vehicle.MaximumBrakePressurePa = SanitizePositive(
                vehicle.MaximumBrakePressurePa, 440000f, 2000000f);
            vehicle.DoorCloseTimeSeconds = SanitizeNonNegative(
                vehicle.DoorCloseTimeSeconds, 5f, 120f);
            if (vehicle.BrakeSystemType == null)
                vehicle.BrakeSystemType = String.Empty;
            vehicle.SapBcRatio = SanitizeNonNegative(vehicle.SapBcRatio, 0.94f, 2f);
            vehicle.SapBcOffsetPa = SanitizeNonNegative(vehicle.SapBcOffsetPa, 30000f, 1000000f);
            vehicle.BpInitialPressurePa = SanitizePositive(vehicle.BpInitialPressurePa, 490000f, 2000000f);
            vehicle.BrakeLeverDelaySeconds = SanitizeNonNegative(vehicle.BrakeLeverDelaySeconds, 0.2f, 10f);
            vehicle.SapApplySpeed = SanitizePositive(vehicle.SapApplySpeed, 500f, 100000f);
            vehicle.SapReleaseSpeed = SanitizePositive(vehicle.SapReleaseSpeed, 500f, 100000f);
            vehicle.ErApplySpeed = SanitizePositive(vehicle.ErApplySpeed, 500f, 100000f);
            vehicle.ErReleaseSpeed = SanitizePositive(vehicle.ErReleaseSpeed, 500f, 100000f);
            vehicle.ErRapidReleaseSpeed = SanitizePositive(vehicle.ErRapidReleaseSpeed, 1000f, 100000f);
            vehicle.BpApplySpeed = SanitizePositive(vehicle.BpApplySpeed, 500f, 100000f);
            vehicle.BpReleaseSpeed = SanitizePositive(vehicle.BpReleaseSpeed, 500f, 100000f);
            vehicle.BpRapidReleaseSpeed = SanitizePositive(vehicle.BpRapidReleaseSpeed, 1000f, 100000f);
            vehicle.BcApplySpeed = SanitizePositive(vehicle.BcApplySpeed, 500f, 100000f);
            vehicle.BcReleaseSpeed = SanitizePositive(vehicle.BcReleaseSpeed, 500f, 100000f);
            vehicle.BcApplyStartPa = SanitizeNonNegative(vehicle.BcApplyStartPa, 20000f, 2000000f);
            vehicle.BcApplyStopPa = SanitizeNonNegative(vehicle.BcApplyStopPa, 0f, 2000000f);
            vehicle.BcReleaseStartPa = SanitizeNonNegative(vehicle.BcReleaseStartPa, 20000f, 2000000f);
            vehicle.BcReleaseStopPa = SanitizeNonNegative(vehicle.BcReleaseStopPa, 0f, 2000000f);
            if (vehicle.BcApplyStopPa > vehicle.BcApplyStartPa)
                vehicle.BcApplyStopPa = vehicle.BcApplyStartPa;
            if (vehicle.BcReleaseStopPa > vehicle.BcReleaseStartPa)
                vehicle.BcReleaseStopPa = vehicle.BcReleaseStartPa;
            vehicle.SapVolumeRatio = SanitizePositive(vehicle.SapVolumeRatio, 20f, 10000f);
            vehicle.ErVolumeRatio = SanitizePositive(vehicle.ErVolumeRatio, 20f, 10000f);
            vehicle.BpVolumeRatio = SanitizePositive(vehicle.BpVolumeRatio, 20f, 10000f);
            vehicle.BcVolumeRatio = SanitizePositive(vehicle.BcVolumeRatio, 20f, 10000f);
            vehicle.CompressorLowerPressurePa = SanitizePositive(vehicle.CompressorLowerPressurePa, 700000f, 3000000f);
            vehicle.CompressorUpperPressurePa = SanitizePositive(vehicle.CompressorUpperPressurePa, 800000f, 3000000f);
            vehicle.CompressorCompressionSpeedPaPerSecond = SanitizePositive(
                vehicle.CompressorCompressionSpeedPaPerSecond, 5000f, 1000000f);
            if (vehicle.CompressorUpperPressurePa < vehicle.CompressorLowerPressurePa)
            {
                float swap = vehicle.CompressorUpperPressurePa;
                vehicle.CompressorUpperPressurePa = vehicle.CompressorLowerPressurePa;
                vehicle.CompressorLowerPressurePa = swap;
            }

            if (vehicle.BrakePressureRates == null || vehicle.BrakePressureRates.Length == 0)
            {
                vehicle.BrakePressureRates = new float[vehicle.BrakeNotches + 1];
                for (int i = 0; i < vehicle.BrakePressureRates.Length; i++)
                    vehicle.BrakePressureRates[i] = (float)i / vehicle.BrakeNotches;
            }
            else
            {
                var safeRates = new float[vehicle.BrakePressureRates.Length];
                for (int i = 0; i < safeRates.Length; i++)
                {
                    float rate = vehicle.BrakePressureRates[i];
                    safeRates[i] = IsFinite(rate) ? Mathf.Clamp(rate, 0f, 1.5f) : 0f;
                }
                vehicle.BrakePressureRates = safeRates;
            }

            MainReservoirPressurePa = vehicle.CompressorUpperPressurePa;
            BrakePipePressurePa = vehicle.BpInitialPressurePa;
            EqualizingReservoirPressurePa = vehicle.BpInitialPressurePa;
            BrakeCylinderPressurePa = 0f;
            StraightAirPipePressurePa = 0f;
        }

        private static bool IsFinite(float value)
        {
            return !Single.IsNaN(value) && !Single.IsInfinity(value);
        }

        private static float SanitizePositive(float value, float fallback, float maximum)
        {
            return !IsFinite(value) || value <= 0f || value > maximum
                ? fallback : value;
        }

        private static float SanitizeNonNegative(float value, float fallback, float maximum)
        {
            return !IsFinite(value) || value < 0f || value > maximum
                ? fallback : value;
        }

        /// <summary>
        /// Selects the train direction. Direction changes are interlocked while
        /// the train is moving to avoid an instantaneous reversal of motion.
        /// </summary>
        public bool SetReverser(int position)
        {
            int requested = Mathf.Clamp(position, -1, 1);
            // Moving trains may coast into neutral, but cannot select a
            // direction from neutral or reverse directly into the opposite
            // direction until they have stopped.
            if (requested != ReverserPosition && requested != 0 && SpeedMps > 0.15f)
                return false;
            // Direction selection is interlocked while either platform door is
            // open or completing its closing sequence.
            if (requested != 0 && (!DoorsClosed || DoorsClosing))
                return false;
            ReverserPosition = requested;
            if (ReverserPosition != 0) travelDirection = ReverserPosition;
            else PowerNotch = 0;
            return true;
        }

        /// <summary>Sets the route chainage limit used to stop at its endpoints.</summary>
        public void SetRouteLength(double lengthMeters)
        {
            routeLengthMeters = !Double.IsNaN(lengthMeters) &&
                !Double.IsInfinity(lengthMeters) && lengthMeters > 0.0
                ? lengthMeters : Double.PositiveInfinity;
            DistanceMeters = Math.Max(0.0, Math.Min(DistanceMeters, routeLengthMeters));
        }

        public void SetPower(int notch)
        {
            // Prevent a queued power command from taking effect while doors are
            // open or still completing their configured closing animation/time.
            if (EmergencyBrakeApplied || !DoorsClosed || DoorsClosing ||
                ReverserPosition == 0)
            {
                PowerNotch = 0;
                return;
            }
            PowerNotch = Mathf.Clamp(notch, 0, vehicle.PowerNotches);
            if (PowerNotch > 0) BrakeNotch = 0;
        }

        public void SetBrake(int notch)
        {
            BrakeNotch = Mathf.Clamp(notch, 0, vehicle.BrakeNotches);
            if (BrakeNotch > 0) PowerNotch = 0;
        }

        /// <summary>
        /// Applies or releases the emergency-brake command. Emergency pressure is
        /// derived from the selected vehicle's PressureRates when an emergency entry exists.
        /// </summary>
        public void SetEmergencyBrake(bool applied)
        {
            EmergencyBrakeApplied = applied;
            if (applied) PowerNotch = 0;
        }

        /// <summary>Sets the automatic service-brake request (0..1).</summary>
        public void SetAutomaticBrakeRatio(float ratio)
        {
            AutomaticBrakeRatio = IsFinite(ratio) ? Mathf.Clamp01(ratio) : 0f;
            if (AutomaticBrakeRatio > 0f) PowerNotch = 0;
        }

        /// <summary>Controls one platform side: -1 left, +1 right, 0 both.</summary>
        public bool SetDoorSideClosed(int side, bool closed)
        {
            if (side < -1 || side > 1) return false;
            if (side == 0)
            {
                if (!closed && !CanOpenDoors()) return false;
                SetSingleDoorSideClosed(-1, closed);
                SetSingleDoorSideClosed(1, closed);
                return true;
            }

            if (!closed && !CanOpenDoors()) return false;
            SetSingleDoorSideClosed(side, closed);
            return true;
        }

        /// <summary>Compatibility wrapper that controls both sides together.</summary>
        public bool SetDoorsClosed(bool closed)
        {
            return SetDoorSideClosed(0, closed);
        }

        private bool CanOpenDoors()
        {
            // Door opening requires a stopped train and established brake pressure.
            const float minimumDoorBrakePressureRatio = 0.625f;
            return SpeedMps <= 0.15f &&
                ServiceBrakePressureRatio >= minimumDoorBrakePressureRatio;
        }

        private void SetSingleDoorSideClosed(int side, bool closed)
        {
            if (side < 0)
            {
                if (closed)
                {
                    if (LeftDoorsClosed || LeftDoorsClosing) return;
                    LeftDoorsClosing = true;
                    LeftDoorCloseRemainingSeconds = vehicle.DoorCloseTimeSeconds;
                    if (LeftDoorCloseRemainingSeconds <= 0f)
                    {
                        LeftDoorsClosing = false;
                        LeftDoorsClosed = true;
                    }
                }
                else
                {
                    LeftDoorsClosing = false;
                    LeftDoorCloseRemainingSeconds = 0f;
                    LeftDoorsClosed = false;
                }
            }
            else
            {
                if (closed)
                {
                    if (RightDoorsClosed || RightDoorsClosing) return;
                    RightDoorsClosing = true;
                    RightDoorCloseRemainingSeconds = vehicle.DoorCloseTimeSeconds;
                    if (RightDoorCloseRemainingSeconds <= 0f)
                    {
                        RightDoorsClosing = false;
                        RightDoorsClosed = true;
                    }
                }
                else
                {
                    RightDoorsClosing = false;
                    RightDoorCloseRemainingSeconds = 0f;
                    RightDoorsClosed = false;
                }
            }

            if (closed) PowerNotch = 0;
        }

        public void Step(float deltaTime, float gradePermille, float speedLimitKmh)
        {
            // Split a rendered frame into small physics steps. Previously deltaTime
            // was clamped to 0.05 s, which silently discarded elapsed time on slower
            // Android devices and made the train run slower at low frame rates.
            // Unity reports zero delta time while paused or when a frame is not
            // advancing. Do not manufacture a minimum step in that case: doing so
            // would let the train creep forward while the simulation is paused.
            if (IsFinite(deltaTime) && deltaTime <= 0f)
                return;

            // A non-finite frame duration is treated as a small fallback tick;
            // unusually long stalls are capped to avoid a large unstable catch-up.
            float remaining = IsFinite(deltaTime)
                ? Mathf.Min(deltaTime, 0.25f) : 0.02f;
            while (remaining > 0f)
            {
                float step = Mathf.Min(remaining, 0.05f);
                StepFixed(step, gradePermille, speedLimitKmh);
                remaining -= step;
            }
        }

        private float GetPressureRateForNotch(int notch)
        {
            if (vehicle.BrakePressureRates == null || vehicle.BrakePressureRates.Length == 0)
                return (float)Mathf.Clamp(notch, 0, vehicle.BrakeNotches) /
                    Mathf.Max(1, vehicle.BrakeNotches);
            int index = Mathf.Clamp(notch, 0, vehicle.BrakePressureRates.Length - 1);
            return MathfClamp01Extended(vehicle.BrakePressureRates[index]);
        }

        private static float MathfClamp01Extended(float value)
        {
            return Mathf.Clamp(value, 0f, 1.5f);
        }

        private void UpdateAirBrakeSystem(float dt, float manualRatio,
            float automaticRatio, float minimumHoldRatio, bool emergency)
        {
            float emergencyRatio = 1f;
            if (emergency && vehicle.BrakePressureRates != null &&
                vehicle.BrakePressureRates.Length > vehicle.BrakeNotches + 1)
                emergencyRatio = MathfClamp01Extended(
                    vehicle.BrakePressureRates[vehicle.BrakePressureRates.Length - 1]);

            manualRatio = MathfClamp01Extended(manualRatio);
            if (emergency)
            {
                requestedBrakePressureRatio = manualRatio;
                delayedBrakePressureRatio = emergencyRatio;
                brakeLeverDelayRemainingSeconds = 0f;
            }
            else
            {
                // The cab lever delay applies to manual handle changes, not to
                // continuously varying automatic station/speed-protection requests.
                if (previousEmergencyBrakeApplied ||
                    Mathf.Abs(manualRatio - requestedBrakePressureRatio) > 0.0001f)
                {
                    requestedBrakePressureRatio = manualRatio;
                    brakeLeverDelayRemainingSeconds = vehicle.BrakeLeverDelaySeconds;
                    if (brakeLeverDelayRemainingSeconds <= 0f)
                        delayedBrakePressureRatio = requestedBrakePressureRatio;
                }
                if (brakeLeverDelayRemainingSeconds > 0f)
                {
                    brakeLeverDelayRemainingSeconds = Mathf.Max(
                        0f, brakeLeverDelayRemainingSeconds - dt);
                    if (brakeLeverDelayRemainingSeconds <= 0f)
                        delayedBrakePressureRatio = requestedBrakePressureRatio;
                }
            }
            previousEmergencyBrakeApplied = emergency;

            float command = Mathf.Max(
                Mathf.Clamp(delayedBrakePressureRatio, 0f, 1.5f),
                Mathf.Clamp01(automaticRatio),
                Mathf.Clamp01(minimumHoldRatio));
            if (emergency) command = emergencyRatio;
            string type = (vehicle.BrakeSystemType ?? String.Empty).Trim();
            bool straightAir = String.Equals(type, "Smee", StringComparison.OrdinalIgnoreCase);
            bool automaticAir = String.Equals(type, "Cl", StringComparison.OrdinalIgnoreCase);

            // The main reservoir charges independently and stops at the configured upper limit.
            if (MainReservoirPressurePa < vehicle.CompressorLowerPressurePa)
            {
                MainReservoirPressurePa = Mathf.Min(vehicle.CompressorUpperPressurePa,
                    MainReservoirPressurePa + vehicle.CompressorCompressionSpeedPaPerSecond * dt);
            }

            if (straightAir)
            {
                float sapTarget = command * vehicle.MaximumBrakePressurePa;
                StraightAirPipePressurePa = MovePressureWithReservoir(
                    StraightAirPipePressurePa, sapTarget,
                    vehicle.SapApplySpeed, vehicle.SapReleaseSpeed, vehicle.SapVolumeRatio, dt);
                float cylinderTarget = Mathf.Clamp(
                    (StraightAirPipePressurePa - vehicle.SapBcOffsetPa) * vehicle.SapBcRatio,
                    0f, vehicle.MaximumBrakePressurePa * 1.5f);
                BrakeCylinderPressurePa = MoveBrakeCylinderPressure(
                    BrakeCylinderPressurePa, cylinderTarget, dt);
                BrakePipePressurePa = MovePressureWithReservoir(BrakePipePressurePa,
                    vehicle.BpInitialPressurePa, vehicle.BpApplySpeed,
                    vehicle.BpReleaseSpeed, vehicle.BpVolumeRatio, dt);
                EqualizingReservoirPressurePa = BrakePipePressurePa;
            }
            else if (automaticAir)
            {
                float erTarget = Mathf.Max(0f,
                    vehicle.BpInitialPressurePa - command * vehicle.MaximumBrakePressurePa);
                float erReleaseSpeed = emergency ? vehicle.ErRapidReleaseSpeed : vehicle.ErReleaseSpeed;
                EqualizingReservoirPressurePa = MovePressureWithReservoir(
                    EqualizingReservoirPressurePa, erTarget,
                    vehicle.ErApplySpeed, erReleaseSpeed, vehicle.ErVolumeRatio, dt);

                float bpReleaseSpeed = emergency ? vehicle.BpRapidReleaseSpeed : vehicle.BpReleaseSpeed;
                BrakePipePressurePa = MovePressureWithReservoir(
                    BrakePipePressurePa, EqualizingReservoirPressurePa,
                    vehicle.BpApplySpeed, bpReleaseSpeed, vehicle.BpVolumeRatio, dt);

                float cylinderTarget = Mathf.Clamp(
                    vehicle.BpInitialPressurePa - BrakePipePressurePa,
                    0f, vehicle.MaximumBrakePressurePa * 1.5f);
                BrakeCylinderPressurePa = MoveBrakeCylinderPressure(
                    BrakeCylinderPressurePa, cylinderTarget, dt);
                StraightAirPipePressurePa = 0f;
            }
            else
            {
                // Ecb is the default electric-command air-brake mode. BP and ER remain
                // charged while the electric command directly controls brake-cylinder pressure.
                float cylinderTarget = Mathf.Clamp(command * vehicle.MaximumBrakePressurePa,
                    0f, vehicle.MaximumBrakePressurePa * 1.5f);
                BrakeCylinderPressurePa = MoveBrakeCylinderPressure(
                    BrakeCylinderPressurePa, cylinderTarget, dt);
                BrakePipePressurePa = MovePressureWithReservoir(BrakePipePressurePa,
                    vehicle.BpInitialPressurePa, vehicle.BpApplySpeed,
                    vehicle.BpReleaseSpeed, vehicle.BpVolumeRatio, dt);
                EqualizingReservoirPressurePa = BrakePipePressurePa;
                StraightAirPipePressurePa = 0f;
            }

            // Existing train-force calculations use a normalized service-brake ratio;
            // now derive it from the simulated brake-cylinder pressure in pascals.
            ServiceBrakePressureRatio = Mathf.Clamp(
                BrakeCylinderPressurePa / Mathf.Max(1f, vehicle.MaximumBrakePressurePa), 0f, 1.5f);

        }

        private float MoveBrakeCylinderPressure(float currentPa, float targetPa, float dt)
        {
            float difference = targetPa - currentPa;
            if (difference > 0f)
            {
                brakeCylinderReleasing = false;
                if (!brakeCylinderApplying && difference > vehicle.BcApplyStartPa)
                    brakeCylinderApplying = true;
                if (brakeCylinderApplying && difference <= vehicle.BcApplyStopPa)
                    brakeCylinderApplying = false;
                if (!brakeCylinderApplying) return currentPa;
                return MovePressureWithReservoir(currentPa, targetPa,
                    vehicle.BcApplySpeed, vehicle.BcReleaseSpeed, vehicle.BcVolumeRatio, dt);
            }

            if (difference < 0f)
            {
                brakeCylinderApplying = false;
                float releaseDifference = -difference;
                if (!brakeCylinderReleasing && releaseDifference > vehicle.BcReleaseStartPa)
                    brakeCylinderReleasing = true;
                if (brakeCylinderReleasing && releaseDifference <= vehicle.BcReleaseStopPa)
                    brakeCylinderReleasing = false;
                if (!brakeCylinderReleasing) return currentPa;
                return MovePressureWithReservoir(currentPa, targetPa,
                    vehicle.BcApplySpeed, vehicle.BcReleaseSpeed, vehicle.BcVolumeRatio, dt);
            }

            brakeCylinderApplying = false;
            brakeCylinderReleasing = false;
            return currentPa;
        }

        private float MovePressureWithReservoir(float currentPa, float targetPa,
            float applySpeed, float releaseSpeed, float volumeRatio, float dt)
        {
            float oldPa = Mathf.Max(0f, currentPa);
            float target = Mathf.Max(0f, targetPa);
            float rate = target >= oldPa ? applySpeed : releaseSpeed;
            float currentRoot = Mathf.Sqrt(oldPa);
            float targetRoot = Mathf.Sqrt(target);
            float nextRoot = Mathf.MoveTowards(currentRoot, targetRoot,
                Mathf.Max(0f, rate) * Mathf.Max(0f, dt));
            float nextPa = nextRoot * nextRoot;
            if (nextPa > oldPa)
            {
                float consumedPa = (nextPa - oldPa) / Mathf.Max(1f, volumeRatio);
                MainReservoirPressurePa = Mathf.Max(0f, MainReservoirPressurePa - consumedPa);
            }
            return nextPa;
        }

        private void StepFixed(float dt, float gradePermille, float speedLimitKmh)
        {
            if (LeftDoorsClosing)
            {
                LeftDoorCloseRemainingSeconds = Mathf.Max(0f,
                    LeftDoorCloseRemainingSeconds - dt);
                if (LeftDoorCloseRemainingSeconds <= 0f)
                {
                    LeftDoorsClosing = false;
                    LeftDoorsClosed = true;
                }
            }
            if (RightDoorsClosing)
            {
                RightDoorCloseRemainingSeconds = Mathf.Max(0f,
                    RightDoorCloseRemainingSeconds - dt);
                if (RightDoorCloseRemainingSeconds <= 0f)
                {
                    RightDoorsClosing = false;
                    RightDoorsClosed = true;
                }
            }

            if (!IsFinite(gradePermille)) gradePermille = 0f;
            gradePermille = Mathf.Clamp(gradePermille, -100f, 100f);
            CurrentSpeedLimitKmh = !IsFinite(speedLimitKmh)
                ? 120f : Mathf.Clamp(speedLimitKmh, 1f, 1000f);
            OverspeedKmh = Mathf.Max(0f, SpeedMps * 3.6f - CurrentSpeedLimitKmh);
            IsOverspeed = OverspeedKmh > 0.5f;
            float powerRatio = EmergencyBrakeApplied || ReverserPosition == 0 ? 0f :
                (float)PowerNotch / Mathf.Max(1, vehicle.PowerNotches);
            float manualBrakeRatio = GetPressureRateForNotch(BrakeNotch);
            float doorHoldRatio = DoorsClosed ? 0f : 0.7f;
            // Automatic braking and door interlocks bypass the manual lever delay.
            UpdateAirBrakeSystem(dt, manualBrakeRatio, AutomaticBrakeRatio,
                doorHoldRatio, EmergencyBrakeApplied);
            float brakeRatio = ServiceBrakePressureRatio;
            float speedKmh = SpeedMps * 3.6f;
            // A performance table's first characteristic curve can contain a
            // non-zero value. A zero handle command must nevertheless produce no
            // tractive or electric-braking effort; do not evaluate the table at
            // normalized step zero and accidentally apply its first curve.
            float tractionPerMotor = powerRatio <= 0f ? 0f :
                (vehicle.TractiveForceCurve != null
                    ? vehicle.TractiveForceCurve.Evaluate(speedKmh, powerRatio)
                    : vehicle.MaximumTractiveEffortN * powerRatio *
                        (1f - Mathf.Clamp01(SpeedMps / vehicle.MaximumSpeedMps) * 0.75f));
            float brakePerMotor = brakeRatio <= 0f ? 0f :
                (vehicle.ElectricBrakeForceCurve != null
                    ? vehicle.ElectricBrakeForceCurve.Evaluate(speedKmh, brakeRatio)
                    : vehicle.MaximumServiceBrakeForceN * brakeRatio);
            // A trailer-only consist has no traction motors. Keep zero here rather
            // than silently treating it as a single powered car.
            float motorCount = Mathf.Clamp(vehicle.MotorcarCount, 0, 100);
            float traction = tractionPerMotor * motorCount;
            // The BVE Brake/Force table describes the electric-brake characteristic.
            // Pneumatic service braking is driven separately by the simulated BC pressure;
            // retain that force floor when the electric-brake curve tapers at low speed.
            float brake = Mathf.Max(vehicle.MaximumServiceBrakeForceN * brakeRatio,
                brakePerMotor * motorCount);
            if (EmergencyBrakeApplied)
                brake = Mathf.Max(brake, vehicle.MaximumServiceBrakeForceN * ServiceBrakePressureRatio);
            if (!DoorsClosed)
            {
                traction = 0f;
                brake = Mathf.Max(brake, vehicle.MaximumServiceBrakeForceN * 0.7f);
            }
            float resistance = vehicle.RollingResistanceN + vehicle.SpeedResistanceNsPerM * SpeedMps;
            float gradeForce = vehicle.MassKg * 9.80665f * gradePermille / 1000f;
            // Grade is defined in route-forward coordinates. In reverse travel,
            // its component along the train's direction changes sign.
            float direction = travelDirection;
            float force = traction - brake - resistance - gradeForce * direction;
            if (!IsFinite(force)) force = 0f;
            // Rotating wheelsets and motors increase the inertial load during
            // acceleration/deceleration without changing gravitational grade force.
            float acceleration = Mathf.Clamp(
                force / Mathf.Max(1f, vehicle.EffectiveInertialMassKg), -1.2f, 1.0f);
            if (!IsFinite(acceleration)) acceleration = 0f;
            float nextSpeed = Mathf.Max(0, SpeedMps + acceleration * dt);
            // A route speed limit is a driving restriction, not an automatic speed
            // governor. Keep the vehicle's physical maximum here; overspeed protection
            // belongs to signal/ATS runtime systems and must apply an explicit brake.
            nextSpeed = Mathf.Min(nextSpeed, vehicle.MaximumSpeedMps);
            double nextDistance = DistanceMeters +
                direction * (SpeedMps + nextSpeed) * 0.5f * dt;
            if (nextDistance < 0.0)
            {
                nextDistance = 0.0;
                nextSpeed = 0f;
            }
            else if (nextDistance > routeLengthMeters)
            {
                nextDistance = routeLengthMeters;
                nextSpeed = 0f;
            }
            DistanceMeters = nextDistance;
            SpeedMps = nextSpeed;
            AccelerationMps2 = acceleration;
        }
    }
}
