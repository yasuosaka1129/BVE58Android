using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Parsed references from the [Power] and [Brake] sections of a BVE
/// performance-curve file. Unknown keys are retained for future support.
/// </summary>
public sealed class BveVehiclePerformanceFile
{
    public string SourcePath;
    public readonly Dictionary<string, Dictionary<string, string>> Sections =
        new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();

    public string GetPath(string section, string key)
    {
        Dictionary<string, string> values;
        string value;
        return Sections.TryGetValue(section, out values) &&
            values.TryGetValue(key, out value) ? value : null;
    }
}

/// <summary>
/// Parses the documented section/key structure of a BVE vehicle performance
/// file. It deliberately does not guess undocumented values or control logic.
/// </summary>
public static class BveVehiclePerformanceFileParser
{
    private const int MaximumTextLength = 1024 * 1024;
    private const int MaximumSections = 32;
    private const int MaximumEntries = 256;
    private static readonly string[] SupportedKeys =
    {
        "Force", "MaxForce", "Current", "MaxCurrent", "NoLoadCurrent", "Params"
    };

    public static BveVehiclePerformanceFile Parse(string sourcePath, string text)
    {
        var result = new BveVehiclePerformanceFile
        {
            SourcePath = sourcePath ?? string.Empty
        };
        if (text == null || text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add(text == null
                ? "車両性能ファイルの内容がありません。"
                : "車両性能ファイルがサイズ上限を超えています。");
            return result;
        }

        string currentSection = string.Empty;
        int entries = 0;
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                if (!line.EndsWith("]", StringComparison.Ordinal) || line.Length < 3)
                {
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " セクション形式が不正です。");
                    currentSection = string.Empty;
                    continue;
                }
                currentSection = line.Substring(1, line.Length - 2).Trim();
                if (!string.Equals(currentSection, "Power", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(currentSection, "Brake", StringComparison.OrdinalIgnoreCase))
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " 未対応セクションを保持します: " + currentSection);
                if (!result.Sections.ContainsKey(currentSection))
                {
                    if (result.Sections.Count >= MaximumSections)
                    {
                        result.Diagnostics.Add("車両性能ファイルのセクション数が上限を超えました。");
                        break;
                    }
                    result.Sections.Add(currentSection,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                }
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals <= 0 || currentSection.Length == 0)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " セクション内の key=value として解釈できません。");
                continue;
            }

            string key = line.Substring(0, equals).Trim();
            string value = line.Substring(equals + 1).Trim().Trim('"');
            if (key.Length == 0 || value.Length == 0 ||
                key.Length > 64 || value.Length > 1024)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 項目名またはファイルパスが不正です。");
                continue;
            }

            Dictionary<string, string> section = result.Sections[currentSection];
            if (section.ContainsKey(key))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 重複した項目を無視しました: " + key);
                continue;
            }
            if (++entries > MaximumEntries)
            {
                result.Diagnostics.Add("車両性能ファイルの項目数が上限を超えました。");
                break;
            }
            section.Add(key, value);
            if (Array.IndexOf(SupportedKeys, key) < 0)
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 未対応項目を保持しました: " + key);
        }

        ValidateRequiredSections(result);
        return result;
    }

    private static void ValidateRequiredSections(BveVehiclePerformanceFile file)
    {
        string[] required = { "Force", "Current" };
        string[] sections = { "Power", "Brake" };
        for (int s = 0; s < sections.Length; s++)
        {
            Dictionary<string, string> values;
            if (!file.Sections.TryGetValue(sections[s], out values))
            {
                file.Diagnostics.Add("[" + sections[s] + "] セクションがありません。");
                continue;
            }
            for (int k = 0; k < required.Length; k++)
                if (!values.ContainsKey(required[k]))
                    file.Diagnostics.Add("[" + sections[s] + "] " +
                        required[k] + " が指定されていません。");
        }
    }

    private static string StripComment(string line)
    {
        if (line == null) return string.Empty;
        int comment = line.IndexOf('#');
        return comment < 0 ? line : line.Substring(0, comment);
    }

    private static string Source(string path, int line)
    {
        return "[" + (string.IsNullOrEmpty(path) ? "PerformanceCurve" : path) +
            ":" + line + "]";
    }
}

