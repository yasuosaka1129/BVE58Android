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
    /// Detached, read-only-by-convention station timetable row for management UI.
    /// Clock values retain their parsed BVE time kind; unspecified/pass/terminal
    /// entries are not converted into fabricated clock times.
    /// </summary>
    public sealed class BveRouteStationScheduleEntry
    {
        public string StationKey;
        public string DisplayName;
        public double DistanceMeters;
        public int DoorSide;
        public string ArrivalTime;
        public string DepartureTime;
        public BveStationTime ParsedArrivalTime;
        public BveStationTime ParsedDepartureTime;
        public double StoppageSeconds;
        public bool HasPlatformDoors;

        /// <summary>
        /// Converts this station's arrival clock to elapsed seconds from a service
        /// origin. Clock values that cross midnight are treated as next-day values.
        /// Pass, terminal, unspecified and invalid entries are never treated as clocks.
        /// </summary>
        public bool TryGetArrivalOffsetSeconds(int serviceOriginSecondsSinceMidnight,
            out int offsetSeconds)
        {
            return TryGetClockOffset(ParsedArrivalTime, serviceOriginSecondsSinceMidnight,
                out offsetSeconds);
        }

        /// <summary>Departure counterpart of TryGetArrivalOffsetSeconds.</summary>
        public bool TryGetDepartureOffsetSeconds(int serviceOriginSecondsSinceMidnight,
            out int offsetSeconds)
        {
            return TryGetClockOffset(ParsedDepartureTime, serviceOriginSecondsSinceMidnight,
                out offsetSeconds);
        }

        private static bool TryGetClockOffset(BveStationTime stationTime,
            int serviceOriginSecondsSinceMidnight, out int offsetSeconds)
        {
            offsetSeconds = 0;
            if (stationTime.Kind != BveStationTimeKind.ClockTime ||
                stationTime.SecondsSinceMidnight < 0 ||
                stationTime.SecondsSinceMidnight >= 86400 ||
                serviceOriginSecondsSinceMidnight < 0 ||
                serviceOriginSecondsSinceMidnight >= 86400)
                return false;

            offsetSeconds = stationTime.SecondsSinceMidnight -
                serviceOriginSecondsSinceMidnight;
            if (offsetSeconds < 0) offsetSeconds += 86400;
            return true;
        }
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
    /// Parsed placement of a BVE ground signal. The aspect key is resolved
    /// against the route's Signal.Load list separately from section occupancy.
    /// </summary>
    public sealed class BveRouteSignalPlacementInfo
    {
        public double DistanceMeters;
        public string AspectKey;
        public int SectionOffset;
        public string TrackKey;
        public double X;
        public double Y;
        public double Z;
        public double RotationX;
        public double RotationY;
        public double RotationZ;
        public int Tilt;
        public double Span;
        public int SourceOrder;
        public BveSignalAspectDefinition AspectDefinition;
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
        private readonly BveRouteSignalPlacementInfo[] signalPlacements;
        private readonly BveRouteBlockSectionInfo[] blockSections;
        private static readonly Regex SignalPutPattern = new Regex(
            @"(?i)^\s*Signal\s*\[\s*(?<key>[^\]]+)\s*\]\s*\.\s*Put\s*\((?<args>.*)\)\s*;?\s*$",
            RegexOptions.Compiled | RegexOptions.Singleline);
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
            var parsedSignalPlacements = new List<BveRouteSignalPlacementInfo>();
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
                if (item.Category == BveCommandCategory.Signal &&
                    !Double.IsNaN(item.DistanceMeters) &&
                    !Double.IsInfinity(item.DistanceMeters) &&
                    item.DistanceMeters >= 0.0)
                {
                    BveRouteSignalPlacementInfo placement;
                    if (TryParseSignalPlacement(item.Arguments, item.DistanceMeters, i, out placement))
                    {
                        if (!route.SignalAspects.TryGetValue(placement.AspectKey,
                            out placement.AspectDefinition))
                        {
                            string diagnostic = "Signal placement references an undefined aspect key '" +
                                placement.AspectKey + "' at " + (item.SourceFile ?? "unknown map") +
                                ":" + item.SourceLine + ". Check Signal.Load and the signal aspect list.";
                            if (!route.Diagnostics.Contains(diagnostic))
                                route.Diagnostics.Add(diagnostic);
                        }
                        parsedSignalPlacements.Add(placement);
                    }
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

            parsedSignalPlacements.Sort((a, b) =>
            {
                int byDistance = a.DistanceMeters.CompareTo(b.DistanceMeters);
                return byDistance != 0 ? byDistance : a.SourceOrder.CompareTo(b.SourceOrder);
            });
            signalPlacements = parsedSignalPlacements.ToArray();

            parsedBlockSections.Sort((a, b) =>
            {
                int byDistance = a.DistanceMeters.CompareTo(b.DistanceMeters);
                return byDistance != 0 ? byDistance : a.SourceOrder.CompareTo(b.SourceOrder);
            });
            blockSections = parsedBlockSections.ToArray();

            // Validate every route-defined signal index against the aspect list
            // used by each placed signal. A bad index otherwise silently selects
            // no model at runtime and can make a route appear to have a blank signal.
            for (int i = 0; i < signalPlacements.Length; i++)
            {
                BveRouteSignalPlacementInfo placement = signalPlacements[i];
                if (placement == null || placement.AspectDefinition == null) continue;

                BveRouteBlockSectionInfo section;
                if (!TryGetCurrentBlockSection(placement.DistanceMeters, out section) ||
                    section == null)
                {
                    string missingSection = "Signal '" + placement.AspectKey +
                        "' at " + placement.DistanceMeters.ToString(
                            "0.##", CultureInfo.InvariantCulture) +
                        " m has no preceding Section.Begin boundary.";
                    if (!route.Diagnostics.Contains(missingSection))
                        route.Diagnostics.Add(missingSection);
                    continue;
                }

                int[] indices = section.SignalIndices;
                if (indices == null) continue;
                for (int j = 0; j < indices.Length; j++)
                {
                    int signalIndex = indices[j];
                    if (signalIndex >= 0 &&
                        signalIndex < placement.AspectDefinition.StructureKeys.Count &&
                        !String.IsNullOrWhiteSpace(
                            placement.AspectDefinition.GetStructureKey(signalIndex)))
                        continue;

                    string invalidIndex = "Section signal index " + signalIndex +
                        " at " + section.DistanceMeters.ToString(
                            "0.##", CultureInfo.InvariantCulture) +
                        " m is not defined by Signal.Load key '" +
                        placement.AspectKey + "'.";
                    if (!route.Diagnostics.Contains(invalidIndex))
                        route.Diagnostics.Add(invalidIndex);
                }
            }
        }

        private static bool TryParseSignalPlacement(string source, double distance,
            int sourceOrder, out BveRouteSignalPlacementInfo placement)
        {
            placement = null;
            if (String.IsNullOrWhiteSpace(source)) return false;
            Match match = SignalPutPattern.Match(source);
            if (!match.Success) return false;

            List<string> args = SplitSignalArguments(match.Groups["args"].Value);
            if (args.Count != 4 && args.Count != 10) return false;

            string key = UnquoteSignalKey(match.Groups["key"].Value.Trim());
            if (String.IsNullOrWhiteSpace(key)) return false;

            int sectionOffset;
            if (!Int32.TryParse(args[0].Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out sectionOffset) || sectionOffset < 0)
                return false;

            double x, y;
            if (!TryFiniteDouble(args[2], out x) || !TryFiniteDouble(args[3], out y))
                return false;

            double z = 0.0, rx = 0.0, ry = 0.0, rz = 0.0, span = 0.0;
            int tilt = 0;
            if (args.Count == 10)
            {
                if (!TryFiniteDouble(args[4], out z) ||
                    !TryFiniteDouble(args[5], out rx) ||
                    !TryFiniteDouble(args[6], out ry) ||
                    !TryFiniteDouble(args[7], out rz) ||
                    !Int32.TryParse(args[8].Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out tilt) ||
                    tilt < 0 || tilt > 3 ||
                    !TryFiniteDouble(args[9], out span) || span < 0.0)
                    return false;
            }

            placement = new BveRouteSignalPlacementInfo
            {
                DistanceMeters = distance,
                AspectKey = key,
                SectionOffset = sectionOffset,
                TrackKey = UnquoteSignalKey(args[1].Trim()),
                X = x,
                Y = y,
                Z = z,
                RotationX = rx,
                RotationY = ry,
                RotationZ = rz,
                Tilt = tilt,
                Span = span,
                SourceOrder = sourceOrder
            };
            return !String.IsNullOrWhiteSpace(placement.TrackKey);
        }

        private static List<string> SplitSignalArguments(string source)
        {
            var values = new List<string>();
            int start = 0;
            char quote = '\0';
            int depth = 0;
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                    continue;
                }
                if (c == '\'' || c == '"') quote = c;
                else if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ',' && depth == 0)
                {
                    values.Add(source.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            values.Add(source.Substring(start).Trim());
            return values;
        }

        private static string UnquoteSignalKey(string value)
        {
            string trimmed = (value ?? String.Empty).Trim();
            if (trimmed.Length >= 2 &&
                ((trimmed[0] == '\'' && trimmed[trimmed.Length - 1] == '\'') ||
                 (trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')))
                return trimmed.Substring(1, trimmed.Length - 2).Trim();
            return trimmed;
        }

        private static bool TryFiniteDouble(string source, out double value)
        {
            return Double.TryParse(source.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
                !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        /// <summary>Returns the parsed signal placements in map chainage order.</summary>
        public IList<BveRouteSignalPlacementInfo> GetSignalPlacements()
        {
            return Array.AsReadOnly(signalPlacements);
        }

        /// <summary>
        /// Returns the loaded aspect definition associated with a placement, if its
        /// key exists in one of the route's Signal.Load files.
        /// </summary>
        public bool TryGetSignalAspect(BveRouteSignalPlacementInfo placement,
            out BveSignalAspectDefinition aspect)
        {
            aspect = placement == null ? null : placement.AspectDefinition;
            return aspect != null;
        }

        /// <summary>
        /// Resolves the structure keys for the selected signal index in a placed
        /// signal's loaded aspect definition. The caller supplies the index chosen
        /// by the associated block section's occupancy logic.
        /// </summary>
        public bool TryGetSignalStructureKeys(BveRouteSignalPlacementInfo placement,
            int signalIndex, out string structureKey, out string glareStructureKey)
        {
            structureKey = String.Empty;
            glareStructureKey = String.Empty;
            if (placement == null || placement.AspectDefinition == null || signalIndex < 0)
                return false;

            structureKey = placement.AspectDefinition.GetStructureKey(signalIndex);
            if (String.IsNullOrEmpty(structureKey)) return false;
            glareStructureKey = placement.AspectDefinition.GetGlareStructureKey(signalIndex);
            return true;
        }

        /// <summary>
        /// Resolves the clear-ahead signal structure for a placement using the
        /// most recent Section.Begin boundary. This is a static preview fallback;
        /// occupied-block aspects require traffic occupancy data.
        /// </summary>
        public bool TryGetClearSignalStructureKeys(BveRouteSignalPlacementInfo placement,
            out int signalIndex, out string structureKey, out string glareStructureKey)
        {
            signalIndex = -1;
            structureKey = String.Empty;
            glareStructureKey = String.Empty;
            if (placement == null || placement.AspectDefinition == null) return false;

            BveRouteBlockSectionInfo section;
            if (!TryGetCurrentBlockSection(placement.DistanceMeters, out section) ||
                section == null) return false;

            signalIndex = section.GetClearSignalIndex();
            return TryGetSignalStructureKeys(placement, signalIndex,
                out structureKey, out glareStructureKey);
        }

        /// <summary>
        /// Finds the next placed ground signal at or ahead of the supplied route distance.
        /// This is placement metadata only; it does not calculate the displayed aspect.
        /// </summary>
        public bool TryGetNextSignalPlacement(double trainDistanceMeters,
            out BveRouteSignalPlacementInfo placement)
        {
            double distance = NormalizeRouteDistance(trainDistanceMeters);
            int low = 0;
            int high = signalPlacements.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (signalPlacements[middle].DistanceMeters < distance) low = middle + 1;
                else high = middle;
            }
            if (low < signalPlacements.Length)
            {
                placement = signalPlacements[low];
                return true;
            }
            placement = null;
            return false;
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
        /// <summary>Returns the ordered Section.Begin boundaries used by traffic occupancy.</summary>
        public IList<BveRouteBlockSectionInfo> GetBlockSections()
        {
            return Array.AsReadOnly(blockSections);
        }

        public bool TryGetCurrentBlockSection(double trainDistanceMeters,
            out BveRouteBlockSectionInfo section)
        {
            double distance = NormalizeRouteDistance(trainDistanceMeters);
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
            double distance = NormalizeRouteDistance(trainDistanceMeters);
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
            double distance = NormalizeRouteDistance(trainDistanceMeters);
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
            double distance = NormalizeRouteDistance(trainDistanceMeters);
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

        /// <summary>Returns the route's station stop points in map-event order.</summary>
        public IList<BveStationStopInfo> GetStationStops()
        {
            return Array.AsReadOnly(stationStops);
        }

        /// <summary>
        /// Returns detached station timetable rows ordered by route chainage.
        /// The returned records can be consumed by a timetable/traffic management UI
        /// without exposing the runtime profile's internal station objects.
        /// </summary>
        public IList<BveRouteStationScheduleEntry> GetStationSchedule()
        {
            var result = new List<BveRouteStationScheduleEntry>(stationStops.Length);
            for (int i = 0; i < stationStops.Length; i++)
            {
                BveStationStopInfo station = stationStops[i];
                if (station != null) result.Add(CreateStationScheduleEntry(station));
            }
            return result.AsReadOnly();
        }

        /// <summary>
        /// Finds the next station that has not yet been cleared, using the same
        /// stopping-boundary rule as the driving HUD and automatic station brake.
        /// The returned schedule row is detached from the runtime profile.
        /// </summary>
        public bool TryGetNextStationSchedule(double trainDistanceMeters,
            out BveRouteStationScheduleEntry schedule, out double distanceToStopMeters)
        {
            double distance = NormalizeRouteDistance(trainDistanceMeters);
            for (int i = 0; i < stationStops.Length; i++)
            {
                BveStationStopInfo candidate = stationStops[i];
                if (candidate == null) continue;
                double passedStopBoundary = candidate.DistanceMeters +
                    candidate.FrontToleranceMeters;
                if (distance > passedStopBoundary) continue;

                schedule = CreateStationScheduleEntry(candidate);
                distanceToStopMeters = candidate.DistanceMeters - distance;
                return true;
            }

            schedule = null;
            distanceToStopMeters = 0.0;
            return false;
        }

        private static BveRouteStationScheduleEntry CreateStationScheduleEntry(
            BveStationStopInfo station)
        {
            return new BveRouteStationScheduleEntry
            {
                StationKey = station.StationKey ?? String.Empty,
                DisplayName = station.DisplayName ?? station.StationKey ?? String.Empty,
                DistanceMeters = station.DistanceMeters,
                DoorSide = station.DoorSide,
                ArrivalTime = station.ArrivalTime ?? String.Empty,
                DepartureTime = station.DepartureTime ?? String.Empty,
                ParsedArrivalTime = station.ParsedArrivalTime,
                ParsedDepartureTime = station.ParsedDepartureTime,
                StoppageSeconds = station.StoppageSeconds,
                HasPlatformDoors = station.HasPlatformDoors
            };
        }

        public bool TryGetNextStationStop(double trainDistanceMeters, out BveStationStopInfo station)
        {
            double distance = NormalizeRouteDistance(trainDistanceMeters);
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
            return (float)geometry.GradeAt(NormalizeRouteDistance(distanceMeters));
        }

        public float GetSpeedLimitKmh(double distanceMeters, float fallbackKmh)
        {
            double distance = NormalizeRouteDistance(distanceMeters);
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
            double distance = NormalizeRouteDistance(trainDistanceMeters);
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

        private static double NormalizeRouteDistance(double distanceMeters)
        {
            // Invalid external positions must not poison binary-search comparisons:
            // NaN makes every comparison false and can otherwise select the final event.
            if (Double.IsNaN(distanceMeters) || Double.IsInfinity(distanceMeters) ||
                distanceMeters < 0.0)
                return 0.0;
            return distanceMeters;
        }

        private static float MathfSafeFallback(float value)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value)) return 120f;
            return Math.Max(1f, value);
        }
    }
}
