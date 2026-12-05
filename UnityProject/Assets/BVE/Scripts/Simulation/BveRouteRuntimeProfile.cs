using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using BVE.Unity.Core;
using BVE.Unity.Geometry;

namespace BVE.Unity.Simulation
{
    /// <summary>
    /// Reads the route conditions needed by the prototype train dynamics.
    /// Grade comes from the same profile used to build the track geometry.
    /// Speed limits are applied from the most recent SpeedLimit.Begin/End event.
    /// </summary>
    public sealed class BveStationStopInfo
    {
        public string StationKey;
        public double DistanceMeters;
        public int DoorSide;
        public string DisplayName;
        public string ArrivalTime;
        public string DepartureTime;
        public BveStationTime ParsedArrivalTime;
        public BveStationTime ParsedDepartureTime;
        public double StoppageSeconds;
        public double RearToleranceMeters;
        public double FrontToleranceMeters;
        public bool HasPlatformDoors;
        // Original route event index, used to keep equal-chainage station order deterministic.
        public int SourceOrder;
    }

    /// <summary>
    /// Raw signal/section event retained for the runtime signal system.
    /// This is route metadata only; aspect calculation requires section occupancy.
    /// </summary>
    public sealed class BveRouteSignalEventInfo
    {
        public double DistanceMeters;
        public string Command;
        public string Arguments;
        public BveCommandCategory Category;
        // Preserve map-file order when multiple signal commands share one chainage.
        public int SourceOrder;
    }

    /// <summary>
    /// Parsed BVE Section.Begin / Section.BeginNew boundary.
    /// SignalIndices[n] is the route-defined signal index for a preceding train
    /// occupying the section n blocks ahead. Occupancy and aspect names are resolved
    /// separately; this record deliberately does not invent either.
    /// </summary>
    public sealed class BveRouteBlockSectionInfo
    {
        public double DistanceMeters;
        public string Command;
        public int[] SignalIndices;
        public int SourceOrder;
        public bool StartsNewSection;

        /// <summary>
        /// Resolves the route-defined signal index for a preceding train in the
        /// requested number of sections ahead. Values beyond the configured
        /// range use the final (most distant) entry.
        /// </summary>
        public int GetSignalIndexForPrecedingTrain(int sectionsAhead)
        {
            if (SignalIndices == null || SignalIndices.Length == 0) return 0;
            int index = Math.Max(0, Math.Min(sectionsAhead, SignalIndices.Length - 1));
            return SignalIndices[index];
        }

        /// <summary>Returns the final configured signal index for the clear-ahead case.</summary>
        public int GetClearSignalIndex()
        {
            return SignalIndices == null || SignalIndices.Length == 0
                ? 0 : SignalIndices[SignalIndices.Length - 1];
        }
    }

    public sealed class BveRouteRuntimeProfile
    {
        private static readonly Regex NumberPattern = new Regex(
            @"[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?",
            RegexOptions.Compiled);

        private readonly BveTrackGeometry geometry;
        private readonly double[] speedLimitDistances;
        private readonly float[] speedLimitValues;
        private readonly bool[] speedLimitResets;
        private readonly BveStationStopInfo[] stationStops;
        private readonly BveRouteSignalEventInfo[] signalEvents;
        private readonly BveRouteBlockSectionInfo[] blockSections;
        private static readonly Regex StationPutPattern = new Regex(
            @"(?i)Station\s*\[\s*['""](?<key>[^'""]+)['""]\s*\]\s*\.\s*Put\s*\((?<args>[^)]*)\)",
            RegexOptions.Compiled);

