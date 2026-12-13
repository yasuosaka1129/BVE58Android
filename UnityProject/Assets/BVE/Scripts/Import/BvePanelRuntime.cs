using System;
using System.Globalization;
using BVE.Unity.Simulation;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Snapshot of train values currently available to the Unity runtime.
    /// Values not modelled by the simulator are deliberately not fabricated.
    /// </summary>
    [Serializable]
    public sealed class BvePanelRuntimeState
    {
        public double SpeedKmph;
        public int PowerNotch;
        public int BrakeNotch;
        public double BrakeCylinderPressureKpa;
        public double BrakePipePressureKpa;
        public double MainReservoirPressureKpa;
        public double StraightAirPipePressureKpa;
        public double EqualizingReservoirPressureKpa;
        public bool AllDoorsClosed = true;
        public double ElapsedSeconds;

        public static BvePanelRuntimeState FromDynamics(BveTrainDynamics dynamics, double elapsedSeconds)
        {
            if (dynamics == null) return new BvePanelRuntimeState { ElapsedSeconds = elapsedSeconds };
            return new BvePanelRuntimeState
            {
                SpeedKmph = dynamics.SpeedMps * 3.6,
                PowerNotch = dynamics.PowerNotch,
                BrakeNotch = dynamics.BrakeNotch,
                BrakeCylinderPressureKpa = dynamics.BrakeCylinderPressurePa / 1000.0,
                BrakePipePressureKpa = dynamics.BrakePipePressurePa / 1000.0,
                MainReservoirPressureKpa = dynamics.MainReservoirPressurePa / 1000.0,
                StraightAirPipePressureKpa = dynamics.StraightAirPipePressurePa / 1000.0,
                EqualizingReservoirPressureKpa = dynamics.EqualizingReservoirPressurePa / 1000.0,
                AllDoorsClosed = dynamics.DoorsClosed,
                ElapsedSeconds = elapsedSeconds
            };
        }
    }

    /// <summary>
    /// Evaluates BVE panel subjects against a runtime snapshot and converts values
    /// into needle angles, lamp visibility and digital-number frame indices.
    /// This class does not draw textures; rendering consumes these results.
    /// </summary>
    public static class BvePanelRuntime
    {
        public static bool TryGetSubject(string subject, BvePanelRuntimeState state, out double value)
        {
            value = 0.0;
            if (state == null || String.IsNullOrWhiteSpace(subject)) return false;

            string key = subject.Trim().ToLowerInvariant();
            if (key == "true") { value = 1.0; return true; }
            if (key == "kmph") value = state.SpeedKmph;
            else if (key == "power") value = state.PowerNotch;
            else if (key == "brake") value = state.BrakeNotch;
            else if (key == "door") value = state.AllDoorsClosed ? 1.0 : 0.0;
            else if (key == "bc") value = state.BrakeCylinderPressureKpa;
            else if (key == "bp") value = state.BrakePipePressureKpa;
            else if (key == "mr") value = state.MainReservoirPressureKpa;
            else if (key == "sap") value = state.StraightAirPipePressureKpa;
            else if (key == "er") value = state.EqualizingReservoirPressureKpa;
            else if (key == "hour") value = PositiveModulo(state.ElapsedSeconds / 3600.0, 24.0);
            else if (key == "min") value = PositiveModulo(Math.Floor(state.ElapsedSeconds / 60.0), 60.0);
            else if (key == "sec") value = PositiveModulo(Math.Floor(state.ElapsedSeconds), 60.0);
            else
            {
                // BVE digit subjects: kmphd0, kmphd1, kmphd2, etc.
                int digitPosition;
                string baseSubject;
                if (!TrySplitDigitSubject(key, out baseSubject, out digitPosition))
                    return false;

                double baseValue;
                if (!TryGetSubject(baseSubject, state, out baseValue)) return false;
                if (baseValue < 0.0) baseValue = Math.Abs(baseValue);
                double integerValue = Math.Floor(baseValue);
                double divisor = Math.Pow(10.0, digitPosition);
                if (digitPosition > 0 && integerValue < divisor)
                    value = 10.0; // BVE blank/leading-zero frame.
                else
                    value = Math.Floor(integerValue / divisor) % 10.0;
                return true;
            }

            return IsFinite(value);
        }

        public static bool IsPilotLampOn(BvePanelElement element, BvePanelRuntimeState state)
        {
            double value;
            return element != null &&
                element.Type.Equals("PilotLamp", StringComparison.OrdinalIgnoreCase) &&
                TryGetSubject(element.Subject, state, out value) && value != 0.0;
        }

        public static bool TryGetNeedleAngle(BvePanelElement element,
            BvePanelRuntimeState state, out double angle)
        {
            angle = 0.0;
            if (element == null ||
                !element.Type.Equals("Needle", StringComparison.OrdinalIgnoreCase))
                return false;

            double subject, minimum, maximum, initialAngle, lastAngle;
            if (!TryGetSubject(element.Subject, state, out subject) ||
                !TryGetNumber(element, "Minimum", 0.0, out minimum) ||
                !TryGetNumber(element, "Maximum", 100.0, out maximum) ||
                !TryGetNumber(element, "InitialAngle", 0.0, out initialAngle) ||
                !TryGetNumber(element, "LastAngle", 0.0, out lastAngle) ||
                Math.Abs(maximum - minimum) < 0.0000001)
                return false;

            double ratio = (subject - minimum) / (maximum - minimum);
            string stopPin;
            if (element.Values.TryGetValue("StopPin", out stopPin) &&
                stopPin.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                ratio = Clamp01(ratio);

            angle = initialAngle + (lastAngle - initialAngle) * ratio;
            return IsFinite(angle);
        }

        public static bool TryGetDigitalNumberIndex(BvePanelElement element,
            BvePanelRuntimeState state, out int frameIndex)
        {
            frameIndex = -1;
            if (element == null ||
                !element.Type.Equals("DigitalNumber", StringComparison.OrdinalIgnoreCase))
                return false;

            double value;
            if (!TryGetSubject(element.Subject, state, out value) || !IsFinite(value))
                return false;
            if (value < 0.0 || value > Int32.MaxValue) return false;
            frameIndex = (int)Math.Floor(value);
            return true;
        }

        public static bool TryGetDigitalGaugeValue(BvePanelElement element,
            BvePanelRuntimeState state, out double displayValue, out double angle)
        {
            displayValue = 0.0;
            angle = 0.0;
            if (element == null ||
                !element.Type.Equals("DigitalGauge", StringComparison.OrdinalIgnoreCase))
                return false;

            double minimum, maximum, initialAngle, lastAngle;
            if (!TryGetSubject(element.Subject, state, out displayValue) ||
                !TryGetNumber(element, "Minimum", 0.0, out minimum) ||
                !TryGetNumber(element, "Maximum", 100.0, out maximum) ||
                !TryGetNumber(element, "InitialAngle", 0.0, out initialAngle) ||
                !TryGetNumber(element, "LastAngle", 0.0, out lastAngle) ||
                Math.Abs(maximum - minimum) < 0.0000001)
                return false;

            double step;
            if (TryGetNumber(element, "Step", 0.0, out step) && step > 0.0)
                displayValue = minimum + Math.Round((displayValue - minimum) / step) * step;

            double ratio = Clamp01((displayValue - minimum) / (maximum - minimum));
            angle = initialAngle + (lastAngle - initialAngle) * ratio;
            return IsFinite(angle) && IsFinite(displayValue);
        }

        private static bool TryGetNumber(BvePanelElement element, string key,
            double fallback, out double value)
        {
            value = fallback;
            string raw;
            if (!element.Values.TryGetValue(key, out raw)) return true;
            return Double.TryParse(raw, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) && IsFinite(value);
        }

        private static bool TrySplitDigitSubject(string subject,
            out string baseSubject, out int position)
        {
            baseSubject = subject;
            position = 0;
            int marker = subject.LastIndexOf('d');
            if (marker <= 0 || marker == subject.Length - 1) return false;
            string suffix = subject.Substring(marker + 1);
            if (!Int32.TryParse(suffix, NumberStyles.None,
                CultureInfo.InvariantCulture, out position) || position < 0 || position > 8)
                return false;
            baseSubject = subject.Substring(0, marker);
            return true;
        }

        private static double PositiveModulo(double value, double divisor)
        {
            double result = value % divisor;
            return result < 0.0 ? result + divisor : result;
        }

        private static double Clamp01(double value)
        {
            return value < 0.0 ? 0.0 : (value > 1.0 ? 1.0 : value);
        }

        private static bool IsFinite(double value)
        {
            return !Double.IsNaN(value) && !Double.IsInfinity(value);
        }
    }
}
