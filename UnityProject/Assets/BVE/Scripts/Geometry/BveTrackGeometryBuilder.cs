using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BVE.Unity.Core;

namespace BVE.Unity.Geometry
{
    /// <summary>
    /// Converts the supported BVE Map alignment commands into the runtime geometry model.
    /// Handles the main-track Curve and Gradient command families. Other-track positioning,
    /// branch geometry and plugin-defined commands remain separate follow-up work.
    /// </summary>
    public static class BveTrackGeometryBuilder
    {
        private static readonly Regex NumberPattern = new Regex(
            @"[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?",
            RegexOptions.Compiled);

        public static BveTrackGeometry Build(BveRouteDocument route, double integrationStep = 0.25)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));

            List<BveRouteEvent> orderedEvents = OrderEvents(route.Events);
            var horizontal = new List<BveTrackGeometry.HorizontalElement>();
            var grades = new List<BveTrackGeometry.ProfileElement>();
            var cants = new List<BveTrackGeometry.ProfileElement>();
            var gauges = new List<BveTrackGeometry.ProfileElement>();

            BuildGaugeProfiles(orderedEvents, route.LengthMeters, gauges);
            BuildCurves(orderedEvents, route.LengthMeters, horizontal, cants);
            BuildGradients(orderedEvents, route.LengthMeters, grades);

            return new BveTrackGeometry(horizontal, grades, cants, integrationStep, gauges);
        }

        // Order by chainage while preserving source order for commands at the same
        // chainage. Included map files can contribute events out of parse order.
        private static List<BveRouteEvent> OrderEvents(IEnumerable<BveRouteEvent> events)
        {
            return (events ?? Enumerable.Empty<BveRouteEvent>())
                .Where(item => item != null)
                .OrderBy(item => item.DistanceMeters)
                .ToList();
        }

        /// <summary>
        /// Builds independent alignment models for every explicitly referenced BVE Track[index].
        /// Unqualified Curve/Gradient commands belong to Track 0. Track indices are retained
        /// independently so a later switch/branch resolver can position and connect them.
        /// </summary>
        public static SortedDictionary<string, BveTrackGeometry> BuildAll(
            BveRouteDocument route, double integrationStep = 0.25)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));

            var keys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "0" };
            List<BveRouteEvent> orderedEvents = OrderEvents(route.Events);
            foreach (BveRouteEvent item in orderedEvents)
            {
                string key;
                if (TryGetTrackKey(item.Command, out key)) keys.Add(key);
            }

            var result = new SortedDictionary<string, BveTrackGeometry>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in keys)
            {
                var trackRoute = new BveRouteDocument { Title = route.Title, LengthMeters = route.LengthMeters };
                var lateral = new List<BveTrackGeometry.ProfileElement>();
                var vertical = new List<BveTrackGeometry.ProfileElement>();
                var trackCants = new List<BveTrackGeometry.ProfileElement>();
                double currentTrackCant = 0.0;
                int trackCantFunction = 0;
                var trackGauges = new List<BveTrackGeometry.ProfileElement>();
                var trackGaugeEvents = new List<BveRouteEvent>();
                foreach (BveRouteEvent item in orderedEvents)
                {
                    string eventKey;
                    bool explicitTrack = TryGetTrackKey(item.Command, out eventKey);
                    // Main-track Curve/Gradient commands define the reference alignment
                    // for every secondary track. Only explicitly keyed commands are filtered.
                    if (explicitTrack && !String.Equals(eventKey, key, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string normalizedCommand = explicitTrack
                        ? TrackPrefix.Replace(item.Command ?? String.Empty, String.Empty)
                        : item.Command;
                    string normalizedArguments = explicitTrack
                        ? TrackPrefix.Replace(item.Arguments ?? String.Empty, String.Empty)
                        : item.Arguments;

                    if (explicitTrack)
                    {
                        BuildTrackPositionEvent(normalizedCommand, normalizedArguments,
                            item.DistanceMeters, lateral, vertical);
                        BuildTrackCantEvent(normalizedCommand, normalizedArguments,
                            item.DistanceMeters, trackCants, ref currentTrackCant,
                            ref trackCantFunction);
                        if (IsTrackGaugeCommand(normalizedCommand))
                            trackGaugeEvents.Add(new BveRouteEvent {
                                DistanceMeters = item.DistanceMeters,
                                Command = normalizedCommand,
                                Arguments = normalizedArguments,
                                SourceFile = item.SourceFile,
                                SourceLine = item.SourceLine,
                                Category = item.Category
                            });
                    }

                    if (!explicitTrack || IsAlignmentCommand(normalizedCommand))
                    {
                        trackRoute.Events.Add(new BveRouteEvent {
                            DistanceMeters = item.DistanceMeters,
                            Command = normalizedCommand,
                            Arguments = normalizedArguments,
                            SourceFile = item.SourceFile,
                            SourceLine = item.SourceLine,
                            Category = item.Category
                        });
                    }
                }

                BuildTrackGaugeProfiles(trackGaugeEvents, route.LengthMeters, trackGauges);
                result.Add(key, Build(trackRoute, integrationStep, lateral, vertical,
                    trackCants, trackGauges));
            }
            return result;
        }

        private static readonly Regex TrackPrefix = new Regex(
            @"^Track\s*\[\s*(?:'([^']+)'|""([^""]+)""|([A-Za-z0-9_+-]+))\s*\]\s*\.",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TrackKeyPattern = new Regex(
            @"Track\s*\[\s*(?:'([^']+)'|""([^""]+)""|([A-Za-z0-9_+-]+))\s*\]\s*\.",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static bool TryGetTrackKey(string command, out string key)
        {
            key = null;
            if (String.IsNullOrEmpty(command)) return false;
            Match match = TrackKeyPattern.Match(command.Trim());
            if (!match.Success) return false;
            key = match.Groups[1].Success ? match.Groups[1].Value :
                match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
            return !String.IsNullOrWhiteSpace(key);
        }

        private static bool IsAlignmentCommand(string command)
        {
            string name = (command ?? String.Empty).Trim().ToLowerInvariant();
            return name.StartsWith("curve.") || name.StartsWith("gradient.");
        }

        private static bool BuildTrackPositionEvent(string command, string arguments, double distance,
            List<BveTrackGeometry.ProfileElement> lateral,
            List<BveTrackGeometry.ProfileElement> vertical)
        {
            string name = (command ?? String.Empty).Trim().ToLowerInvariant();
            if (name != "position" && name != "x.interpolate" && name != "y.interpolate")
                return false;

            List<double> args = ReadArguments(arguments);
            double x = lateral.Count == 0 ? 0.0 : lateral[lateral.Count - 1].EndValue;
            double y = vertical.Count == 0 ? 0.0 : vertical[vertical.Count - 1].EndValue;
            if (name == "position")
            {
                // BVE Position defaults omitted coordinates to zero; X/Y.Interpolate
                // instead retain the previous value when their coordinate is omitted.
                x = args.Count > 0 ? args[0] : 0.0;
                y = args.Count > 1 ? args[1] : 0.0;
            }
            else if (name == "x.interpolate")
            {
                if (args.Count > 0) x = args[0];
            }
            else if (args.Count > 0) y = args[0];

            if (name == "position")
            {
                // Position is an instantaneous placement command, not a transition.
                SetOffsetProfileImmediately(lateral, distance, x);
                SetOffsetProfileImmediately(vertical, distance, y);
            }
            else
            {
                ReplaceOffsetProfile(lateral, distance, x);
                ReplaceOffsetProfile(vertical, distance, y);
            }
            return true;
        }

        private static void BuildTrackCantEvent(string command, string arguments, double distance,
            List<BveTrackGeometry.ProfileElement> cants, ref double currentCant,
            ref int interpolationFunction)
        {
            string name = (command ?? String.Empty).Trim().ToLowerInvariant();
            List<double> args = ReadArguments(arguments);

            if (name == "cant.setfunction")
            {
                if (args.Count > 0)
                {
                    int selected = (int)Math.Round(args[0]);
                    if (selected == 0 || selected == 1)
                        interpolationFunction = selected;
                }
                return;
            }

            if (name != "cant.interpolate" && name != "cant") return;
            double target = args.Count > 0 ? args[0] : currentCant;
            double start = cants.Count == 0 ? 0.0 : cants[cants.Count - 1].End;
            double startValue = cants.Count == 0 ? 0.0 : cants[cants.Count - 1].EndValue;

            if (distance > start)
            {
                cants.Add(new BveTrackGeometry.ProfileElement {
                    Start = start,
                    End = distance,
                    StartValue = startValue,
                    EndValue = target,
                    UseHalfSineInterpolation = interpolationFunction == 0
                });
            }
            else
            {
                while (cants.Count > 0 && cants[cants.Count - 1].End > distance)
                    cants.RemoveAt(cants.Count - 1);
                cants.Add(new BveTrackGeometry.ProfileElement {
                    Start = distance,
                    End = distance,
                    StartValue = target,
                    EndValue = target
                });
            }
            currentCant = target;
        }

        private static bool IsTrackGaugeCommand(string command)
        {
            string name = (command ?? String.Empty).Trim().ToLowerInvariant();
            return name == "cant.setgauge" || name == "gauge";
        }

        private static void BuildTrackGaugeProfiles(IEnumerable<BveRouteEvent> events,
            double routeLength, List<BveTrackGeometry.ProfileElement> gauges)
        {
            double currentGauge = 1.067;
            double currentStart = 0.0;
            foreach (BveRouteEvent item in events)
            {
                List<double> args = ReadArguments(item.Arguments);
                if (args.Count == 0 || args[0] <= 0.1 || args[0] > 3.0) continue;

                AddProfileConstant(gauges, currentStart, item.DistanceMeters, currentGauge);
                currentGauge = args[0];
                currentStart = item.DistanceMeters;
            }
            AddProfileConstant(gauges, currentStart, Math.Max(routeLength, currentStart), currentGauge);
        }

        private static void SetOffsetProfileImmediately(
            List<BveTrackGeometry.ProfileElement> profile, double distance, double target)
        {
            if (profile.Count > 0 && distance <= profile[profile.Count - 1].Start)
                profile.RemoveAt(profile.Count - 1);
            while (profile.Count > 0 && profile[profile.Count - 1].End > distance)
                profile.RemoveAt(profile.Count - 1);

            profile.Add(new BveTrackGeometry.ProfileElement {
                Start = distance, End = distance,
                StartValue = target, EndValue = target
            });
        }

        private static void ReplaceOffsetProfile(List<BveTrackGeometry.ProfileElement> profile,
            double distance, double target)
        {
            double startValue = profile.Count == 0 ? 0.0 : profile[profile.Count - 1].EndValue;
            if (profile.Count > 0 && distance <= profile[profile.Count - 1].Start)
                profile.RemoveAt(profile.Count - 1);
            double start = profile.Count == 0 ? 0.0 : profile[profile.Count - 1].End;
            if (distance > start)
                profile.Add(new BveTrackGeometry.ProfileElement {
                    Start = start, End = distance, StartValue = startValue, EndValue = target
                });
            else if (profile.Count == 0)
                profile.Add(new BveTrackGeometry.ProfileElement {
                    Start = 0, End = Math.Max(0.001, distance), StartValue = target, EndValue = target
                });
        }

        private static BveTrackGeometry Build(BveRouteDocument route, double integrationStep,
            IEnumerable<BveTrackGeometry.ProfileElement> lateral,
            IEnumerable<BveTrackGeometry.ProfileElement> vertical,
            IEnumerable<BveTrackGeometry.ProfileElement> trackCants,
            IEnumerable<BveTrackGeometry.ProfileElement> trackGauges)
        {
            var horizontal = new List<BveTrackGeometry.HorizontalElement>();
            var grades = new List<BveTrackGeometry.ProfileElement>();
            var cants = new List<BveTrackGeometry.ProfileElement>();
            var gauges = new List<BveTrackGeometry.ProfileElement>();
            BuildGaugeProfiles(route.Events, route.LengthMeters, gauges);
            BuildCurves(route.Events, route.LengthMeters, horizontal, cants);
            BuildGradients(route.Events, route.LengthMeters, grades);
            cants.AddRange(trackCants);
            gauges.AddRange(trackGauges);
            return new BveTrackGeometry(horizontal, grades, cants, integrationStep,
                gauges, lateral, vertical);
        }

        private static void BuildGaugeProfiles(IEnumerable<BveRouteEvent> events, double routeLength,
            List<BveTrackGeometry.ProfileElement> gauges)
        {
            // BVE's standard-gauge fallback is 1.067 m. Curve.SetGauge changes the
            // gauge from its command chainage onward; each interval is kept explicit.
            double currentGauge = 1.067;
            double currentStart = 0.0;
            foreach (BveRouteEvent item in events)
            {
                string command = (item.Command ?? "").Trim().ToLowerInvariant();
                if (!command.EndsWith("curve.setgauge", StringComparison.Ordinal)) continue;

                List<double> args = ReadArguments(item.Arguments);
                if (args.Count == 0 || args[0] <= 0.1 || args[0] > 3.0) continue;

                AddProfileConstant(gauges, currentStart, item.DistanceMeters, currentGauge);
                currentGauge = args[0];
                currentStart = item.DistanceMeters;
            }

            AddProfileConstant(gauges, currentStart, Math.Max(routeLength, currentStart), currentGauge);
        }

        private static void BuildCurves(IEnumerable<BveRouteEvent> events, double routeLength,
            List<BveTrackGeometry.HorizontalElement> horizontal,
            List<BveTrackGeometry.ProfileElement> cants)
        {
            double currentRadius = 0.0, currentCant = 0.0;
            double currentStart = 0.0;
            double? pendingTransition = null;
            int curveFunction = 0;
            double lastInterpolatedRadius = currentRadius;
            double lastInterpolatedCant = currentCant;

            foreach (BveRouteEvent item in events)
            {
                string command = (item.Command ?? "").Trim().ToLowerInvariant();
                double distance = item.DistanceMeters;

                if (command.EndsWith("curve.setfunction", StringComparison.Ordinal))
                {
                    List<double> functionArgs = ReadArguments(item.Arguments);
                    if (functionArgs.Count > 0)
                    {
                        int selected = (int)Math.Round(functionArgs[0]);
                        if (selected == 0 || selected == 1) curveFunction = selected;
                    }
                }
                else if (command.EndsWith("curve.begintransition", StringComparison.Ordinal))
                {
                    AddHorizontalConstant(horizontal, currentStart, distance, currentRadius);
                    AddProfileConstant(cants, currentStart, distance, currentCant);
                    pendingTransition = distance;
                    currentStart = distance;
                }
                else if (command.EndsWith("curve.begin", StringComparison.Ordinal) ||
                         command.EndsWith("curve.begincircular", StringComparison.Ordinal) ||
                         command.EndsWith("curve.change", StringComparison.Ordinal))
                {
                    List<double> args = ReadArguments(item.Arguments);
                    double radius = args.Count > 0 ? args[0] : 0.0;
                    double cant = args.Count > 1 ? args[1] : 0.0;

                    if (pendingTransition.HasValue)
                    {
                        AddHorizontalTransition(horizontal, pendingTransition.Value, distance,
                            currentRadius, radius, curveFunction);
                        AddProfileTransition(cants, pendingTransition.Value, distance,
                            currentCant, cant, curveFunction);
                    }
                    else
                    {
                        AddHorizontalConstant(horizontal, currentStart, distance, currentRadius);
                        AddProfileConstant(cants, currentStart, distance, currentCant);
                    }
                    currentRadius = radius;
                    currentCant = cant;
                    lastInterpolatedRadius = radius;
                    lastInterpolatedCant = cant;
                    currentStart = distance;
                    pendingTransition = null;
                }
                else if (command.EndsWith("curve.interpolate", StringComparison.Ordinal))
                {
                    List<double> args = ReadArguments(item.Arguments);
                    double nextRadius = args.Count > 0 ? args[0] : lastInterpolatedRadius;
                    double nextCant = args.Count > 1 ? args[1] : lastInterpolatedCant;
                    AddHorizontalTransition(horizontal, currentStart, distance,
                        currentRadius, nextRadius, curveFunction);
                    AddProfileTransition(cants, currentStart, distance,
                        currentCant, nextCant, curveFunction);
                    currentRadius = nextRadius;
                    currentCant = nextCant;
                    lastInterpolatedRadius = nextRadius;
                    lastInterpolatedCant = nextCant;
                    currentStart = distance;
                    pendingTransition = null;
                }
                else if (command.EndsWith("curve.end", StringComparison.Ordinal))
                {
                    if (pendingTransition.HasValue)
                    {
                        AddHorizontalTransition(horizontal, pendingTransition.Value, distance,
                            currentRadius, 0.0, curveFunction);
                        AddProfileTransition(cants, pendingTransition.Value, distance,
                            currentCant, 0.0, curveFunction);
                    }
                    else
                    {
                        AddHorizontalConstant(horizontal, currentStart, distance, currentRadius);
                        AddProfileConstant(cants, currentStart, distance, currentCant);
                    }
                    currentRadius = 0.0;
                    currentCant = 0.0;
                    lastInterpolatedRadius = 0.0;
                    lastInterpolatedCant = 0.0;
                    currentStart = distance;
                    pendingTransition = null;
                }
            }

            double end = Math.Max(routeLength, currentStart);
            if (pendingTransition.HasValue)
            {
                // An incomplete transition is retained as a diagnostic-free constant state
                // rather than inventing an end point beyond the available route.
                AddHorizontalConstant(horizontal, pendingTransition.Value, end, currentRadius);
                AddProfileConstant(cants, pendingTransition.Value, end, currentCant);
            }
            else
            {
                AddHorizontalConstant(horizontal, currentStart, end, currentRadius);
                AddProfileConstant(cants, currentStart, end, currentCant);
            }
        }

        private static void BuildGradients(IEnumerable<BveRouteEvent> events, double routeLength,
            List<BveTrackGeometry.ProfileElement> grades)
        {
            double currentGrade = 0.0;
            double currentStart = 0.0;
            double? pendingTransition = null;
            double lastInterpolatedGrade = currentGrade;

            foreach (BveRouteEvent item in events)
            {
                string command = (item.Command ?? "").Trim().ToLowerInvariant();
                double distance = item.DistanceMeters;

                if (command.EndsWith("gradient.begintransition", StringComparison.Ordinal))
                {
                    AddProfileConstant(grades, currentStart, distance, currentGrade);
                    pendingTransition = distance;
                    currentStart = distance;
                }
                else if (command.EndsWith("gradient.beginconst", StringComparison.Ordinal) ||
                         command.EndsWith("gradient.begin", StringComparison.Ordinal))
                {
                    List<double> args = ReadArguments(item.Arguments);
                    double nextGrade = args.Count > 0 ? args[0] : currentGrade;
                    if (pendingTransition.HasValue)
                        AddProfileTransition(grades, pendingTransition.Value, distance,
                            currentGrade, nextGrade, 1);
                    else
                        AddProfileConstant(grades, currentStart, distance, currentGrade);
                    currentGrade = nextGrade;
                    lastInterpolatedGrade = nextGrade;
                    currentStart = distance;
                    pendingTransition = null;
                }
                else if (command.EndsWith("gradient.interpolate", StringComparison.Ordinal))
                {
                    List<double> args = ReadArguments(item.Arguments);
                    double nextGrade = args.Count > 0 ? args[0] : lastInterpolatedGrade;
                    AddProfileTransition(grades, currentStart, distance,
                        currentGrade, nextGrade, 1);
                    currentGrade = nextGrade;
                    lastInterpolatedGrade = nextGrade;
                    currentStart = distance;
                    pendingTransition = null;
                }
                else if (command.EndsWith("gradient.end", StringComparison.Ordinal))
                {
                    if (pendingTransition.HasValue)
                        AddProfileTransition(grades, pendingTransition.Value, distance,
                            currentGrade, 0.0, 1);
                    else
                        AddProfileConstant(grades, currentStart, distance, currentGrade);

                    currentGrade = 0.0;
                    currentStart = distance;
                    pendingTransition = null;
                }
            }

            double end = Math.Max(routeLength, currentStart);
            if (pendingTransition.HasValue)
                AddProfileConstant(grades, pendingTransition.Value, end, currentGrade);
            else
                AddProfileConstant(grades, currentStart, end, currentGrade);
        }

        private static void AddHorizontalConstant(
            List<BveTrackGeometry.HorizontalElement> list, double start, double end, double radius)
        {
            if (end <= start) return;
            list.Add(new BveTrackGeometry.HorizontalElement {
                Start = start, End = end,
                StartRadius = radius, EndRadius = radius,
                TransitionIn = 0, TransitionOut = 0
            });
        }

        private static void AddHorizontalTransition(
            List<BveTrackGeometry.HorizontalElement> list, double start, double end,
            double fromRadius, double toRadius, int function)
        {
            if (end <= start) return;

            // Subdivide the selected BVE transition function into short linear-curvature
            // elements. This keeps the geometry sampler simple while preserving the
            // half-sine (0) or linear (1) transition profile at useful visual precision.
            const int segments = 32;
            double fromCurvature = ToCurvature(fromRadius);
            double toCurvature = ToCurvature(toRadius);
            double length = end - start;
            for (int i = 0; i < segments; i++)
            {
                double t0 = TransitionFactor((double)i / segments, function);
                double t1 = TransitionFactor((double)(i + 1) / segments, function);
                double r0 = RadiusFromCurvature(fromCurvature +
                    (toCurvature - fromCurvature) * t0);
                double r1 = RadiusFromCurvature(fromCurvature +
                    (toCurvature - fromCurvature) * t1);
                double segmentStart = start + length * i / segments;
                double segmentEnd = start + length * (i + 1) / segments;
                list.Add(new BveTrackGeometry.HorizontalElement {
                    Start = segmentStart, End = segmentEnd,
                    StartRadius = r0, EndRadius = r1,
                    TransitionIn = segmentEnd - segmentStart, TransitionOut = 0
                });
            }
        }

        private static void AddProfileConstant(
            List<BveTrackGeometry.ProfileElement> list, double start, double end, double value)
        {
            if (end <= start) return;
            list.Add(new BveTrackGeometry.ProfileElement {
                Start = start, End = end, StartValue = value, EndValue = value
            });
        }

        private static void AddProfileTransition(
            List<BveTrackGeometry.ProfileElement> list, double start, double end,
            double fromValue, double toValue, int function)
        {
            if (end <= start) return;
            const int segments = 32;
            double length = end - start;
            for (int i = 0; i < segments; i++)
            {
                double t0 = TransitionFactor((double)i / segments, function);
                double t1 = TransitionFactor((double)(i + 1) / segments, function);
                list.Add(new BveTrackGeometry.ProfileElement {
                    Start = start + length * i / segments,
                    End = start + length * (i + 1) / segments,
                    StartValue = fromValue + (toValue - fromValue) * t0,
                    EndValue = fromValue + (toValue - fromValue) * t1
                });
            }
        }

        private static double TransitionFactor(double t, int function)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return function == 1 ? t : 0.5 - 0.5 * Math.Cos(Math.PI * t);
        }

        private static double ToCurvature(double radius)
        {
            return Math.Abs(radius) < 1e-12 || Double.IsInfinity(radius) ? 0.0 : 1.0 / radius;
        }

        private static double RadiusFromCurvature(double curvature)
        {
            return Math.Abs(curvature) < 1e-12 ? 0.0 : 1.0 / curvature;
        }

        private static List<double> ReadArguments(string command)
        {
            var values = new List<double>();
            if (String.IsNullOrEmpty(command)) return values;
            int open = command.IndexOf('(');
            int close = command.LastIndexOf(')');
            if (open < 0 || close <= open) return values;

            string body = command.Substring(open + 1, close - open - 1);
            foreach (Match match in NumberPattern.Matches(body))
            {
                double value;
                if (Double.TryParse(match.Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value))
                    values.Add(value);
            }
            return values;
        }
    }
}
