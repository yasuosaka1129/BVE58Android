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

        private readonly BveRouteDocument route;
        private readonly BveTrackGeometry geometry;

        public BveRouteRuntimeProfile(BveRouteDocument route, BveTrackGeometry geometry)
        {
            this.route = route ?? throw new ArgumentNullException(nameof(route));
            this.geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        }

        public float GetGradePermille(double distanceMeters)
        {
            return (float)geometry.GradeAt(Math.Max(0.0, distanceMeters));
        }

        public float GetSpeedLimitKmh(double distanceMeters, float fallbackKmh)
        {
            double distance = Math.Max(0.0, distanceMeters);
            int low = 0;
            int high = route.Events.Count;
            // Upper bound: the last event at this chainage wins, preserving source order.
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (route.Events[middle].DistanceMeters <= distance) low = middle + 1;
                else high = middle;
            }

            for (int i = low - 1; i >= 0; i--)
            {
                BveRouteEvent item = route.Events[i];
                string command = (item.Command ?? String.Empty).Trim();
                if (!command.StartsWith("SpeedLimit.", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (command.EndsWith(".End", StringComparison.OrdinalIgnoreCase))
                    return MathfSafeFallback(fallbackKmh);

                if (command.EndsWith(".Begin", StringComparison.OrdinalIgnoreCase))
                {
                    Match match = NumberPattern.Match(item.Arguments ?? String.Empty);
                    double value;
                    if (match.Success &&
                        Double.TryParse(match.Value, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value) &&
                        !Double.IsNaN(value) && !Double.IsInfinity(value) &&
                        value > 0.0 && value <= 1000.0)
                        return (float)value;
                    return MathfSafeFallback(fallbackKmh);
                }
            }

            return MathfSafeFallback(fallbackKmh);
        }

        private static float MathfSafeFallback(float value)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value)) return 120f;
            return Math.Max(1f, value);
        }
    }
}