/// <summary>
/// One speed row. Column zero is km/h; subsequent columns are independent
/// traction/current curves (one curve per column).
/// </summary>
public sealed class BveVehiclePerformanceRow
{
    public double SpeedKph;
    public double[] Values;
}

/// <summary>
/// Parsed BveTs Vehicle Performance Table 2.01.
/// Sampling is linear between adjacent speed rows as specified by BVE.
/// </summary>
public sealed class BveVehiclePerformanceTable
{
    public string SourcePath;
    public string Header;
    public string EncodingName;
    public readonly List<BveVehiclePerformanceRow> Rows =
        new List<BveVehiclePerformanceRow>();
    public readonly List<string> Diagnostics = new List<string>();
    public int CurveCount { get; internal set; }

    public bool TrySample(double speedKph, int curveIndex,
        out double value, out string diagnostic)
    {
        value = 0.0;
        diagnostic = string.Empty;
        if (Rows.Count == 0 || curveIndex < 0 || curveIndex >= CurveCount ||
            double.IsNaN(speedKph) || double.IsInfinity(speedKph))
        {
            diagnostic = "性能テーブルのサンプル指定が不正です。";
            return false;
        }

        if (Rows.Count == 1 || speedKph <= Rows[0].SpeedKph)
        {
            // A single-row table is a constant. NoLoadCurrent tables ship
            // as one row at 0 km/h; tapering them above the table speed
            // zeroed the no-load current at running speed and distorted
            // current limiting and jerk regulation.
            value = Rows[0].Values[curveIndex];
            return true;
        }
        int last = Rows.Count - 1;
        if (speedKph > Rows[last].SpeedKph)
        {
            // Unified out-of-table rule (2026-12-28): a multi-row table
            // contributes zero beyond its final speed row. Whether the
            // BVE core holds the final row or zeroes it cannot be
            // determined from the scenario files, so this is a stated
            // interpretation, chosen because holding residual force
            // with zero authored running resistance would accelerate
            // without bound. The previous estimated +6 km/h taper is
            // removed. Single-row tables stay constant (above), which
            // NoLoadCurrent tables rely on.
            value = 0.0;
            return true;
        }

        int low = 0;
        int high = last;
        while (high - low > 1)
        {
            int middle = low + (high - low) / 2;
            if (Rows[middle].SpeedKph <= speedKph) low = middle;
            else high = middle;
        }
        BveVehiclePerformanceRow a = Rows[low];
        BveVehiclePerformanceRow b = Rows[high];
        double ratio = (speedKph - a.SpeedKph) / (b.SpeedKph - a.SpeedKph);
        value = a.Values[curveIndex] +
            (b.Values[curveIndex] - a.Values[curveIndex]) * ratio;
        return true;
    }
}

public static class BveVehiclePerformanceTableParser
{
    private const int MaximumTextLength = 8 * 1024 * 1024;
    private const int MaximumRows = 200000;
    private const int MaximumColumns = 129;

