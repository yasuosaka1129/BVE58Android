using System;
using System.Globalization;
using System.Text.RegularExpressions;
using BVE.Unity.Core;
using BVE.Unity.Geometry;

namespace BVE.Unity.Simulation
{
    /// <summary>
    /// Reads the route conditions needed by the prototype train dynamics.
    /// Grade comes from the same profile used to build the track geometry.
    /// Speed limits are applied from the most recent SpeedLimit.Begin/End event.
    /// </summary>
    public sealed class BveRouteRuntimeProfile
    {
        private static readonly Regex NumberPattern = new Regex(
            @"[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?",
            RegexOptions.Compiled);

        private readonly BveTrackGeometry geometry;
        private readonly double[] speedLimitDistances;
        private readonly float[] speedLimitValues;
        private readonly bool[] speedLimitResets;

        public BveRouteRuntimeProfile(BveRouteDocument route, BveTrackGeometry geometry)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            this.geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));

            var distances = new System.Collections.Generic.List<double>();
            var values = new System.Collections.Generic.List<float>();
            var resets = new System.Collections.Generic.List<bool>();
            for (int i = 0; i < route.Events.Count; i++)
            {
                BveRouteEvent item = route.Events[i];
                string command = (item.Command ?? String.Empty).Trim();
                if (!command.StartsWith("SpeedLimit.", StringComparison.OrdinalIgnoreCase))
                    continue;

                distances.Add(item.DistanceMeters);
                bool reset = command.EndsWith(".End", StringComparison.OrdinalIgnoreCase);
                resets.Add(reset);
                float limit = 0f;
                if (!reset && command.EndsWith(".Begin", StringComparison.OrdinalIgnoreCase))
                {
                    Match match = NumberPattern.Match(item.Arguments ?? String.Empty);
                    double parsed;
                    if (match.Success &&
                        Double.TryParse(match.Value, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out parsed) &&
                        !Double.IsNaN(parsed) && !Double.IsInfinity(parsed) &&
                        parsed > 0.0 && parsed <= 1000.0)
                        limit = (float)parsed;
                    else
                        reset = true;
                }
                else if (!reset)
                    reset = true;

                values.Add(limit);
                resets[resets.Count - 1] = reset;
            }
            speedLimitDistances = distances.ToArray();
            speedLimitValues = values.ToArray();
            speedLimitResets = resets.ToArray();
        }

        public float GetGradePermille(double distanceMeters)
        {
            return (float)geometry.GradeAt(Math.Max(0.0, distanceMeters));
        }

        public float GetSpeedLimitKmh(double distanceMeters, float fallbackKmh)
        {
            double distance = Math.Max(0.0, distanceMeters);
            int low = 0;
            int high = speedLimitDistances.Length;
            // Upper bound: the last limit event at this chainage wins.
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (speedLimitDistances[middle] <= distance) low = middle + 1;
                else high = middle;
            }

            if (low == 0 || speedLimitResets[low - 1])
                return MathfSafeFallback(fallbackKmh);
            return speedLimitValues[low - 1];
        }

        private static float MathfSafeFallback(float value)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value)) return 120f;
            return Math.Max(1f, value);
        }
    }
}