        public BveRouteRuntimeProfile(BveRouteDocument route, BveTrackGeometry geometry)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            this.geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));

            var distances = new System.Collections.Generic.List<double>();
            var values = new System.Collections.Generic.List<float>();
            var resets = new System.Collections.Generic.List<bool>();
            var parsedStations = new List<BveStationStopInfo>();
            var parsedSignals = new List<BveRouteSignalEventInfo>();
            var parsedBlockSections = new List<BveRouteBlockSectionInfo>();
            for (int i = 0; i < route.Events.Count; i++)
            {
                BveRouteEvent item = route.Events[i];
                if ((item.Category == BveCommandCategory.Signal ||
                    item.Category == BveCommandCategory.Section) &&
                    !Double.IsNaN(item.DistanceMeters) &&
                    !Double.IsInfinity(item.DistanceMeters) &&
                    item.DistanceMeters >= 0.0)
                {
                    parsedSignals.Add(new BveRouteSignalEventInfo
                    {
                        DistanceMeters = item.DistanceMeters,
                        Command = item.Command ?? String.Empty,
                        Arguments = item.Arguments ?? String.Empty,
                        Category = item.Category,
                        SourceOrder = i
                    });
                }
                string sectionCommand = (item.Command ?? String.Empty).Trim();
                bool isSectionBegin = sectionCommand.Equals("Section.Begin",
                    StringComparison.OrdinalIgnoreCase);
                bool isSectionBeginNew = sectionCommand.Equals("Section.BeginNew",
                    StringComparison.OrdinalIgnoreCase);
                int[] sectionSignalIndices;
                if ((isSectionBegin || isSectionBeginNew) &&
                    !Double.IsNaN(item.DistanceMeters) &&
                    !Double.IsInfinity(item.DistanceMeters) &&
                    item.DistanceMeters >= 0.0 &&
                    TryParseSectionSignalIndices(item.Arguments, out sectionSignalIndices))
                {
                    parsedBlockSections.Add(new BveRouteBlockSectionInfo
                    {
                        DistanceMeters = item.DistanceMeters,
                        Command = sectionCommand,
                        SignalIndices = sectionSignalIndices,
                        SourceOrder = i,
                        StartsNewSection = isSectionBeginNew
                    });
                }
                if (item.Category == BveCommandCategory.Station ||
                    (item.Command ?? String.Empty).IndexOf("Station[", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Match stationMatch = StationPutPattern.Match(item.Arguments ?? String.Empty);
                    if (stationMatch.Success)
                    {
                        string[] args = stationMatch.Groups["args"].Value.Split(',');
                        double door, rear, front;
                        if (args.Length >= 3 &&
                            Double.TryParse(args[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out door) &&
                            Double.TryParse(args[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rear) &&
                            Double.TryParse(args[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out front) &&
                            !Double.IsNaN(item.DistanceMeters) && !Double.IsInfinity(item.DistanceMeters) &&
                            item.DistanceMeters >= 0.0 &&
                            !Double.IsNaN(door) && !Double.IsInfinity(door) &&
                            !Double.IsNaN(rear) && !Double.IsInfinity(rear) &&
                            !Double.IsNaN(front) && !Double.IsInfinity(front))
                        {
                            string stationKey = stationMatch.Groups["key"].Value.Trim();
                            BveStationListEntry metadata;
                            route.Stations.TryGetValue(stationKey, out metadata);
                            parsedStations.Add(new BveStationStopInfo
                            {
                                StationKey = stationKey,
                                DisplayName = metadata == null ? stationKey : metadata.DisplayName,
                                ArrivalTime = metadata == null ? String.Empty : metadata.ArrivalTime,
                                DepartureTime = metadata == null ? String.Empty : metadata.DepartureTime,
                                ParsedArrivalTime = metadata == null ? new BveStationTime { Kind = BveStationTimeKind.Unspecified } : metadata.ParsedArrivalTime,
                                ParsedDepartureTime = metadata == null ? new BveStationTime { Kind = BveStationTimeKind.Unspecified } : metadata.ParsedDepartureTime,
                                StoppageSeconds = metadata == null ? 0.0 : metadata.StoppageSeconds,
                                DistanceMeters = item.DistanceMeters,
                                DoorSide = door < 0 ? -1 : (door > 0 ? 1 : 0),
                                RearToleranceMeters = Math.Max(0.0, -rear),
                                FrontToleranceMeters = Math.Max(0.0, front),
                                SourceOrder = i
                            });
                        }
                    }
                }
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
            // Runtime lookup uses binary search, so normalize the event arrays by
            // chainage. Preserve source order for events at the same chainage: the
            // last event in the original map file must continue to win.
            var speedOrder = new List<int>(distances.Count);
            for (int i = 0; i < distances.Count; i++) speedOrder.Add(i);
            speedOrder.Sort((a, b) =>
            {
                int byDistance = distances[a].CompareTo(distances[b]);
                return byDistance != 0 ? byDistance : a.CompareTo(b);
            });

            speedLimitDistances = new double[speedOrder.Count];
            speedLimitValues = new float[speedOrder.Count];
            speedLimitResets = new bool[speedOrder.Count];
            for (int i = 0; i < speedOrder.Count; i++)
            {
                int sourceIndex = speedOrder[i];
                speedLimitDistances[i] = distances[sourceIndex];
                speedLimitValues[i] = values[sourceIndex];
                speedLimitResets[i] = resets[sourceIndex];
            }

            // Station approach lookup also expects increasing chainage.
            parsedStations.Sort((a, b) =>
            {
                int byDistance = a.DistanceMeters.CompareTo(b.DistanceMeters);
                return byDistance != 0 ? byDistance : a.SourceOrder.CompareTo(b.SourceOrder);
            });
            stationStops = parsedStations.ToArray();
            // Route events are normally chainage-sorted by the parser. Sort explicitly
            // here as this profile is also consumed by editor tools and future importers.
            parsedSignals.Sort((a, b) =>
            {
                int byDistance = a.DistanceMeters.CompareTo(b.DistanceMeters);
                return byDistance != 0 ? byDistance : a.SourceOrder.CompareTo(b.SourceOrder);
            });
            signalEvents = parsedSignals.ToArray();

            parsedBlockSections.Sort((a, b) =>
            {
                int byDistance = a.DistanceMeters.CompareTo(b.DistanceMeters);
                return byDistance != 0 ? byDistance : a.SourceOrder.CompareTo(b.SourceOrder);
            });
            blockSections = parsedBlockSections.ToArray();
        }

        private static bool TryParseSectionSignalIndices(string commandArguments,
            out int[] signalIndices)
        {
            signalIndices = null;
            if (String.IsNullOrWhiteSpace(commandArguments)) return false;
            string source = commandArguments.Trim();
            int open = source.IndexOf('(');
            int close = source.LastIndexOf(')');
            if (open < 0 || close <= open) return false;

            string body = source.Substring(open + 1, close - open - 1);
            string[] tokens = body.Split(',');
            if (tokens.Length == 0) return false;
            var parsed = new int[tokens.Length];
            for (int i = 0; i < tokens.Length; i++)
            {
                int value;
                if (!Int32.TryParse(tokens[i].Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value) || value < 0)
                    return false;
                parsed[i] = value;
            }
            signalIndices = parsed;
            return true;
        }

        /// <summary>
        /// Gets the most recent parsed Section.Begin boundary at or before the
        /// supplied route distance. Returns false before the first boundary.
        /// </summary>
        public bool TryGetCurrentBlockSection(double trainDistanceMeters,
            out BveRouteBlockSectionInfo section)
        {
            double distance = Math.Max(0.0, trainDistanceMeters);
            int low = 0;
            int high = blockSections.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (blockSections[middle].DistanceMeters <= distance) low = middle + 1;
                else high = middle;
            }

            if (low > 0)
            {
                section = blockSections[low - 1];
                return true;
            }
            section = null;
            return false;
        }

        /// <summary>
        /// Gets the next parsed Section.Begin boundary strictly ahead of the
        /// supplied route distance.
        /// </summary>
        public bool TryGetNextBlockSection(double trainDistanceMeters,
            out BveRouteBlockSectionInfo section)
        {
            double distance = Math.Max(0.0, trainDistanceMeters);
            int low = 0;
            int high = blockSections.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (blockSections[middle].DistanceMeters <= distance) low = middle + 1;
                else high = middle;
            }

            if (low < blockSections.Length)
            {
                section = blockSections[low];
                return true;
            }
            section = null;
            return false;
        }

        /// <summary>
        /// Returns the most recent Signal/Section event at or behind the train.
        /// This exposes route state only; it does not calculate a signal aspect.
        /// </summary>
        public bool TryGetPreviousSignalEvent(double trainDistanceMeters,
            out BveRouteSignalEventInfo signalEvent)
        {
            double distance = Math.Max(0.0, trainDistanceMeters);
            int low = 0;
            int high = signalEvents.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (signalEvents[middle].DistanceMeters <= distance) low = middle + 1;
                else high = middle;
            }

            if (low > 0)
            {
                signalEvent = signalEvents[low - 1];
                return true;
            }
            signalEvent = null;
            return false;
        }

        /// <summary>
        /// Returns the next raw Signal/Section event at or ahead of the train.
        /// Signal aspects are intentionally not inferred here; they depend on block occupancy.
        /// </summary>
        public bool TryGetNextSignalEvent(double trainDistanceMeters,
            out BveRouteSignalEventInfo signalEvent)
        {
            double distance = Math.Max(0.0, trainDistanceMeters);
            int low = 0;
            int high = signalEvents.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (signalEvents[middle].DistanceMeters < distance) low = middle + 1;
                else high = middle;
            }

            if (low < signalEvents.Length)
            {
                signalEvent = signalEvents[low];
                return true;
            }
            signalEvent = null;
            return false;
        }

        public bool TryGetNextStationStop(double trainDistanceMeters, out BveStationStopInfo station)
        {
            double distance = Math.Max(0.0, trainDistanceMeters);
            // Return the next not-yet-cleared station, not only a station whose
            // stopping window currently contains the train. This lets the HUD show
            // the approach distance throughout the preceding station interval.
            for (int i = 0; i < stationStops.Length; i++)
            {
                BveStationStopInfo candidate = stationStops[i];
                double passedStopBoundary = candidate.DistanceMeters + candidate.FrontToleranceMeters;
                if (distance <= passedStopBoundary)
                {
                    station = candidate;
                    return true;
                }
            }
            station = null;
            return false;
        }

        /// <summary>
        /// Marks stations as platform-door equipped using user-supplied station keys or display names.
        /// BVE Map station commands do not provide a universal platform-door flag.
        /// </summary>
        public void SetPlatformDoorStations(string stationNames)
        {
            var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!String.IsNullOrWhiteSpace(stationNames))
            {
                string[] tokens = stationNames.Split(new[] { ',', ';', '\n', '\r' },
                    StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < tokens.Length; i++)
                {
                    string value = tokens[i].Trim();
                    if (value.Length > 0) selected.Add(value);
                }
            }
            for (int i = 0; i < stationStops.Length; i++)
            {
                BveStationStopInfo station = stationStops[i];
                station.HasPlatformDoors = selected.Contains(station.StationKey) ||
                    selected.Contains(station.DisplayName ?? String.Empty);
            }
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

        /// <summary>
        /// Finds the next upcoming speed-limit begin event that is more restrictive
        /// than the speed limit currently applying at the train's position.
        /// </summary>
        public bool TryGetNextLowerSpeedLimit(double trainDistanceMeters,
            float currentLimitKmh, out double limitDistanceMeters, out float nextLimitKmh)
        {
            double distance = Math.Max(0.0, trainDistanceMeters);
            int low = 0;
            int high = speedLimitDistances.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (speedLimitDistances[middle] <= distance) low = middle + 1;
                else high = middle;
            }

            float current = MathfSafeFallback(currentLimitKmh);
            for (int i = low; i < speedLimitDistances.Length; i++)
            {
                if (speedLimitResets[i]) continue;
                float candidate = speedLimitValues[i];
                if (candidate > 0f && candidate < current)
                {
                    limitDistanceMeters = speedLimitDistances[i];
                    nextLimitKmh = candidate;
                    return true;
                }
            }

            limitDistanceMeters = 0.0;
            nextLimitKmh = current;
            return false;
        }

        private static float MathfSafeFallback(float value)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value)) return 120f;
            return Math.Max(1f, value);
        }
    }
}