    public static bool IsSupportedHeader(string header)
    {
        return string.Equals(header,
                "BveTs Vehicle Performance Table 2.01",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(header,
                "BveTs Vehicle Performance Table 2.00",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(header,
                "BveTs Vehicle Performance Table 1.00",
                StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extracts the charset name from a CSV-padded table header field
    /// ("Shift_JIS,,,," / ",,,," / ""). An empty field means UTF-8.
    /// </summary>
    public static string NormalizeHeaderEncodingName(string field)
    {
        string name = (field ?? string.Empty).Trim();
        int comma = name.IndexOf(',');
        if (comma >= 0)
            name = name.Substring(0, comma).Trim();
        return name.Length == 0 ? "utf-8" : name;
    }

    public static BveVehiclePerformanceTable Parse(string sourcePath, string text)
    {
        var result = new BveVehiclePerformanceTable
        {
            SourcePath = sourcePath ?? string.Empty
        };
        if (text == null || text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add(text == null
                ? "性能テーブルの内容がありません。"
                : "性能テーブルがサイズ上限を超えています。");
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int headerLine = -1;
        string headerText = string.Empty;
        for (int i = 0; i < lines.Length; i++)
        {
            string candidate = lines[i].Trim().TrimStart('\uFEFF');
            if (candidate.Length == 0 || candidate.StartsWith("#", StringComparison.Ordinal))
                continue;
            headerLine = i;
            headerText = candidate;
            break;
        }

        int colon = headerText.IndexOf(':');
        string format = (colon < 0 ? headerText :
            headerText.Substring(0, colon)).Trim().TrimEnd(',').Trim();
        // Real packs still ship 1.00 tables (measured in the Osaka
        // Monorail data) alongside 2.01; the row layout is the same.
        if (headerLine < 0 || !IsSupportedHeader(format))
        {
            result.Diagnostics.Add("性能テーブルのヘッダーが不正です: " +
                headerText);
            return result;
        }
        result.Header = format;
        result.EncodingName = NormalizeHeaderEncodingName(
            colon < 0 ? null : headerText.Substring(colon + 1));
        if (result.EncodingName.IndexOfAny(new[] { ' ', '\t' }) >= 0)
        {
            result.Diagnostics.Add("性能テーブルの文字コード指定が不正です。");
            return result;
        }

        int expectedColumns = -1;
        double previousSpeed = double.NegativeInfinity;
        for (int i = headerLine + 1; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;
            string[] fields = line.Split(',');
            if (fields.Length < 2 || fields.Length > MaximumColumns)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 列数が不正です。");
                continue;
            }
            if (expectedColumns < 0) expectedColumns = fields.Length;
            else if (fields.Length != expectedColumns)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 行ごとの列数が一致しません。");
                continue;
            }

            double speed;
            if (!TryNumber(fields[0], out speed) || speed < 0.0 ||
                speed <= previousSpeed)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 速度は有限の非負値で、昇順に指定してください。");
                continue;
            }

            var values = new double[fields.Length - 1];
            bool valid = true;
            for (int column = 1; column < fields.Length; column++)
            {
                if (!TryNumber(fields[column], out values[column - 1]))
                {
                    valid = false;
                    break;
                }
            }
            if (!valid)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 性能値に不正な数値があります。");
                continue;
            }
            if (result.Rows.Count >= MaximumRows)
            {
                result.Diagnostics.Add("性能テーブルの行数が上限を超えました。");
                break;
            }

            result.Rows.Add(new BveVehiclePerformanceRow
            {
                SpeedKph = speed,
                Values = values
            });
            previousSpeed = speed;
        }

        if (result.Rows.Count < 2)
            result.Diagnostics.Add("性能テーブルには2行以上の速度データが必要です。");
        if (expectedColumns > 0)
            result.CurveCount = expectedColumns - 1;
        return result;
    }

    private static bool TryNumber(string text, out double value)
    {
        return double.TryParse((text ?? string.Empty).Trim(),
            NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static string StripComment(string line)
    {
        int comment = (line ?? string.Empty).IndexOf('#');
        return comment < 0 ? (line ?? string.Empty) : line.Substring(0, comment);
    }

    private static string Source(string path, int line)
    {
        return "[" + (string.IsNullOrEmpty(path) ? "PerformanceTable" : path) +
            ":" + line + "]";
    }
}

/// <summary>
/// Loads the performance file and its speed-table references from Scenarios.
/// This first implementation loads Force and Current for Power and Brake;
/// MaxForce/MaxCurrent/NoLoadCurrent/Params references are resolved and kept
/// for the next implementation phase.
/// </summary>
public static class BveVehiclePerformanceLoader
{
    private const int MaximumFileBytes = 8 * 1024 * 1024;

    public sealed class Result
    {
        public BveVehiclePerformanceFile File;
        public readonly Dictionary<string, BveVehiclePerformanceTable> Tables =
            new Dictionary<string, BveVehiclePerformanceTable>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> ResolvedReferences =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, BveVehicleStepParameterTable> StepParameters =
            new Dictionary<string, BveVehicleStepParameterTable>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Diagnostics = new List<string>();
        /// <summary>
        /// True when the Power tables are a plugin dummy (for example the
        /// Hankyu 3300-series tables with 1001 curves where
        /// Force = Current = curve index x 100 in a single row, meant for
        /// an ATS plugin to drive the internal notch directly). The
        /// power performance then exists only inside the plugin DLL and
        /// cannot be reproduced from source files, so the runtime
        /// applies zero tractive force (no synthesized nominal model)
        /// while still using a real Brake table when present.
        /// </summary>
        public bool HasDummyPowerTable;
        /// <summary>Same dummy shape on the Brake tables.</summary>
        public bool HasDummyBrakeTable;
        /// <summary>
        /// Plugin performance configuration resolved from the vehicle
        /// Ats reference (RC_*.csv/ini, FWCHParam.txt), or null when
        /// the pack ships none that could be read.
        /// </summary>
        public BvePluginPerformanceConfig PluginConfig;
    }

    public static Result Load(IBveScenarioTree tree, string performanceFilePath)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        var result = new Result();
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            performanceFilePath, out normalized))
        {
            result.Diagnostics.Add("PerformanceCurve のパスが不正です。");
            return result;
        }

        byte[] bytes;
        try { bytes = tree.ReadAllBytes(normalized); }
        catch (Exception ex)
        {
            result.Diagnostics.Add("車両性能ファイルを読み込めません: " + ex.Message);
            return result;
        }
        string text;
        if (!TryDecodeUtf8(bytes, out text, result.Diagnostics, normalized))
            return result;

        result.File = BveVehiclePerformanceFileParser.Parse(normalized, text);
        result.Diagnostics.AddRange(result.File.Diagnostics);

        var references = new List<BveScenarioReference>();
        var referenceKeys = new List<string>();
        foreach (KeyValuePair<string, Dictionary<string, string>> section in result.File.Sections)
        {
            foreach (KeyValuePair<string, string> item in section.Value)
            {
                bool supported = item.Key.Equals("Force", StringComparison.OrdinalIgnoreCase) ||
                    item.Key.Equals("MaxForce", StringComparison.OrdinalIgnoreCase) ||
                    item.Key.Equals("Current", StringComparison.OrdinalIgnoreCase) ||
                    item.Key.Equals("MaxCurrent", StringComparison.OrdinalIgnoreCase) ||
                    item.Key.Equals("NoLoadCurrent", StringComparison.OrdinalIgnoreCase) ||
                    item.Key.Equals("Params", StringComparison.OrdinalIgnoreCase);
                if (!supported) continue;

                string key = section.Key + "." + item.Key;
                references.Add(new BveScenarioReference { Path = item.Value, Weight = 1f });
                referenceKeys.Add(key);
            }
        }

        List<BveResolvedReference> resolved;
        IBveScenarioSelectiveTree selectiveTree = tree as IBveScenarioSelectiveTree;
        if (selectiveTree != null)
        {
            // Resolve only the declared performance-table files. On Android,
            // walking every folder in Scenarios here can stall the launch UI.
            resolved = BveScenarioReferenceResolver.Resolve(
                normalized, references, selectiveTree);
        }
        else
        {
            var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string item;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out item))
                        available.Add(item);
                }
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add("Scenarios 内のファイル一覧を取得できません: " + ex.Message);
                return result;
            }

            resolved = BveScenarioReferenceResolver.Resolve(
                normalized, references, available);
        }
        for (int i = 0; i < resolved.Count && i < referenceKeys.Count; i++)
        {
            BveResolvedReference reference = resolved[i];
            string key = referenceKeys[i];
            if (!reference.Exists)
            {
                result.Diagnostics.Add(key + ": " + reference.Diagnostic);
                continue;
            }
            result.ResolvedReferences[key] = reference.ResolvedPath;

            int separator = key.IndexOf('.');
            string itemName = separator < 0 ? key : key.Substring(separator + 1);
            if (itemName.Equals("Params", StringComparison.OrdinalIgnoreCase))
            {
                BveVehicleStepParameterTable parameters =
                    LoadStepParameters(tree, reference.ResolvedPath, result.Diagnostics);
                if (parameters != null)
                    result.StepParameters[key] = parameters;
            }
            else if (itemName.Equals("Force", StringComparison.OrdinalIgnoreCase) ||
                itemName.Equals("MaxForce", StringComparison.OrdinalIgnoreCase) ||
                itemName.Equals("Current", StringComparison.OrdinalIgnoreCase) ||
                itemName.Equals("MaxCurrent", StringComparison.OrdinalIgnoreCase) ||
                itemName.Equals("NoLoadCurrent", StringComparison.OrdinalIgnoreCase))
            {
                BveVehiclePerformanceTable table =
                    LoadTable(tree, reference.ResolvedPath, result.Diagnostics);
                if (table != null)
                    result.Tables[key] = table;
            }
        }

        ValidateTableCompatibility(result, "Power");
        ValidateTableCompatibility(result, "Brake");
        result.HasDummyPowerTable = IsDummyTable(result, "Power");
        result.HasDummyBrakeTable = IsDummyTable(result, "Brake");
        if (result.HasDummyPowerTable)
            result.Diagnostics.Add(
                "性能: 力行表なし（DLL内のみ）。推定で補わず" +
                "引張力0として扱います。");
        if (result.HasDummyBrakeTable)
            result.Diagnostics.Add(
                "性能: 電気ブレーキ表なし（DLL内のみ）。" +
                "空気ブレーキのみで扱います。");
        return result;
    }

    private static BveVehiclePerformanceTable LoadTable(
        IBveScenarioTree tree, string path, List<string> diagnostics)
    {
        byte[] bytes;
        try { bytes = tree.ReadAllBytes(path); }
        catch (Exception ex)
        {
            diagnostics.Add(path + " を読み込めません: " + ex.Message);
            return null;
        }
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            diagnostics.Add(path + " が空、またはサイズ上限を超えています。");
            return null;
        }

        string text = DecodeTableBytes(bytes, path, diagnostics);
        if (text == null) return null;

        BveVehiclePerformanceTable table =
            BveVehiclePerformanceTableParser.Parse(path, text);
        diagnostics.AddRange(table.Diagnostics);
        return table;
    }

    private static BveVehicleStepParameterTable LoadStepParameters(
        IBveScenarioTree tree, string path, List<string> diagnostics)
    {
        byte[] bytes;
        try { bytes = tree.ReadAllBytes(path); }
        catch (Exception ex)
        {
            diagnostics.Add(path + " を読み込めません: " + ex.Message);
            return null;
        }
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            diagnostics.Add(path + " が空、またはサイズ上限を超えています。");
            return null;
        }

        string text = DecodeTableBytes(bytes, path, diagnostics);
        if (text == null) return null;

        BveVehicleStepParameterTable table =
            BveVehicleStepParameterTableParser.Parse(path, text);
        diagnostics.AddRange(table.Diagnostics);
        return table;
    }

    private static bool IsDummyTable(Result result, string section)
    {
        BveVehiclePerformanceTable force;
        BveVehiclePerformanceTable current;
        if (!result.Tables.TryGetValue(section + ".Force", out force) ||
            !result.Tables.TryGetValue(section + ".Current", out current))
            return false;
        // Column-count overflow or a missing/short table leaves no usable
        // curves (the 3300-series dummy has 1002 columns, over the parser
        // cap, so no rows survive).
        if (force.CurveCount < 1 || current.CurveCount < 1 ||
            force.Rows.Count < 2 || current.Rows.Count < 2)
            return true;
        // Force identical to Current in a single speed row is the other
        // dummy shape: the plugin sets force by choosing the curve whose
        // index encodes it.
        if (force.Rows.Count == 1 && current.Rows.Count == 1 &&
            force.CurveCount == current.CurveCount &&
            force.CurveCount > 8)
        {
            double[] forceValues = force.Rows[0].Values;
            double[] currentValues = current.Rows[0].Values;
            bool identical = true;
            for (int i = 0; i < forceValues.Length; i++)
                if (forceValues[i] != currentValues[i])
                {
                    identical = false;
                    break;
                }
            if (identical)
                return true;
        }
        return false;
    }

    private static void ValidateTableCompatibility(Result result, string section)
    {
        BveVehiclePerformanceTable force;
        BveVehiclePerformanceTable current;
        bool hasForce = result.Tables.TryGetValue(section + ".Force", out force);
        bool hasCurrent = result.Tables.TryGetValue(section + ".Current", out current);
        if (hasForce && hasCurrent && force.CurveCount != current.CurveCount)
            result.Diagnostics.Add("[" + section +
                "] Force と Current の特性曲線数が一致しません。");

        if (hasForce)
        {
            foreach (string key in new[] { "MaxForce", "Current", "MaxCurrent", "NoLoadCurrent" })
            {
                BveVehiclePerformanceTable other;
                if (result.Tables.TryGetValue(section + "." + key, out other) &&
                    other.CurveCount != force.CurveCount)
                    result.Diagnostics.Add("[" + section + "] Force と " + key +
                        " の特性曲線数が一致しません。");
            }

            BveVehicleStepParameterTable parameters;
            if (result.StepParameters.TryGetValue(section + ".Params", out parameters) &&
                parameters.CurveCount != force.CurveCount)
                result.Diagnostics.Add("[" + section +
                    "] Force と Params の特性曲線数が一致しません。");
        }
    }

    /// <summary>
    /// Decodes one performance table. A byte-order mark (UTF-8 / UTF-16LE /
    /// UTF-16BE) or a BOM-less UTF-16 byte pattern takes precedence over
    /// the header, because the header itself cannot be read as ASCII in
    /// UTF-16 (the 9300-series power tables ship as UTF-16LE with BOM and
    /// no charset declaration, and previously fell back to the simplified
    /// motion model). Otherwise the header charset is honoured, with
    /// strict UTF-8 preferred and Windows-31J as the legacy fallback.
    /// </summary>
    private static string DecodeTableBytes(
        byte[] bytes, string path, List<string> diagnostics)
    {
        try
        {
            if (HasByteOrderMark(bytes) ||
                BveTextEncodingDecoder.IsLikelyUtf16(bytes))
                return StripByteOrderMark(
                    BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j"));

            string header = FirstNonEmptyLine(bytes);
            int colon = header.IndexOf(':');
            string encoding = BveVehiclePerformanceTableParser
                .NormalizeHeaderEncodingName(
                    colon < 0 ? null : header.Substring(colon + 1));
            if (encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase) ||
                encoding.Equals("utf8", StringComparison.OrdinalIgnoreCase))
                return StripByteOrderMark(
                    BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j"));
            return StripByteOrderMark(
                BveTextEncodingDecoder.Decode(bytes, encoding));
        }
        catch (Exception ex)
        {
            diagnostics.Add(path + " の文字コード変換に失敗しました: " + ex.Message);
            return null;
        }
    }

    private static bool HasByteOrderMark(byte[] bytes)
    {
        return bytes != null &&
            ((bytes.Length >= 3 && bytes[0] == 0xEF &&
                bytes[1] == 0xBB && bytes[2] == 0xBF) ||
             (bytes.Length >= 2 &&
                ((bytes[0] == 0xFF && bytes[1] == 0xFE) ||
                 (bytes[0] == 0xFE && bytes[1] == 0xFF))));
    }

    private static string StripByteOrderMark(string text)
    {
        return text != null && text.Length > 0 && text[0] == '\uFEFF'
            ? text.Substring(1) : text;
    }

    private static bool TryDecodeUtf8(byte[] bytes, out string text,
        List<string> diagnostics, string path)
    {
        text = null;
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            diagnostics.Add(path + " が空、またはサイズ上限を超えています。");
            return false;
        }
        try
        {
            // The performance-curve index file itself may be UTF-16 or
            // Shift_JIS in real packs, not only UTF-8.
            text = StripByteOrderMark(
                BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j"));
            return true;
        }
        catch (Exception ex)
        {
            diagnostics.Add(path + " の文字コード変換に失敗しました: " +
                ex.Message);
            return false;
        }
    }

    private static string FirstNonEmptyLine(byte[] bytes)
    {
        int offset = bytes.Length >= 3 && bytes[0] == 0xEF &&
            bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        string head = Encoding.ASCII.GetString(bytes, offset,
            Math.Min(bytes.Length - offset, 256));
        string[] lines = head.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal))
                return line;
        }
        return string.Empty;
    }
}
