using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Performance values that live in plugin configuration files next to
/// the vehicle Ats DLL, recovered from the scenario source files
/// instead of estimating them (2026-12-28 instruction):
///  - ResistanceControllerPlugIn RC_*.csv / RC_*.ini (Hankyu 5300/6300
///    series): per-curve RequiredNotch (in handle-notch units),
///    Stepdelay, CurrentLimitingValue and the low-notch
///    AdjustCurrentLimiting rate.
///  - FWCHParam.txt (Hankyu 7000/7300 series): internal-notch ceilings
///    per handle notch (Step.SeriesLast/ParaLast/FW_P3/FW_P4/FW_P5),
///    the step-up time constant and Low/Mid/High current limits.
/// Fields stay empty when the pack ships no readable configuration;
/// the runtime then uses the Params.csv values exactly as authored
/// (a current limit of 0 means no limit) and applies no estimated
/// substitute.
/// </summary>
public sealed class BvePluginPerformanceConfig
{
    public string SourceDescription = string.Empty;
    public readonly List<string> Diagnostics = new List<string>();

    /// <summary>
    /// RC table rows renamed to the Params.csv row names, replacing
    /// the Power.Params rows when the curve counts match.
    /// </summary>
    public BveVehicleStepParameterTable PowerStepParameters;

    public bool HasAdjustCurrentLimiting;
    public int AdjustCurrentLimitingMaxNotch;
    public double AdjustCurrentLimitingRate;

    public bool HasFwCh;
    /// <summary>TimeConstant.StepUp converted from ms to seconds.</summary>
    public double FwStepDelaySeconds;
    /// <summary>
    /// Internal-notch ceiling by handle notch (index 1..5), -1 when
    /// the file does not determine that handle notch. P1 maps to
    /// Step.SeriesLast and P2 to Step.ParaLast; P3/P4/P5 map to
    /// Step.FW_P3/FW_P4/FW_P5 by name. The P1/P2 assignment is an
    /// interpretation (the DLL is not readable) and is reported as
    /// retained estimation.
    /// </summary>
    public readonly int[] FwInternalNotchCeilingByHandle =
        { -1, -1, -1, -1, -1, -1 };
    public int FwSeriesLastInternalNotch = -1;
    public int FwParaLastInternalNotch = -1;
    public double FwLowCurrentLimitA;
    public double FwMidCurrentLimitA;
    public double FwHighCurrentLimitA;

    /// <summary>
    /// Low-notch current-limit factor from [AdjustCurrentLimiting].
    /// The exact DLL formula is not in the source files; the
    /// interpretation used is a linear ramp from Rate at notch 0 to
    /// 1.0 at MaxNotch (Rate=0.8, MaxNotch=3 gives P1=0.867,
    /// P2=0.933, P3+=1.0). Reported as retained estimation.
    /// </summary>
    public double AdjustCurrentLimitFactor(int handleNotch)
    {
        if (!HasAdjustCurrentLimiting ||
            AdjustCurrentLimitingMaxNotch <= 0 ||
            handleNotch >= AdjustCurrentLimitingMaxNotch)
            return 1.0;
        if (handleNotch <= 0)
            return AdjustCurrentLimitingRate;
        return AdjustCurrentLimitingRate +
            (1.0 - AdjustCurrentLimitingRate) * handleNotch /
            AdjustCurrentLimitingMaxNotch;
    }

    /// <summary>
    /// FWCH current limit for a curve whose RequiredNotch_Up is the
    /// given internal notch. Region assignment is an interpretation:
    /// series region (at or below Step.SeriesLast) uses
    /// LowCurrentLimit, parallel region (at or below Step.ParaLast)
    /// uses MidCurrentLimit, weak-field above that uses
    /// HighCurrentLimit. 0 means the file authored no limit.
    /// </summary>
    public double FwCurrentLimitForInternalNotch(double internalNotch)
    {
        if (!HasFwCh)
            return 0.0;
        if (FwSeriesLastInternalNotch >= 0 &&
            internalNotch <= FwSeriesLastInternalNotch)
            return FwLowCurrentLimitA;
        if (FwParaLastInternalNotch >= 0 &&
            internalNotch <= FwParaLastInternalNotch)
            return FwMidCurrentLimitA;
        return FwHighCurrentLimitA;
    }
}

