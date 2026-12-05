using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using BVE.Unity.Core;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Interprets BVE structure list, Structure.Put and Repeater.Begin/End commands.
    /// Model decoding and final Unity GameObject creation are handled by later asset/rendering stages.
    /// </summary>
    public static class BveStructureCommandBuilder
    {
        private static readonly Regex TargetPattern = new Regex(
            @"^(Structure|Repeater)\s*\[\s*(['""])(.*?)\2\s*\]\s*\.\s*([A-Za-z0-9_]+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private sealed class OpenRepeater
        {
            public BveRepeaterSegment Segment;
        }

        public static void Build(BveRouteDocument route)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            route.StructureAssets.Clear();
            route.StructurePlacements.Clear();
            route.RepeaterSegments.Clear();
            LoadStructureLists(route);

            var active = new Dictionary<string, OpenRepeater>(StringComparer.OrdinalIgnoreCase);
            foreach (BveRouteEvent item in route.Events)
            {
                Match target = TargetPattern.Match((item.Command ?? "").Trim());
                if (!target.Success) continue;

                string type = target.Groups[1].Value;
                string key = target.Groups[3].Value;
                string method = target.Groups[4].Value;
                List<string> args = SplitArguments(item.Arguments);

                if (type.Equals("Structure", StringComparison.OrdinalIgnoreCase))
                {
                    ParseStructure(route, item, key, method, args);
                    continue;
                }

                if (method.Equals("End", StringComparison.OrdinalIgnoreCase))
                {
                    OpenRepeater open;
                    if (!active.TryGetValue(key, out open))
                    {
                        route.Diagnostics.Add(Location(item) + " Repeater.End without matching Begin: " + key);
                        continue;
                    }
                    open.Segment.EndMeters = Math.Max(open.Segment.StartMeters, item.DistanceMeters);
                    route.RepeaterSegments.Add(open.Segment);
                    active.Remove(key);
                }
                else if (method.Equals("Begin", StringComparison.OrdinalIgnoreCase) ||
                         method.Equals("Begin0", StringComparison.OrdinalIgnoreCase))
                {
                    if (active.ContainsKey(key))
                    {
                        route.Diagnostics.Add(Location(item) + " Repeater.Begin while already active: " + key);
                        continue;
                    }

                    BveRepeaterSegment segment;
                    if (!TryCreateRepeater(item, key, method, args, out segment))
                    {
                        route.Diagnostics.Add(Location(item) + " Unsupported Repeater arguments: " + item.Arguments);
                        continue;
                    }
                    active.Add(key, new OpenRepeater { Segment = segment });
                }
            }

            foreach (var pair in active)
            {
                pair.Value.Segment.EndMeters = Math.Max(pair.Value.Segment.StartMeters, route.LengthMeters);
                route.RepeaterSegments.Add(pair.Value.Segment);
                route.Diagnostics.Add("Repeater was not ended; closed at route end: " + pair.Key);
            }
        }

        private static void LoadStructureLists(BveRouteDocument route)
        {
            if (String.IsNullOrEmpty(route.ScenarioPath)) return;
            string root = !String.IsNullOrWhiteSpace(route.PackageRootDirectory)
                ? Path.GetFullPath(route.PackageRootDirectory)
                : Path.GetFullPath(Path.GetDirectoryName(route.ScenarioPath));

            foreach (BveRouteEvent item in route.Events)
            {
                if (!String.Equals((item.Command ?? "").Trim(), "Structure.Load",
                    StringComparison.OrdinalIgnoreCase)) continue;

                List<string> args = SplitArguments(item.Arguments);
                if (args.Count == 0)
                {
                    route.Diagnostics.Add(Location(item) + " Structure.Load has no file path.");
                    continue;
                }

                string mapDirectory = Path.GetDirectoryName(item.SourceFile);
                string listPath = ResolveWithinRoot(route.PackageRootDirectory, mapDirectory, Unquote(args[0]));
                if (listPath == null || !File.Exists(listPath))
                {
                    route.Diagnostics.Add(Location(item) + " Structure list not found: " + args[0]);
                    continue;
                }

                string[] lines;
                try { lines = File.ReadAllLines(listPath, DetectEncoding(listPath)); }
                catch (Exception ex)
                {
                    route.Diagnostics.Add("Cannot read structure list " + listPath + ": " + ex.Message);
                    continue;
                }

                string listDirectory = Path.GetDirectoryName(listPath);
                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    string line = lines[lineIndex].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//") ||
                        line.StartsWith("BveTs", StringComparison.OrdinalIgnoreCase)) continue;

                    int comma = FindCsvComma(line);
                    if (comma < 0)
                    {
                        route.Diagnostics.Add(Path.GetFileName(listPath) + ":" + (lineIndex + 1) +
                            " Invalid structure list row: " + line);
                        continue;
                    }

                    string key = Unquote(line.Substring(0, comma));
                    string relativeAsset = Unquote(line.Substring(comma + 1));
                    string assetPath = ResolveWithinRoot(route.PackageRootDirectory, listDirectory, relativeAsset);
                    if (assetPath != null) assetPath = ResolveCaseInsensitive(root, assetPath);
                    if (key.Length == 0 || assetPath == null)
                    {
                        route.Diagnostics.Add(Path.GetFileName(listPath) + ":" + (lineIndex + 1) +
                            " Invalid structure key or asset path: " + line);
                        continue;
                    }

                    // Later Structure.Load definitions replace an earlier key of the same name.
                    int existing = route.StructureAssets.FindIndex(v =>
                        String.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase));
                    var asset = new BveStructureAsset {
                        Key = key, AssetPath = assetPath, ListFile = listPath,
                        AssetExists = File.Exists(assetPath)
                    };
                    if (!asset.AssetExists)
                        route.Diagnostics.Add(Path.GetFileName(listPath) + ":" + (lineIndex + 1) +
                            " Structure asset file not found: " + relativeAsset);
                    if (existing >= 0) route.StructureAssets[existing] = asset;
                    else route.StructureAssets.Add(asset);
                }
            }
        }

        private static string ResolveWithinRoot(string root, string directory, string relative)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(relative) || String.IsNullOrEmpty(directory)) return null;
                string normalized = relative.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(normalized)) return null;
                string candidate = Path.GetFullPath(Path.Combine(directory, normalized));
                // Imported packages must resolve every dependency inside their extracted root.
                // Manual/legacy loads keep their historical relative-path behavior.
                if (!String.IsNullOrWhiteSpace(root))
                {
                    string rootPath = Path.GetFullPath(root).TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string rootPrefix = rootPath + Path.DirectorySeparatorChar;
                    bool isRoot = String.Equals(candidate, rootPath, StringComparison.OrdinalIgnoreCase);
                    bool isInsideRoot = candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase);
                    if (!isRoot && !isInsideRoot) return null;
                }
                return candidate;
            }
            catch { return null; }
        }


        private static string ResolveCaseInsensitive(string root, string candidate)
        {
            try
            {
                string rootPath = Path.GetFullPath(root);
                string fullCandidate = Path.GetFullPath(candidate);
                string rootPrefix = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (!fullCandidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(fullCandidate, rootPath, StringComparison.OrdinalIgnoreCase))
                    return candidate;

                string relative = fullCandidate.Substring(rootPath.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string current = rootPath;
                string[] parts = relative.Split(new[] {
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar
                }, StringSplitOptions.RemoveEmptyEntries);

                foreach (string part in parts)
                {
                    if (!Directory.Exists(current)) return candidate;
                    string match = null;
                    foreach (string entry in Directory.GetFileSystemEntries(current))
                    {
                        if (String.Equals(Path.GetFileName(entry), part,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            match = entry;
                            break;
                        }
                    }
                    if (match == null) return candidate;
                    current = match;
                }
                return current;
            }
            catch { return candidate; }
        }

        private static int FindCsvComma(string source)
        {
            char quote = '\0';
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                }
                else if (c == '\'' || c == '"') quote = c;
                else if (c == ',') return i;
            }
            return -1;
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
            catch { return BveTextEncoding.GetCp932(); }
        }

        private static void ParseStructure(BveRouteDocument route, BveRouteEvent item,
            string key, string method, List<string> args)
        {
            BveStructurePlacement placement = new BveStructurePlacement {
                StructureKey = key,
                DistanceMeters = item.DistanceMeters,
                TrackKey = "0",
                SourceFile = item.SourceFile,
                SourceLine = item.SourceLine
            };

            if (method.Equals("Put", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Count < 9 || !TryTrackKey(args[0], out placement.TrackKey) ||
                    !TryNumber(args[1], out placement.X) ||
                    !TryNumber(args[2], out placement.Y) ||
                    !TryNumber(args[3], out placement.Z) ||
                    !TryNumber(args[4], out placement.RotationX) ||
                    !TryNumber(args[5], out placement.RotationY) ||
                    !TryNumber(args[6], out placement.RotationZ) ||
                    !TryInteger(args[7], out placement.Tilt) ||
                    !TryNumber(args[8], out placement.Span))
                {
                    route.Diagnostics.Add(Location(item) + " Could not decode Structure.Put: " + item.Arguments);
                    return;
                }
            }
            else if (method.Equals("Put0", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Count < 3 || !TryTrackKey(args[0], out placement.TrackKey) ||
                    !TryInteger(args[1], out placement.Tilt) ||
                    !TryNumber(args[2], out placement.Span))
                {
                    route.Diagnostics.Add(Location(item) + " Could not decode Structure.Put0: " + item.Arguments);
                    return;
                }
            }
            else if (method.Equals("PutBetween", StringComparison.OrdinalIgnoreCase))
            {
                if ((args.Count != 2 && args.Count != 3) ||
                    !TryTrackKey(args[0], out placement.TrackKey) ||
                    !TryTrackKey(args[1], out placement.SecondTrackKey))
                {
                    route.Diagnostics.Add(Location(item) + " Could not decode Structure.PutBetween: " + item.Arguments);
                    return;
                }

                placement.IsBetweenTracks = true;
                placement.BetweenTracksFlag = 0;
                if (args.Count == 3 && !TryInteger(args[2], out placement.BetweenTracksFlag))
                {
                    route.Diagnostics.Add(Location(item) + " Invalid PutBetween deformation flag: " + item.Arguments);
                    return;
                }
                if (placement.BetweenTracksFlag != 0 && placement.BetweenTracksFlag != 1)
                {
                    route.Diagnostics.Add(Location(item) + " PutBetween flag must be 0 or 1: " + item.Arguments);
                    return;
                }
            }
            else
            {
                // Unknown structure placement variants are intentionally not guessed.
                route.Diagnostics.Add(Location(item) + " Unsupported Structure placement method: " + method);
                return;
            }

            // BVE's Z argument is relative to the command's current chainage.
            placement.DistanceMeters += placement.Z;
            route.StructurePlacements.Add(placement);
        }

        private static bool TryCreateRepeater(BveRouteEvent item, string key,
            string method, List<string> args, out BveRepeaterSegment segment)
        {
            segment = null;
            bool simplified = method.Equals("Begin0", StringComparison.OrdinalIgnoreCase);
            int fixedCount = simplified ? 4 : 10;
            if (args.Count <= fixedCount) return false;

            var value = new BveRepeaterSegment {
                RepeaterKey = key,
                StartMeters = item.DistanceMeters,
                EndMeters = item.DistanceMeters,
                SourceFile = item.SourceFile,
                SourceLine = item.SourceLine
            };

            if (!TryTrackKey(args[0], out value.TrackKey)) return false;
            int keyStart;
            if (simplified)
            {
                if (!TryInteger(args[1], out value.Tilt) ||
                    !TryNumber(args[2], out value.Span) ||
                    !TryNumber(args[3], out value.Interval)) return false;
                keyStart = 4;
            }
            else
            {
                if (!TryNumber(args[1], out value.X) ||
                    !TryNumber(args[2], out value.Y) ||
                    !TryNumber(args[3], out value.Z) ||
                    !TryNumber(args[4], out value.RotationX) ||
                    !TryNumber(args[5], out value.RotationY) ||
                    !TryNumber(args[6], out value.RotationZ) ||
                    !TryInteger(args[7], out value.Tilt) ||
                    !TryNumber(args[8], out value.Span) ||
                    !TryNumber(args[9], out value.Interval)) return false;
                keyStart = 10;
            }

            if (value.Interval <= 0 || value.Span < 0) return false;
            var structureKeys = new List<string>();
            for (int i = keyStart; i < args.Count; i++)
            {
                string structureKey = Unquote(args[i]);
                if (structureKey.Length > 0) structureKeys.Add(structureKey);
            }
            if (structureKeys.Count == 0) return false;
            value.StructureKeys = structureKeys.ToArray();
            segment = value;
            return true;
        }

        /// <summary>
        /// Expands only the requested visible chainage window, avoiding a huge object list for long routes.
        /// The caller still resolves each StructureKey to a model asset and applies track geometry.
        /// </summary>
        public static IEnumerable<BveStructurePlacement> EnumerateRepeaterPlacements(
            BveRepeaterSegment segment, double fromMeters, double toMeters)
        {
            if (segment == null || segment.Interval <= 0 || segment.StructureKeys == null ||
                segment.StructureKeys.Length == 0 || toMeters < fromMeters) yield break;

            // BVE aligns repeaters to integer multiples of Interval from route chainage zero.
            // Begin/End define the active range; they do not reset the interval phase.
            double firstIndex = Math.Max(
                Math.Ceiling(segment.StartMeters / segment.Interval),
                Math.Ceiling((fromMeters - segment.Z) / segment.Interval));
            double lastIndex = Math.Min(
                Math.Floor(segment.EndMeters / segment.Interval),
                Math.Floor((toMeters - segment.Z) / segment.Interval));
            if (lastIndex < firstIndex) yield break;

            for (double index = firstIndex; index <= lastIndex; index++)
            {
                int keyIndex = ((int)index % segment.StructureKeys.Length +
                    segment.StructureKeys.Length) % segment.StructureKeys.Length;
                yield return new BveStructurePlacement {
                    DistanceMeters = index * segment.Interval + segment.Z,
                    StructureKey = segment.StructureKeys[keyIndex],
                    TrackKey = segment.TrackKey,
                    X = segment.X, Y = segment.Y, Z = segment.Z,
                    RotationX = segment.RotationX,
                    RotationY = segment.RotationY,
                    RotationZ = segment.RotationZ,
                    Tilt = segment.Tilt,
                    Span = segment.Span,
                    SourceFile = segment.SourceFile,
                    SourceLine = segment.SourceLine
                };
            }
        }

        private static List<string> SplitArguments(string command)
        {
            var result = new List<string>();
            if (String.IsNullOrEmpty(command)) return result;
            int open = command.IndexOf('(');
            int close = command.LastIndexOf(')');
            if (open < 0 || close <= open) return result;

            string body = command.Substring(open + 1, close - open - 1);
            int start = 0;
            int nesting = 0;
            char quote = '\0';
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || body[i - 1] != '\\')) quote = '\0';
                    continue;
                }

                if (c == '\'' || c == '"')
                {
                    quote = c;
                }
                else if (c == '(')
                {
                    nesting++;
                }
                else if (c == ')')
                {
                    nesting--;
                    if (nesting < 0) return new List<string>();
                }
                else if (c == ',' && nesting == 0)
                {
                    result.Add(body.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }

            // Reject malformed argument lists instead of silently producing shifted values.
            if (quote != '\0' || nesting != 0) return new List<string>();
            result.Add(body.Substring(start).Trim());
            return result;
        }

        private static bool TryTrackKey(string source, out string value)
        {
            value = Unquote(source);
            return value.Length > 0;
        }

        private static bool TryNumber(string source, out double value)
        {
            return Double.TryParse(Unquote(source), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
                !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        private static bool TryInteger(string source, out int value)
        {
            double number;
            if (TryNumber(source, out number) && number >= Int32.MinValue &&
                number <= Int32.MaxValue && Math.Abs(number - Math.Round(number)) < 1e-8)
            {
                value = (int)Math.Round(number);
                return true;
            }
            value = 0;
            return false;
        }

        private static string Unquote(string source)
        {
            return (source ?? "").Trim().Trim('"', '\'').Trim();
        }

        private static string Location(BveRouteEvent item)
        {
            return Path.GetFileName(item.SourceFile ?? "map") + ":" + item.SourceLine;
        }
    }
}
