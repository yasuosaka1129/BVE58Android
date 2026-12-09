using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Parsed metadata from a BVE Scenario text file.
/// This parser handles scenario metadata only; it does not parse route commands.
/// </summary>
[Serializable]
public sealed class BveScenarioInfo
{
    public string SourceName;
    public string Title;
    public string RouteTitle;
    public string VehicleTitle;
    public string Author;
    public string Comment;
    public string ImagePath;
    public List<BveScenarioReference> Routes = new List<BveScenarioReference>();
    public List<BveScenarioReference> Vehicles = new List<BveScenarioReference>();

    // Populated by BveScenarioCatalog after scanning the selected Scenarios tree.
    // These paths are normalized and remain relative to that tree.
    public List<BveResolvedReference> ResolvedRoutes = new List<BveResolvedReference>();
    public List<BveResolvedReference> ResolvedVehicles = new List<BveResolvedReference>();
    public string ResolvedImagePath;
    public List<string> Diagnostics = new List<string>();
}

[Serializable]
public sealed class BveScenarioReference
{
    public string Path;
    public float Weight = 1f;
}

/// <summary>
/// Reads the header metadata of BveTs Scenario files.
/// Handles key/value lines, comments, pipe-separated references and Windows paths.
/// Encoding conversion is supplied by the caller so Android SAF and desktop files
/// can use the same parser.
/// </summary>
public static class BveScenarioParser
{

    /// <summary>
    /// Recognizes the scenario signature after removing Unicode preamble,
    /// zero-width formatting characters and leading whitespace.
    /// </summary>
    public static bool IsScenarioHeaderLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return false;

        int start = 0;
        while (start < line.Length)
        {
            char ch = line[start];
            if (char.IsWhiteSpace(ch) || ch == '\uFEFF' || ch == '\u200B' ||
                ch == '\u200C' || ch == '\u200D' || ch == '\u2060' ||
                ch == '\u0000')
            {
                start++;
                continue;
            }
            break;
        }

        const string signature = "BveTs Scenario";
        if (line.Length - start < signature.Length) return false;
        return string.Compare(line, start, signature, 0, signature.Length,
            StringComparison.OrdinalIgnoreCase) == 0;
    }

    public static BveScenarioInfo Parse(string sourceName, string text)
    {
        var result = new BveScenarioInfo { SourceName = sourceName ?? string.Empty };

        if (string.IsNullOrEmpty(text))
        {
            result.Diagnostics.Add("シナリオファイルが空です。");
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerFound = false;

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = StripScenarioComment(lines[i]).Trim().TrimStart('\uFEFF');
            if (raw.Length == 0 || raw.StartsWith(";", StringComparison.Ordinal))
                continue;

            if (!headerFound)
            {
                if (IsScenarioHeaderLine(raw))
                {
                    headerFound = true;
                    continue;
                }

                result.Diagnostics.Add("BveTs Scenario形式のヘッダーが見つかりません。");
                return result;
            }

            int equals = raw.IndexOf('=');
            if (equals <= 0)
                continue;

            string key = raw.Substring(0, equals).Trim();
            string value = raw.Substring(equals + 1).Trim();

            switch (key.ToLowerInvariant())
            {
                case "title":
                    result.Title = value;
                    break;
                case "routetitle":
                    result.RouteTitle = value;
                    break;
                case "vehicletitle":
                    result.VehicleTitle = value;
                    break;
                case "author":
                    result.Author = value;
                    break;
                case "comment":
                    result.Comment = value;
                    break;
                case "image":
                    result.ImagePath = NormalizeRelativePath(value);
                    break;
                case "route":
                    ParseReferences(value, result.Routes, result.Diagnostics, "Route");
                    break;
                case "vehicle":
                    ParseReferences(value, result.Vehicles, result.Diagnostics, "Vehicle");
                    break;
            }
        }

        if (!headerFound)
            result.Diagnostics.Add("BveTs Scenario形式のヘッダーが見つかりません。");
        if (string.IsNullOrWhiteSpace(result.Title))
            result.Diagnostics.Add("Title が指定されていません。");
        if (result.Routes.Count == 0)
            result.Diagnostics.Add("Route の参照先がありません。");

        return result;
    }

    /// <summary>
    /// Decodes scenario bytes. The supplied Osaka sample declares Shift_JIS.
    /// On Unity runtimes without code-page 932 support, add a compatible
    /// code-pages provider/package or supply decoded text from the platform layer.
    /// </summary>
    public static string Decode(byte[] bytes, string encodingName)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        return BveTextEncodingDecoder.Decode(bytes, encodingName);
    }

    /// <summary>
    /// BVE Scenario files treat both # and ; as comments through end of line.
    /// A quoted value is preserved so comment characters inside it are data.
    /// </summary>
    private static string StripScenarioComment(string line)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (ch == '"' || ch == '\'')
            {
                if (quote == '\0') quote = ch;
                else if (quote == ch)
                {
                    if (i + 1 < line.Length && line[i + 1] == ch)
                    {
                        i++;
                        continue;
                    }
                    quote = '\0';
                }
                continue;
            }
            if (quote == '\0' && (ch == '#' || ch == ';'))
                return line.Substring(0, i);
        }
        return line;
    }

    private static void ParseReferences(string value, List<BveScenarioReference> output,
        List<string> diagnostics, string key)
    {
        string[] entries = value.Split('|');
        for (int i = 0; i < entries.Length; i++)
        {
            string entry = entries[i].Trim();
            if (entry.Length == 0) continue;

            // BVE scenario references may append a weight, e.g. "path.txt * 5".
            int star = entry.LastIndexOf('*');
            float weight = 1f;
            string path = entry;
            if (star >= 0)
            {
                string weightText = entry.Substring(star + 1).Trim();
                float parsed;
                if (float.TryParse(weightText, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out parsed) &&
                    !float.IsNaN(parsed) && !float.IsInfinity(parsed) && parsed >= 0f)
                {
                    weight = parsed;
                    path = entry.Substring(0, star).Trim();
                }
                else
                {
                    diagnostics.Add(key + " の重みを解析できません: " + entry);
                    continue;
                }
            }

            path = NormalizeRelativePath(path);
            if (path.Length == 0)
            {
                diagnostics.Add(key + " に空の参照先があります。");
                continue;
            }

            output.Add(new BveScenarioReference { Path = path, Weight = weight });
        }
    }

    public static string NormalizeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        return path.Trim().Trim('"').Replace('\\', '/');
    }
}
