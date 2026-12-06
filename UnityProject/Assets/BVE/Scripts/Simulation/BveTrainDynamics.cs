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
        // Parsed metadata only: brake-system-specific pressure semantics are not
        // yet applied to the generic normalized pressure-response prototype.
        public string BrakeSystemType = String.Empty;
        public float MaximumBrakePressurePa = 440000f;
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
        /// Applies or releases the emergency-brake command. This is a prototype
        /// pneumatic-pressure model; vehicle-specific BVE brake-cylinder data is
        /// not yet parsed, so the rates are deliberately generic.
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
            float manualBrakeRatio = (float)BrakeNotch / Mathf.Max(1, vehicle.BrakeNotches);
            float brakeCommandRatio = EmergencyBrakeApplied ? 1f :
                Mathf.Max(manualBrakeRatio, AutomaticBrakeRatio);
            // Keep the train secured while doors are open. Without this interlock,
            // releasing the brake handle could vent the simulated pressure even
            // though the door-open force floor below still prevents traction.
            if (!DoorsClosed)
                brakeCommandRatio = Mathf.Max(brakeCommandRatio, 0.7f);

            // Approximate pneumatic brake-cylinder response instead of applying
            // the handle command instantaneously. Emergency application builds
            // pressure faster; release remains gradual. Rates will later be
            // replaced by parsed vehicle brake-system characteristics.
            float pressureRate = brakeCommandRatio >= ServiceBrakePressureRatio
                ? (EmergencyBrakeApplied ? 3.0f : 1.5f) : 0.8f;
            ServiceBrakePressureRatio = Mathf.MoveTowards(
                ServiceBrakePressureRatio, brakeCommandRatio, pressureRate * dt);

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
            // Until pneumatic brake-system dynamics are implemented, retain the starter
            // service-brake floor rather than allowing a low-speed electric-brake taper
            // to remove all service braking.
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
