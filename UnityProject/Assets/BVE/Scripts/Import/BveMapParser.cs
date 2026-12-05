using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BVE.Unity.Core;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Conservative BVE Scenario/Map reader.
    /// Supports legacy distance,command rows and BVE Map 2.02 distance-marker rows.
    /// It preserves command text; it does not execute route scripts or Windows plugin DLLs.
    /// </summary>
    public sealed class BveMapParser
    {
        private static readonly Regex ScenarioField = new Regex(
            @"(?im)^\s*(Route|Title|Vehicle)\s*=\s*(.*?)\s*$", RegexOptions.Compiled);
        private static readonly Regex StationLoadCall = new Regex(
            @"(?i)^\s*Station\s*\.\s*Load\s*\(\s*['""]([^'""]+)['""]\s*\)\s*$", RegexOptions.Compiled);
        private static readonly Regex SignalLoadCall = new Regex(
            @"(?i)^\s*Signal\s*\.\s*Load\s*\(\s*['""]([^'""]+)['""]\s*\)\s*$", RegexOptions.Compiled);
        private static readonly Regex IncludeCall = new Regex(
            @"(?i)\bInclude\s*(?:\(\s*[""']([^""']+)[""']\s*\)|[""']([^""']+)[""'])",
            RegexOptions.Compiled);
        private static readonly Regex VariableAssignment = new Regex(
            @"^\s*\$([A-Za-z0-9_]+)\s*=\s*(.*?)\s*;?\s*$", RegexOptions.Compiled);
        private static readonly Regex NumericStart = new Regex(
            @"^\s*(?:\$[A-Za-z0-9_]+|[+\-]?(?:\d|\.\d))", RegexOptions.Compiled);

        private readonly HashSet<string> activeIncludes =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> knownMapFiles =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> variables =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly BveRouteDocument route = new BveRouteDocument();
        // When loading an imported ZIP, keep all relative dependencies inside that package.
        // A null root preserves the legacy editor-preview behavior for manually supplied files.
        private string allowedRootDirectory = String.Empty;

        public BveRouteDocument LoadScenario(string scenarioPath)
        {
            return LoadScenario(scenarioPath, null);
        }

        public BveRouteDocument LoadScenario(string scenarioPath, string packageRootDirectory)
        {
            allowedRootDirectory = NormalizeRoot(packageRootDirectory);
            activeIncludes.Clear();
            knownMapFiles.Clear();
            variables.Clear();
            route.MapFiles.Clear();
            route.Stations.Clear();
            route.StationListFiles.Clear();
            route.SignalAspects.Clear();
            route.SignalAspectListFiles.Clear();
            route.Events.Clear();
            route.StructureAssets.Clear();
            route.StructurePlacements.Clear();
            route.RepeaterSegments.Clear();
            route.Diagnostics.Clear();
            route.LengthMeters = 0;
            route.ScenarioPath = Path.GetFullPath(scenarioPath);
            route.PackageRootDirectory = allowedRootDirectory;
            route.VehicleFilePath = String.Empty;

            if (!File.Exists(scenarioPath))
            {
                route.Diagnostics.Add("Scenario file not found: " + scenarioPath);
                return route;
            }

            string scenarioText = ReadText(scenarioPath);
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in ScenarioField.Matches(scenarioText))
                fields[match.Groups[1].Value] = Unquote(match.Groups[2].Value.Trim());

            route.Title = fields.ContainsKey("Title") && !String.IsNullOrWhiteSpace(fields["Title"])
                ? fields["Title"] : Path.GetFileNameWithoutExtension(scenarioPath);

            if (fields.ContainsKey("Vehicle") && !String.IsNullOrWhiteSpace(fields["Vehicle"]))
            {
                string vehicleReference = fields["Vehicle"].Trim();
                string vehiclePath = ResolveSafe(Path.GetDirectoryName(Path.GetFullPath(scenarioPath)), vehicleReference);
                if (vehiclePath == null || !File.Exists(vehiclePath))
                    route.Diagnostics.Add("Vehicle file not found or invalid path: " + vehicleReference);
                else
                    route.VehicleFilePath = vehiclePath;
            }
            else
                route.Diagnostics.Add("Scenario has no Vehicle assignment; fallback vehicle parameters will be required.");

            if (!fields.ContainsKey("Route") || String.IsNullOrWhiteSpace(fields["Route"]))
            {
                route.Diagnostics.Add("Scenario has no Route assignment.");
                return route;
            }

            string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(scenarioPath));
            foreach (string reference in fields["Route"].Split('|'))
            {
                // Scenario route entries may include a BVE weight suffix (for example "* 1").
                string relative = reference.Split('*')[0].Trim();
                if (relative.Length == 0) continue;
                string mapPath = ResolveSafe(baseDirectory, relative);
                if (mapPath == null || !File.Exists(mapPath))
                {
                    route.Diagnostics.Add("Route file not found or invalid path: " + relative);
                    continue;
                }
                ParseMap(mapPath, 0.0, 0, Path.GetDirectoryName(mapPath));
            }

            // LINQ OrderBy is stable: preserve source order for commands at the same chainage.
            List<BveRouteEvent> orderedEvents = route.Events
                .OrderBy(e => e.DistanceMeters).ToList();
            route.Events.Clear();
            route.Events.AddRange(orderedEvents);
            route.LengthMeters = Math.Max(route.LengthMeters, route.Events.Count == 0 ? 0.0 :
                route.Events.Max(e => e.DistanceMeters));
            BveStructureCommandBuilder.Build(route);
            if (route.Events.Count == 0)
                route.Diagnostics.Add("No route commands were parsed. Check the map syntax and encoding.");
            return route;
        }


        /// <summary>
        /// Loads a BVE Map file directly. This is required for legacy route packages whose
        /// entry point is itself a "BveTs Map 2.02" file rather than a Route= scenario file.
        /// </summary>
        public BveRouteDocument LoadMapFile(string mapPath)
        {
            return LoadMapFile(mapPath, null);
        }

        public BveRouteDocument LoadMapFile(string mapPath, string packageRootDirectory)
        {
            allowedRootDirectory = NormalizeRoot(packageRootDirectory);
            activeIncludes.Clear();
            knownMapFiles.Clear();
            variables.Clear();
            route.MapFiles.Clear();
            route.Stations.Clear();
            route.StationListFiles.Clear();
            route.SignalAspects.Clear();
            route.SignalAspectListFiles.Clear();
            route.Events.Clear();
            route.StructureAssets.Clear();
            route.StructurePlacements.Clear();
            route.RepeaterSegments.Clear();
            route.Diagnostics.Clear();
            route.LengthMeters = 0;
            route.ScenarioPath = Path.GetFullPath(mapPath);
            route.PackageRootDirectory = allowedRootDirectory;
            route.VehicleFilePath = String.Empty;
            route.Title = Path.GetFileNameWithoutExtension(mapPath);

            if (!File.Exists(mapPath))
            {
                route.Diagnostics.Add("Map file not found: " + mapPath);
                return route;
            }

            ParseMap(route.ScenarioPath, 0.0, 0, Path.GetDirectoryName(route.ScenarioPath));
            List<BveRouteEvent> orderedEvents = route.Events
                .OrderBy(e => e.DistanceMeters).ToList();
            route.Events.Clear();
            route.Events.AddRange(orderedEvents);
            route.LengthMeters = route.Events.Count == 0 ? 0.0 :
                route.Events.Max(e => e.DistanceMeters);
            BveStructureCommandBuilder.Build(route);
            if (route.Events.Count == 0)
                route.Diagnostics.Add("No route commands were parsed from the Map file.");
            return route;
        }

        private void ParseMap(string path, double offset, int depth, string includeBaseDirectory)
        {
            if (depth > 64)
            {
                route.Diagnostics.Add("Include nesting limit exceeded: " + path);
                return;
            }

            string fullPath = Path.GetFullPath(path);
            if (!activeIncludes.Add(fullPath))
            {
                route.Diagnostics.Add("Recursive Include skipped: " + fullPath);
                return;
            }
            if (knownMapFiles.Add(fullPath)) route.MapFiles.Add(fullPath);

            try
            {
                string[] lines;
                try { lines = File.ReadAllLines(fullPath, DetectEncoding(fullPath)); }
                catch (Exception ex)
                {
                    route.Diagnostics.Add("Cannot read map " + fullPath + ": " + ex.Message);
                    return;
                }

                double currentDistance = 0.0;
                StringBuilder multiline = null;
                int multilineStartLine = 0;
                int multilineDepth = 0;

                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    string raw = lines[lineIndex];
                    string line = StripComments(raw).Trim();
                    if (line.Length == 0) continue;

                    int sourceLine = lineIndex + 1;
                    if (multiline != null)
                    {
                        multiline.Append(' ').Append(line);
                        multilineDepth += ParenthesisDelta(line);
                        line = multiline.ToString();
                        sourceLine = multilineStartLine;
                        if (multilineDepth > 0) continue;
                        multiline = null;
                        multilineDepth = 0;
                    }
                    else
                    {
                        int depthDelta = ParenthesisDelta(line);
                        if (depthDelta > 0)
                        {
                            multiline = new StringBuilder(line);
                            multilineStartLine = sourceLine;
                            multilineDepth = depthDelta;
                            continue;
                        }
                    }

                    if (line.StartsWith("BveTs", StringComparison.OrdinalIgnoreCase))
                        continue;

                    // BVE variables are numeric expressions, e.g. $a=42240; or $Cab16=11856;
                    Match assignment = VariableAssignment.Match(line);
                    if (assignment.Success)
                    {
                        double variableValue;
                        if (TryEvaluate(assignment.Groups[2].Value, out variableValue, currentDistance))
                            variables[assignment.Groups[1].Value] = variableValue;
                        else
                            route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + sourceLine +
                                " Unsupported variable expression: " + assignment.Groups[2].Value);
                        continue;
                    }

                    // BVE 2.02 distance markers may stand alone ("9981;") or share a
                    // line with commands ("9981; Curve.BeginTransition(); SpeedLimit.Begin(90);").
                    int markerEnd = line.IndexOf(';');
                    if (markerEnd > 0 && NumericStart.IsMatch(line.Substring(0, markerEnd)) &&
                        line.Substring(0, markerEnd).IndexOf('=') < 0)
                    {
                        double marker;
                        if (TryEvaluate(line.Substring(0, markerEnd), out marker, currentDistance))
                        {
                            currentDistance = Math.Max(0.0, marker);
                            string remainder = line.Substring(markerEnd + 1).Trim();
                            if (remainder.Length > 0)
                                ParseCommands(remainder, fullPath, includeBaseDirectory, sourceLine,
                                    Math.Max(0.0, offset + currentDistance), depth);
                            continue;
                        }
                    }

                    // Legacy BVE row form: distance, command[; command...]
                    int comma = FindOutsideQuotes(line, ',');
                    if (comma >= 0)
                    {
                        double localDistance;
                        if (TryEvaluate(line.Substring(0, comma).Trim(), out localDistance, currentDistance))
                        {
                            double distance = Math.Max(0.0, offset + localDistance);
                            ParseCommands(line.Substring(comma + 1), fullPath, includeBaseDirectory,
                                sourceLine, distance, depth);
                            continue;
                        }
                    }

                    // Commands in Map 2.02 follow the most recent distance marker.
                    ParseCommands(line, fullPath, includeBaseDirectory, sourceLine,
                        Math.Max(0.0, offset + currentDistance), depth);
                }

                if (multiline != null)
                    route.Diagnostics.Add("Unclosed multi-line command in " + fullPath +
                        ":" + multilineStartLine);

                // Preserve a final distance marker even when no command follows it.
                route.LengthMeters = Math.Max(route.LengthMeters, offset + currentDistance);
            }
            finally
            {
                activeIncludes.Remove(fullPath);
            }
        }

        private void ParseCommands(string source, string sourceFile, string includeBaseDirectory,
            int lineNumber, double distance, int depth)
        {
            foreach (string commandText in SplitCommands(source))
            {
                string commandLine = commandText.Trim().TrimEnd(';').Trim();
                if (commandLine.Length == 0) continue;

                Match signalLoad = SignalLoadCall.Match(commandLine);
                if (signalLoad.Success)
                {
                    string signalFile = ResolveSafe(Path.GetDirectoryName(sourceFile), signalLoad.Groups[1].Value);
                    if (signalFile == null || !File.Exists(signalFile))
                        route.Diagnostics.Add(Path.GetFileName(sourceFile) + ":" + lineNumber +
                            " Signal aspect list not found or invalid path: " + signalLoad.Groups[1].Value);
                    else
                        LoadSignalAspectList(signalFile);
                    route.Events.Add(new BveRouteEvent {
                        DistanceMeters = distance, Command = "Signal.Load", Arguments = commandLine,
                        SourceFile = sourceFile, SourceLine = lineNumber, Category = BveCommandCategory.Signal
                    });
                    continue;
                }

                Match stationLoad = StationLoadCall.Match(commandLine);
                if (stationLoad.Success)
                {
                    string stationFile = ResolveSafe(Path.GetDirectoryName(sourceFile), stationLoad.Groups[1].Value);
                    if (stationFile == null || !File.Exists(stationFile))
                        route.Diagnostics.Add(Path.GetFileName(sourceFile) + ":" + lineNumber +
                            " Station list not found or invalid path: " + stationLoad.Groups[1].Value);
                    else
                        LoadStationList(stationFile);
                    route.Events.Add(new BveRouteEvent {
                        DistanceMeters = distance, Command = "Station.Load", Arguments = commandLine,
                        SourceFile = sourceFile, SourceLine = lineNumber, Category = BveCommandCategory.Station
                    });
                    continue;
                }

                Match include = IncludeCall.Match(commandLine);
                if (include.Success)
                {
                    string includeName = include.Groups[1].Success
                        ? include.Groups[1].Value : include.Groups[2].Value;
                    string child = ResolveSafe(includeBaseDirectory, includeName);
                    if (child == null || !File.Exists(child))
                        route.Diagnostics.Add(Path.GetFileName(sourceFile) + ":" + lineNumber +
                            " Include not found or invalid path: " + includeName);
                    else
                        // Each included file starts its own distance marker state at 0 m, while
                        // nested Include paths remain relative to the entry Map file.
                        // The caller's current distance is restored naturally on return.
                        ParseMap(child, 0.0, depth + 1, includeBaseDirectory);
                    continue;
                }

                // Resolve numeric BVE variables in command arguments before downstream builders parse them.
                commandLine = ExpandNumericVariables(commandLine);
                commandLine = EvaluateNumericCommandArguments(commandLine, distance);

                string command = commandLine.Split('(')[0].Split('=')[0].Trim();
                if (command.Length == 0) continue;

                route.Events.Add(new BveRouteEvent {
                    DistanceMeters = distance,
                    Command = command,
                    Arguments = commandLine,
                    SourceFile = sourceFile,
                    SourceLine = lineNumber,
                    Category = Classify(command)
                });
            }
        }

        private string ExpandNumericVariables(string source)
        {
            if (String.IsNullOrEmpty(source) || variables.Count == 0) return source;
            var result = new StringBuilder(source.Length);
            char quote = '\0';
            for (int i = 0; i < source.Length; i++)
            {
                char current = source[i];
                if (quote != '\0')
                {
                    result.Append(current);
                    if (current == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                    continue;
                }
                if (current == '"' || current == '\'')
                {
                    quote = current;
                    result.Append(current);
                    continue;
                }
                if (current == '$' && i + 1 < source.Length &&
                    (Char.IsLetter(source[i + 1]) || source[i + 1] == '_'))
                {
                    int start = i + 1;
                    int end = start;
                    while (end < source.Length &&
                        (Char.IsLetterOrDigit(source[end]) || source[end] == '_')) end++;
                    double value;
                    string name = source.Substring(start, end - start);
                    if (variables.TryGetValue(name, out value))
                    {
                        result.Append(value.ToString("R", CultureInfo.InvariantCulture));
                        i = end - 1;
                        continue;
                    }
                }
                result.Append(current);
            }
            return result.ToString();
        }

        private string EvaluateNumericCommandArguments(string command, double currentDistance)
        {
            if (String.IsNullOrEmpty(command)) return command;
            int open = command.IndexOf('(');
            int close = command.LastIndexOf(')');
            if (open < 0 || close <= open) return command;

            string body = command.Substring(open + 1, close - open - 1);
            var arguments = new List<string>();
            int start = 0;
            int nesting = 0;
            char quote = '\0';
            for (int i = 0; i < body.Length; i++)
            {
                char current = body[i];
                if (quote != '\0')
                {
                    if (current == quote && (i == 0 || body[i - 1] != '\\')) quote = '\0';
                    continue;
                }
                if (current == '"' || current == '\'') quote = current;
                else if (current == '(') nesting++;
                else if (current == ')') nesting--;
                else if (current == ',' && nesting == 0)
                {
                    arguments.Add(body.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            arguments.Add(body.Substring(start).Trim());

            for (int i = 0; i < arguments.Count; i++)
            {
                string argument = arguments[i];
                if (argument.Length == 0 || argument[0] == '"' || argument[0] == '\'') continue;
                double value;
                if (TryEvaluate(argument, out value, currentDistance))
                    arguments[i] = value.ToString("R", CultureInfo.InvariantCulture);
            }

            return command.Substring(0, open + 1) +
                String.Join(", ", arguments.ToArray()) + command.Substring(close);
        }

        private static BveCommandCategory Classify(string command)
        {
            string name = command.ToLowerInvariant();
            if (name.Contains("curve")) return BveCommandCategory.Curve;
            if (name.Contains("gradient")) return BveCommandCategory.Gradient;
            if (name.Contains("station")) return BveCommandCategory.Station;
            if (name.Contains("signal")) return BveCommandCategory.Signal;
            if (name.Contains("speedlimit")) return BveCommandCategory.SpeedLimit;
            if (name.Contains("section")) return BveCommandCategory.Section;
            if (name.Contains("beacon")) return BveCommandCategory.Beacon;
            if (name.Contains("structure") || name.Contains("repeater")) return BveCommandCategory.Structure;
            if (name.Contains("sound")) return BveCommandCategory.Sound;
            if (name.Contains("track") || name.StartsWith("curve.")) return BveCommandCategory.Track;
            return BveCommandCategory.Other;
        }

        private bool TryEvaluate(string expression, out double value, double currentDistance = 0.0)
        {
            try
            {
                var parser = new NumericExpressionParser(expression, variables, currentDistance);
                value = parser.Parse();
                return !Double.IsNaN(value) && !Double.IsInfinity(value);
            }
            catch
            {
                value = 0.0;
                return false;
            }
        }


        private void LoadStationList(string path)
        {
            string fullPath = Path.GetFullPath(path);
            if (route.StationListFiles.Contains(fullPath, StringComparer.OrdinalIgnoreCase)) return;
            route.StationListFiles.Add(fullPath);
            string[] lines;
            try { lines = File.ReadAllLines(fullPath, DetectEncoding(fullPath)); }
            catch (Exception ex)
            {
                route.Diagnostics.Add("Cannot read station list " + fullPath + ": " + ex.Message);
                return;
            }
            bool headerSeen = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComments(lines[i]).Trim();
                if (line.Length == 0) continue;
                if (!headerSeen)
                {
                    headerSeen = true;
                    if (line.StartsWith("BveTs Station List", StringComparison.OrdinalIgnoreCase)) continue;
                }
                List<string> columns = SplitCsv(line);
                if (columns.Count < 2) continue;
                string key = columns[0].Trim();
                if (key.Length == 0) continue;
                BveStationListEntry entry = new BveStationListEntry
                {
                    StationKey = key,
                    DisplayName = columns[1].Trim(),
                    ArrivalTime = CsvAt(columns, 2),
                    DepartureTime = CsvAt(columns, 3),
                    ParsedArrivalTime = BveStationTime.Parse(CsvAt(columns, 2), true),
                    ParsedDepartureTime = BveStationTime.Parse(CsvAt(columns, 3), false),
                    StoppageSeconds = ParseNonNegative(CsvAt(columns, 4)),
                    DefaultTime = CsvAt(columns, 5),
                    SignalFlag = CsvAt(columns, 6) == "1",
                    AlightingSeconds = ParseNonNegative(CsvAt(columns, 7)),
                    PassengerRatio = ParseNonNegative(CsvAt(columns, 8)),
                    ArrivalSoundKey = CsvAt(columns, 9),
                    DepartureSoundKey = CsvAt(columns, 10),
                    DoorReopenProbability = ParseNonNegative(CsvAt(columns, 11)),
                    StuckInDoorSeconds = ParseNonNegative(CsvAt(columns, 12))
                };
                route.Stations[key] = entry;
                if (entry.ParsedArrivalTime.Kind == BveStationTimeKind.Invalid)
                    route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                        " Invalid arrivalTime; expected HH:mm:ss, p, or blank.");
                if (entry.ParsedDepartureTime.Kind == BveStationTimeKind.Invalid)
                    route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                        " Invalid departureTime; expected HH:mm:ss, t, or blank.");
                if (columns.Count > 13)
                    route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                        " Station list has extra columns; trailing values were ignored.");
            }
            if (!headerSeen)
                route.Diagnostics.Add("Station list is empty: " + fullPath);
        }

        private void LoadSignalAspectList(string path)
        {
            string fullPath = Path.GetFullPath(path);
            if (route.SignalAspectListFiles.Contains(fullPath, StringComparer.OrdinalIgnoreCase)) return;
            route.SignalAspectListFiles.Add(fullPath);

            string[] lines;
            try { lines = File.ReadAllLines(fullPath, DetectEncoding(fullPath)); }
            catch (Exception ex)
            {
                route.Diagnostics.Add("Cannot read signal aspect list " + fullPath + ": " + ex.Message);
                return;
            }

            bool headerSeen = false;
            BveSignalAspectDefinition previousAspect = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComments(lines[i]).Trim();
                if (line.Length == 0) continue;
                if (!headerSeen)
                {
                    headerSeen = true;
                    if (line.StartsWith("BveTs Signal Aspects List", StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                List<string> columns = SplitCsv(line);
                if (columns.Count < 2)
                {
                    route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                        " Signal aspect row has fewer than two columns.");
                    continue;
                }

                string key = CsvAt(columns, 0);
                if (key.Length == 0)
                {
                    if (previousAspect == null)
                    {
                        route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                            " Glare row has no preceding signal aspect.");
                        continue;
                    }
                    for (int column = 1; column < columns.Count; column++)
                    {
                        // Keep empty columns: each CSV position is a signal index.
                        string glareKey = columns[column].Trim();
                        previousAspect.GlareStructureKeys.Add(glareKey);
                    }
                    continue;
                }

                var aspect = new BveSignalAspectDefinition
                {
                    Key = key,
                    SourceFile = fullPath,
                    SourceLine = i + 1
                };
                for (int column = 1; column < columns.Count; column++)
                {
                    // Keep empty columns so structure keys remain aligned with BVE signal indices.
                    string structureKey = columns[column].Trim();
                    aspect.StructureKeys.Add(structureKey);
                }
                if (aspect.StructureKeys.Count == 0)
                    route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                        " Signal aspect '" + key + "' has no structure keys.");

                if (route.SignalAspects.ContainsKey(key))
                    route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (i + 1) +
                        " Duplicate signal aspect key '" + key + "'; the later definition replaces the earlier one.");
                route.SignalAspects[key] = aspect;
                previousAspect = aspect;
            }

            if (!headerSeen)
                route.Diagnostics.Add("Signal aspect list is empty: " + fullPath);
        }

        private static List<string> SplitCsv(string line)
        {
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                    { field.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (c == ',' && !quoted)
                { fields.Add(field.ToString()); field.Length = 0; }
                else field.Append(c);
            }
            fields.Add(field.ToString());
            return fields;
        }

        private static string CsvAt(List<string> columns, int index)
        { return index < columns.Count ? columns[index].Trim() : String.Empty; }

        private static double ParseNonNegative(string value)
        {
            double parsed;
            return Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
                !Double.IsNaN(parsed) && !Double.IsInfinity(parsed) ? Math.Max(0.0, parsed) : 0.0;
        }

        private static int ParenthesisDelta(string source)
        {
            int depth = 0;
            char quote = '\0';
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                    continue;
                }
                if (c == '"' || c == '\'') quote = c;
                else if (c == '(') depth++;
                else if (c == ')') depth--;
            }
            return depth;
        }

        private static IEnumerable<string> SplitCommands(string source)
        {
            var result = new List<string>();
            char quote = '\0';
            int depth = 0, start = 0;
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                    continue;
                }
                if (c == '"' || c == '\'') quote = c;
                else if (c == '(') depth++;
                else if (c == ')') depth = Math.Max(0, depth - 1);
                else if (c == ';' && depth == 0)
                {
                    string part = source.Substring(start, i - start).Trim();
                    if (part.Length > 0) result.Add(part);
                    start = i + 1;
                }
            }
            string tail = source.Substring(start).Trim();
            if (tail.Length > 0) result.Add(tail);
            return result;
        }

        private static int FindOutsideQuotes(string source, char target)
        {
            char quote = '\0';
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == target) return i;
            }
            return -1;
        }

        private static string StripComments(string source)
        {
            char quote = '\0';
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                    continue;
                }
                if (c == '"' || c == '\'') quote = c;
                else if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
                    return source.Substring(0, i);
                else if (c == '#')
                    return source.Substring(0, i);
            }
            return source;
        }

        private static string NormalizeRoot(string root)
        {
            // Fail closed: an invalid package root must not silently disable path containment.
            return String.IsNullOrWhiteSpace(root) ? String.Empty : Path.GetFullPath(root);
        }

        private string ResolveSafe(string directory, string relative)
        {
            try
            {
                string normalized = relative.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(normalized)) return null;

                string resolved = Path.GetFullPath(Path.Combine(directory, normalized));
                if (!String.IsNullOrEmpty(allowedRootDirectory))
                {
                    string root = allowedRootDirectory.TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string rootPrefix = root + Path.DirectorySeparatorChar;
                    bool isRoot = String.Equals(resolved, root, StringComparison.OrdinalIgnoreCase);
                    bool isInsideRoot = resolved.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase);
                    if (!isRoot && !isInsideRoot) return null;
                }
                return resolved;
            }
            catch { return null; }
        }

        private static Encoding DetectEncoding(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return new UTF8Encoding(true);
            try
            {
                new UTF8Encoding(false, true).GetString(bytes);
                return new UTF8Encoding(false, true);
            }
            catch
            {
                return BveTextEncoding.GetCp932();
            }
        }

        private static string ReadText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch { return BveTextEncoding.GetCp932().GetString(bytes); }
        }

        private static string Unquote(string value)
        {
            return value.Trim().Trim('"', '\'');
        }

        /// <summary>Small arithmetic evaluator for BVE distance and numeric variable expressions.</summary>
        private sealed class NumericExpressionParser
        {
            private readonly string text;
            private readonly IDictionary<string, double> values;
            private readonly double currentDistance;
            private int position;

            public NumericExpressionParser(string expression, IDictionary<string, double> variables, double distance)
            {
                text = expression ?? "";
                values = variables;
                currentDistance = distance;
            }

            public double Parse()
            {
                double result = ParseAddSubtract();
                SkipSpaces();
                if (position != text.Length) throw new FormatException("Unexpected token");
                return result;
            }

            private double ParseAddSubtract()
            {
                double value = ParseMultiplyDivide();
                while (true)
                {
                    SkipSpaces();
                    if (Take('+')) value += ParseMultiplyDivide();
                    else if (Take('-')) value -= ParseMultiplyDivide();
                    else return value;
                }
            }

            private double ParseMultiplyDivide()
            {
                double value = ParseUnary();
                while (true)
                {
                    SkipSpaces();
                    if (Take('*')) value *= ParseUnary();
                    else if (Take('/')) value /= ParseUnary();
                    else return value;
                }
            }

            private double ParseUnary()
            {
                SkipSpaces();
                if (Take('+')) return ParseUnary();
                if (Take('-')) return -ParseUnary();
                if (Take('('))
                {
                    double value = ParseAddSubtract();
                    SkipSpaces();
                    if (!Take(')')) throw new FormatException("Missing closing parenthesis");
                    return value;
                }
                if (Take('$'))
                {
                    string name = ReadIdentifier();
                    double value;
                    if (!values.TryGetValue(name, out value)) throw new FormatException("Unknown variable $" + name);
                    return value;
                }
                if (position < text.Length &&
                    (Char.IsLetter(text[position]) || text[position] == '_'))
                {
                    string identifier = ReadIdentifier();
                    if (String.Equals(identifier, "distance", StringComparison.OrdinalIgnoreCase))
                        return currentDistance;

                    SkipSpaces();
                    if (Take('('))
                        return ParseFunction(identifier);
                    throw new FormatException("Unknown identifier " + identifier);
                }
                return ReadNumber();
            }


            private double ParseFunction(string name)
            {
                var arguments = new List<double>();
                SkipSpaces();
                if (!Take(')'))
                {
                    while (true)
                    {
                        arguments.Add(ParseAddSubtract());
                        SkipSpaces();
                        if (Take(')')) break;
                        if (!Take(',')) throw new FormatException("Function argument separator expected");
                    }
                }

                string function = name.ToLowerInvariant();
                double result;
                switch (function)
                {
                    case "abs":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Abs(arguments[0]);
                        break;
                    case "atan2":
                        RequireArgumentCount(function, arguments, 2);
                        result = Math.Atan2(arguments[0], arguments[1]);
                        break;
                    case "ceil":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Ceiling(arguments[0]);
                        break;
                    case "cos":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Cos(arguments[0]);
                        break;
                    case "exp":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Exp(arguments[0]);
                        break;
                    case "floor":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Floor(arguments[0]);
                        break;
                    case "log":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Log(arguments[0]);
                        break;
                    case "pow":
                        RequireArgumentCount(function, arguments, 2);
                        result = Math.Pow(arguments[0], arguments[1]);
                        break;
                    case "asin":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Asin(arguments[0]);
                        break;
                    case "acos":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Acos(arguments[0]);
                        break;
                    case "atan":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Atan(arguments[0]);
                        break;
                    case "sin":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Sin(arguments[0]);
                        break;
                    case "tan":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Tan(arguments[0]);
                        break;
                    case "sqrt":
                        RequireArgumentCount(function, arguments, 1);
                        result = Math.Sqrt(arguments[0]);
                        break;
                    default:
                        throw new FormatException("Unsupported numeric function " + name);
                }

                if (Double.IsNaN(result) || Double.IsInfinity(result))
                    throw new FormatException("Numeric function returned a non-finite value: " + name);
                return result;
            }

            private static void RequireArgumentCount(string name, List<double> arguments, int expected)
            {
                if (arguments.Count != expected)
                    throw new FormatException(name + " expects " + expected + " argument(s)");
            }

            private double ReadNumber()
            {
                SkipSpaces();
                int start = position;
                bool hasDigits = false;
                while (position < text.Length && Char.IsDigit(text[position]))
                {
                    hasDigits = true;
                    position++;
                }
                if (position < text.Length && text[position] == '.')
                {
                    position++;
                    while (position < text.Length && Char.IsDigit(text[position]))
                    {
                        hasDigits = true;
                        position++;
                    }
                }
                if (!hasDigits) throw new FormatException("Number expected");

                // BVE route expressions may use invariant-culture scientific notation,
                // for example 1.25e-3. Consume the exponent only when it has digits;
                // malformed suffixes are then rejected by the outer expression parser.
                if (position < text.Length && (text[position] == 'e' || text[position] == 'E'))
                {
                    int exponentStart = position++;
                    if (position < text.Length && (text[position] == '+' || text[position] == '-'))
                        position++;
                    int exponentDigits = position;
                    while (position < text.Length && Char.IsDigit(text[position])) position++;
                    if (position == exponentDigits) position = exponentStart;
                }

                double value;
                if (!Double.TryParse(text.Substring(start, position - start),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                    Double.IsNaN(value) || Double.IsInfinity(value))
                    throw new FormatException("Invalid finite number");
                return value;
            }
            private string ReadIdentifier()
            {
                int start = position;
                while (position < text.Length &&
                    (Char.IsLetterOrDigit(text[position]) || text[position] == '_'))
                    position++;
                if (start == position) throw new FormatException("Variable name expected");
                return text.Substring(start, position - start);
            }

            private bool Take(char c)
            {
                if (position < text.Length && text[position] == c) { position++; return true; }
                return false;
            }

            private void SkipSpaces()
            {
                while (position < text.Length && Char.IsWhiteSpace(text[position])) position++;
            }
        }
    }
}
