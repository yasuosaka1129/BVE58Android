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
    /// Conservative BVE Scenario/Map reader. It parses data commands only;
    /// it never executes scripts or Windows plugin DLLs.
    /// </summary>
    public sealed class BveMapParser
    {
        private static readonly Regex ScenarioField = new Regex(
            @"(?im)^\s*(Route|Title)\s*=\s*(.*?)\s*$",
            RegexOptions.Compiled);
        private static readonly Regex IncludeCall = new Regex(
            @"(?i)\bInclude\s*\(\s*[""']([^""']+)[""']\s*\)",
            RegexOptions.Compiled);

        private readonly HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly BveRouteDocument route = new BveRouteDocument();

        public BveRouteDocument LoadScenario(string scenarioPath)
        {
            visited.Clear();
            route.MapFiles.Clear();
            route.Events.Clear();
            route.Diagnostics.Clear();
            route.LengthMeters = 0;
            route.ScenarioPath = Path.GetFullPath(scenarioPath);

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

            if (!fields.ContainsKey("Route") || String.IsNullOrWhiteSpace(fields["Route"]))
            {
                route.Diagnostics.Add("Scenario has no Route assignment.");
                return route;
            }

            string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(scenarioPath));
            foreach (string reference in fields["Route"].Split('|'))
            {
                string relative = reference.Split('*')[0].Trim();
                if (relative.Length == 0) continue;
                string mapPath = ResolveSafe(baseDirectory, relative);
                if (mapPath == null || !File.Exists(mapPath))
                {
                    route.Diagnostics.Add("Route file not found or invalid path: " + relative);
                    continue;
                }
                ParseMap(mapPath, 0.0, 0);
            }

            route.Events.Sort((a, b) => a.DistanceMeters.CompareTo(b.DistanceMeters));
            route.LengthMeters = route.Events.Count == 0 ? 0.0 :
                route.Events.Max(e => e.DistanceMeters);
            return route;
        }

        private void ParseMap(string path, double offset, int depth)
        {
            if (depth > 64)
            {
                route.Diagnostics.Add("Include nesting limit exceeded: " + path);
                return;
            }

            string fullPath = Path.GetFullPath(path);
            if (!visited.Add(fullPath)) return;
            route.MapFiles.Add(fullPath);

            string[] lines;
            try { lines = File.ReadAllLines(fullPath, DetectEncoding(fullPath)); }
            catch (Exception ex)
            {
                route.Diagnostics.Add("Cannot read map " + fullPath + ": " + ex.Message);
                return;
            }

            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = StripSlashComment(lines[lineIndex]).Trim();
                if (line.Length == 0 || line.StartsWith(";")) continue;

                int comma = FindOutsideQuotes(line, ',');
                if (comma < 0) continue;

                double localDistance;
                if (!Double.TryParse(line.Substring(0, comma).Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out localDistance) ||
                    Double.IsNaN(localDistance) || Double.IsInfinity(localDistance))
                    continue;

                double distance = Math.Max(0.0, offset + localDistance);
                foreach (string commandText in SplitCommands(line.Substring(comma + 1)))
                {
                    Match include = IncludeCall.Match(commandText);
                    if (include.Success)
                    {
                        string child = ResolveSafe(Path.GetDirectoryName(fullPath), include.Groups[1].Value);
                        if (child == null || !File.Exists(child))
                            route.Diagnostics.Add(Path.GetFileName(fullPath) + ":" + (lineIndex + 1) +
                                " Include not found: " + include.Groups[1].Value);
                        else
                            ParseMap(child, distance, depth + 1);
                        continue;
                    }

                    string command = commandText.Split('(')[0].Split('=')[0].Trim();
                    if (command.Length == 0) continue;
                    route.Events.Add(new BveRouteEvent {
                        DistanceMeters = distance,
                        Command = command,
                        Arguments = commandText,
                        SourceFile = fullPath,
                        SourceLine = lineIndex + 1,
                        Category = Classify(command)
                    });
                }
            }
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
            if (name.Contains("structure")) return BveCommandCategory.Structure;
            if (name.Contains("sound")) return BveCommandCategory.Sound;
            if (name.Contains("track")) return BveCommandCategory.Track;
            return BveCommandCategory.Other;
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

        private static string StripSlashComment(string source)
        {
            char quote = '\0';
            for (int i = 0; i + 1 < source.Length; i++)
            {
                char c = source[i];
                if (quote != '\0')
                {
                    if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = '\0';
                }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '/' && source[i + 1] == '/') return source.Substring(0, i);
            }
            return source;
        }

        private static string ResolveSafe(string directory, string relative)
        {
            try
            {
                string normalized = relative.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(normalized)) return null;
                string root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
                string candidate = Path.GetFullPath(Path.Combine(directory, normalized));
                return candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? candidate : null;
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
                // Legacy Japanese BVE route files are commonly encoded in Windows-932.
                return Encoding.GetEncoding(932);
            }
        }

        private static string ReadText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch { return Encoding.GetEncoding(932).GetString(bytes); }
        }

        private static string Unquote(string value)
        {
            return value.Trim().Trim('"', '\'');
        }
    }
}