public static class BvePluginPerformanceConfigLoader
{
    private const int MaximumFileBytes = 2 * 1024 * 1024;

    /// <summary>
    /// Resolves the vehicle Ats reference, reads detailmodules.txt in
    /// the same directory, and loads RC_*.csv/ini or FWCHParam.txt
    /// when the corresponding plugin is listed. Returns null when no
    /// plugin performance configuration could be read.
    /// </summary>
    public static BvePluginPerformanceConfig Load(
        IBveScenarioTree tree, string vehicleFilePath, string atsReference)
    {
        if (tree == null || string.IsNullOrEmpty(vehicleFilePath) ||
            string.IsNullOrEmpty(atsReference))
            return null;
        var config = new BvePluginPerformanceConfig();
        string atsPath = Resolve(tree, vehicleFilePath, atsReference);
        string atsDirectory = DirectoryOf(
            atsPath ?? CombineReference(vehicleFilePath, atsReference));
        if (atsDirectory == null)
            return null;
        string detailPath = atsDirectory.Length == 0
            ? "detailmodules.txt" : atsDirectory + "/detailmodules.txt";
        string detailText = ReadText(tree, detailPath);
        var modules = new List<string>();
        if (detailText != null)
        {
            string[] lines = detailText.Replace("\r\n", "\n")
                .Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal))
                    continue;
                modules.Add(line);
            }
        }

        for (int i = 0; i < modules.Count; i++)
        {
            string module = modules[i].Replace('\\', '/');
            string fileName = FileNameOf(module);
            if (fileName.StartsWith("RC_", StringComparison.OrdinalIgnoreCase) &&
                fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                string stem = fileName.Substring(0, fileName.Length - 4);
                string moduleDirectory = DirectoryOf(
                    CombineReference(detailPath, module));
                LoadResistanceController(tree, moduleDirectory, stem, config);
            }
            else if (fileName.Equals("FWCH.dll", StringComparison.OrdinalIgnoreCase))
            {
                LoadFwCh(tree, atsDirectory, config);
            }
        }
        // FWCHParam.txt sits next to the Ats DLL even when
        // detailmodules.txt is missing; probe it directly.
        if (!config.HasFwCh)
            LoadFwCh(tree, atsDirectory, config);

        if (config.PowerStepParameters == null && !config.HasFwCh &&
            !config.HasAdjustCurrentLimiting)
            return null;
        return config;
    }

    private static void LoadResistanceController(
        IBveScenarioTree tree, string directory, string stem,
        BvePluginPerformanceConfig config)
    {
        if (directory == null)
            return;
        string csvPath = directory.Length == 0
            ? stem + ".csv" : directory + "/" + stem + ".csv";
        string csvText = ReadText(tree, csvPath);
        if (csvText != null)
        {
            BveVehicleStepParameterTable table =
                ParseResistanceControllerTable(csvPath, csvText);
            if (table != null && table.CurveCount > 0)
            {
                config.PowerStepParameters = table;
                AppendSource(config, stem + ".csv");
                config.Diagnostics.Add(
                    "プラグイン設定 " + csvPath +
                    " から RequiredNotch/Stepdelay/限流を参照します。");
            }
        }
        string iniPath = directory.Length == 0
            ? stem + ".ini" : directory + "/" + stem + ".ini";
        string iniText = ReadText(tree, iniPath);
        if (iniText != null)
        {
            Dictionary<string, string> adjust =
                ParseIniSection(iniText, "AdjustCurrentLimiting");
            double maxNotch;
            double rate;
            if (adjust != null &&
                TryGetDouble(adjust, "MaxNotch", out maxNotch) &&
                TryGetDouble(adjust, "Rate", out rate))
            {
                config.HasAdjustCurrentLimiting = true;
                config.AdjustCurrentLimitingMaxNotch = (int)maxNotch;
                config.AdjustCurrentLimitingRate = rate;
                AppendSource(config, stem + ".ini");
            }
        }
    }

    /// <summary>
    /// Parses an RC_*.csv performance table. Row names are mapped to
    /// the Params.csv names (Stepdelay_Up_On -&gt; StepDelay_Up,
    /// Stepdelay_Down_On -&gt; StepDelay_Down); other rows keep their
    /// authored names.
    /// </summary>
    public static BveVehicleStepParameterTable ParseResistanceControllerTable(
        string sourcePath, string text)
    {
        if (text == null)
            return null;
        var table = new BveVehicleStepParameterTable
        {
            SourcePath = sourcePath ?? string.Empty,
            Header = "Resistance Controller Plugin Performance Table"
        };
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n');
        int expectedColumns = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                continue;
            if (line.StartsWith("Resistance Controller",
                    StringComparison.OrdinalIgnoreCase))
                continue;
            string[] fields = line.Split(',');
            if (fields.Length < 2)
                continue;
            string name = MapRowName(fields[0].Trim());
            if (name.Length == 0 || table.Rows.ContainsKey(name))
                continue;
            var values = new List<double>();
            bool valid = true;
            for (int column = 1; column < fields.Length; column++)
            {
                string field = fields[column].Trim();
                if (field.Length == 0)
                    continue;
                double value;
                if (!double.TryParse(field, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out value) ||
                    double.IsNaN(value) || double.IsInfinity(value))
                {
                    valid = false;
                    break;
                }
                values.Add(value);
            }
            if (!valid || values.Count == 0)
                continue;
            if (expectedColumns < 0)
                expectedColumns = values.Count;
            else if (values.Count != expectedColumns)
                continue;
            table.Rows.Add(name, new BveVehicleStepParameterRow
            {
                Name = name,
                Values = values.ToArray()
            });
        }
        if (expectedColumns > 0)
            table.CurveCount = expectedColumns;
        return table.Rows.Count == 0 ? null : table;
    }

    private static string MapRowName(string name)
    {
        if (name.Equals("Stepdelay_Up_On", StringComparison.OrdinalIgnoreCase))
            return "StepDelay_Up";
        if (name.Equals("Stepdelay_Down_On", StringComparison.OrdinalIgnoreCase))
            return "StepDelay_Down";
        return name;
    }

    private static void LoadFwCh(
        IBveScenarioTree tree, string atsDirectory,
        BvePluginPerformanceConfig config)
    {
        if (atsDirectory == null || config.HasFwCh)
            return;
        string path = atsDirectory.Length == 0
            ? "FWCHParam.txt" : atsDirectory + "/FWCHParam.txt";
        string text = ReadText(tree, path);
        if (text == null)
            return;
        if (ParseFwChParameters(text, config))
        {
            AppendSource(config, "FWCHParam.txt");
            config.Diagnostics.Add(
                "プラグイン設定 " + path +
                " から内部ノッチ上限・進段時間・限流を参照します。");
        }
    }

    /// <summary>Parses FWCHParam.txt key = value; lines.</summary>
    public static bool ParseFwChParameters(
        string text, BvePluginPerformanceConfig config)
    {
        if (text == null || config == null)
            return false;
        var values = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            int semicolon = line.IndexOf(';');
            if (semicolon >= 0)
                line = line.Substring(0, semicolon).Trim();
            int equals = line.IndexOf('=');
            if (equals <= 0)
                continue;
            string key = line.Substring(0, equals).Trim();
            double value;
            if (double.TryParse(line.Substring(equals + 1).Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value))
                values[key] = value;
        }
        double stepUpMs;
        if (!values.TryGetValue("TimeConstant.StepUp", out stepUpMs))
            return false;
        config.HasFwCh = true;
        config.FwStepDelaySeconds = stepUpMs / 1000.0;
        config.FwSeriesLastInternalNotch =
            GetInt(values, "Step.SeriesLast", -1);
        config.FwParaLastInternalNotch =
            GetInt(values, "Step.ParaLast", -1);
        config.FwInternalNotchCeilingByHandle[1] =
            config.FwSeriesLastInternalNotch;
        config.FwInternalNotchCeilingByHandle[2] =
            config.FwParaLastInternalNotch;
        config.FwInternalNotchCeilingByHandle[3] =
            GetInt(values, "Step.FW_P3", -1);
        config.FwInternalNotchCeilingByHandle[4] =
            GetInt(values, "Step.FW_P4", -1);
        config.FwInternalNotchCeilingByHandle[5] =
            GetInt(values, "Step.FW_P5", -1);
        double limit;
        config.FwLowCurrentLimitA =
            values.TryGetValue("LowCurrentLimit", out limit) ? limit : 0.0;
        config.FwMidCurrentLimitA =
            values.TryGetValue("MidCurrentLimit", out limit) ? limit : 0.0;
        config.FwHighCurrentLimitA =
            values.TryGetValue("HighCurrentLimit", out limit) ? limit : 0.0;
        return true;
    }

    private static int GetInt(
        Dictionary<string, double> values, string key, int fallback)
    {
        double value;
        return values.TryGetValue(key, out value) ? (int)value : fallback;
    }

    private static Dictionary<string, string> ParseIniSection(
        string text, string sectionName)
    {
        Dictionary<string, string> result = null;
        string current = null;
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal))
                continue;
            if (line.StartsWith("[", StringComparison.Ordinal) &&
                line.EndsWith("]", StringComparison.Ordinal))
            {
                current = line.Substring(1, line.Length - 2).Trim();
                if (current.Equals(sectionName, StringComparison.OrdinalIgnoreCase))
                    result = new Dictionary<string, string>(
                        StringComparer.OrdinalIgnoreCase);
                continue;
            }
            if (result == null ||
                !string.Equals(current, sectionName, StringComparison.OrdinalIgnoreCase))
                continue;
            int equals = line.IndexOf('=');
            if (equals <= 0)
                continue;
            result[line.Substring(0, equals).Trim()] =
                line.Substring(equals + 1).Trim();
        }
        return result;
    }

    private static bool TryGetDouble(
        Dictionary<string, string> values, string key, out double value)
    {
        value = 0.0;
        string raw;
        return values.TryGetValue(key, out raw) &&
            double.TryParse(raw, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
            !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static void AppendSource(
        BvePluginPerformanceConfig config, string name)
    {
        config.SourceDescription = config.SourceDescription.Length == 0
            ? name : config.SourceDescription + "+" + name;
    }

    private static string ReadText(IBveScenarioTree tree, string path)
    {
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                path, out normalized))
            return null;
        IBveScenarioSelectiveTree selective = tree as IBveScenarioSelectiveTree;
        try
        {
            if (selective != null && !selective.FileExists(normalized))
                return null;
            byte[] bytes = tree.ReadAllBytes(normalized);
            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaximumFileBytes)
                return null;
            return BveTextEncodingDecoder.DecodeAuto(bytes, "Shift_JIS");
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Resolve(
        IBveScenarioTree tree, string baseFilePath, string reference)
    {
        var references = new List<BveScenarioReference>
        {
            new BveScenarioReference { Path = reference, Weight = 1f }
        };
        IBveScenarioSelectiveTree selective = tree as IBveScenarioSelectiveTree;
        List<BveResolvedReference> resolved;
        if (selective != null)
        {
            resolved = BveScenarioReferenceResolver.Resolve(
                baseFilePath, references, selective);
        }
        else
        {
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string item;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                            path, out item))
                        available.Add(item);
                }
            }
            catch (Exception)
            {
                return null;
            }
            resolved = BveScenarioReferenceResolver.Resolve(
                baseFilePath, references, available);
        }
        return resolved.Count > 0 && resolved[0].Exists
            ? resolved[0].ResolvedPath : null;
    }

    private static string CombineReference(string baseFilePath, string reference)
    {
        string directory = DirectoryOf(baseFilePath.Replace('\\', '/'));
        string normalizedReference = reference.Replace('\\', '/');
        string combined = string.IsNullOrEmpty(directory)
            ? normalizedReference : directory + "/" + normalizedReference;
        string normalized;
        return BveScenarioReferenceResolver.TryNormalizeTreePath(
            combined, out normalized) ? normalized : null;
    }

    private static string DirectoryOf(string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }

    private static string FileNameOf(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? path : path.Substring(slash + 1);
    }
}
