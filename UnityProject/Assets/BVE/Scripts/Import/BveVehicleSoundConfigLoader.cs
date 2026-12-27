using System;
using System.Collections.Generic;
using System.Text;
using BVE.Unity.Import;

/// <summary>
/// Reads Sound.cfg from the selected Scenarios tree and resolves its entries
/// relative to that config file. This is a read-only import stage; it does not
/// copy files to disk or claim that SAF paths are directly playable by Unity.
/// </summary>
public static class BveVehicleSoundConfigLoader
{
    private const int MaximumConfigBytes = 4 * 1024 * 1024;

    public sealed class Result
    {
        public readonly List<BveVehicleSoundEntry> Entries =
            new List<BveVehicleSoundEntry>();
        public readonly List<string> Diagnostics = new List<string>();
        // MotorMaster speed->volume/pitch tables, when the vehicle
        // defines them in MParameter.txt. The [Motor] indices are sound
        // bands mixed by these tables, not mascon notches.
        public BveMotorNoiseTables MotorNoiseTables;
        public bool Success { get { return Entries.Count > 0; } }
    }

    public static Result Load(IBveScenarioTree tree, string soundConfigPath)
    {
        return LoadInternal(tree, soundConfigPath, null);
    }

    /// <summary>
    /// Many Hankyu vehicles define motor noise not in Sound.cfg but in the
    /// ATS plugin's MParameter.txt (DetailManager/MotorMaster) next to the
    /// plugin DLL, as a [Motor] section of numbered WAV files. Without this
    /// the motor is silent even though horn/run work.
    /// </summary>
    public static Result LoadMotorMaster(IBveScenarioTree tree, string atsPluginPath)
    {
        var empty = new Result();
        if (tree == null || string.IsNullOrEmpty(atsPluginPath))
            return empty;
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                atsPluginPath.Replace('\\', '/'), out normalized))
            return empty;
        int slash = normalized.LastIndexOf('/');
        string directory = slash >= 0 ? normalized.Substring(0, slash + 1) : string.Empty;
        Result loaded = LoadInternal(tree, directory + "MParameter.txt", "Motor");
        loaded.MotorNoiseTables = LoadMotorNoiseTables(
            tree, directory + "MParameter.txt", loaded.Diagnostics);
        if (loaded.Entries.Count > 0)
            loaded.Diagnostics.Add(
                "モーター音をATSプラグインのMParameter.txtから読み込みました: " +
                loaded.Entries.Count + " 件");
        return loaded;
    }

    // Reads the [Power]/[Brake] Volume/Frequency CSV tables and the
    // [SoundMixing] MasterVolume from MParameter.txt. Without these the
    // [Motor] band indices were mistaken for mascon notches, so at low
    // speed a high-speed band played quietly at a fixed pitch and the
    // chopper/VVVF sound that should dominate departure was silent.
    private static BveMotorNoiseTables LoadMotorNoiseTables(
        IBveScenarioTree tree, string parameterPath,
        List<string> diagnostics)
    {
        try
        {
            byte[] bytes = tree.ReadAllBytes(parameterPath);
            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaximumConfigBytes)
                return null;
            string text = BveTextEncodingDecoder.DecodeAuto(
                bytes, "windows-31j");
            BveVehicleSoundConfigParser.Result parsed =
                BveVehicleSoundConfigParser.Parse(text, parameterPath);
            var tables = new BveMotorNoiseTables();
            for (int i = 0; i < parsed.Entries.Count; i++)
            {
                BveVehicleSoundEntry entry = parsed.Entries[i];
                if (entry == null)
                    continue;
                if (string.Equals(entry.Section, "SoundMixing",
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(entry.Key, "MasterVolume",
                        StringComparison.OrdinalIgnoreCase))
                {
                    double master;
                    if (double.TryParse(entry.OriginalPath,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out master))
                    {
                        tables.MasterVolumeDb = master;
                        tables.HasMasterVolume = true;
                    }
                    continue;
                }
                // Gear/fan bands keep sounding while coasting.
                // GearIndex lives under [VVVF] or [FWCH] depending
                // on the vehicle, FanIndex under [Fan]; both are
                // comma-separated band indices.
                if (string.Equals(entry.Key, "GearIndex",
                        StringComparison.OrdinalIgnoreCase))
                {
                    ParseIndexList(entry.OriginalPath,
                        tables.GearIndices);
                    continue;
                }
                if (string.Equals(entry.Key, "FanIndex",
                        StringComparison.OrdinalIgnoreCase))
                {
                    ParseIndexList(entry.OriginalPath,
                        tables.FanIndices);
                    continue;
                }
                bool power = string.Equals(entry.Section, "Power",
                    StringComparison.OrdinalIgnoreCase);
                bool brake = string.Equals(entry.Section, "Brake",
                    StringComparison.OrdinalIgnoreCase);
                if (!power && !brake)
                    continue;
                bool volume = string.Equals(entry.Key, "Volume",
                    StringComparison.OrdinalIgnoreCase);
                bool frequency = string.Equals(entry.Key, "Frequency",
                    StringComparison.OrdinalIgnoreCase);
                if (!volume && !frequency)
                    continue;
                BveMotorNoiseTable table = LoadMotorNoiseTableFile(
                    tree, parameterPath, entry.OriginalPath, diagnostics);
                if (table == null)
                    continue;
                if (power && volume) tables.PowerVolume = table;
                else if (power && frequency) tables.PowerFrequency = table;
                else if (brake && volume) tables.BrakeVolume = table;
                else tables.BrakeFrequency = table;
            }
            return tables.HasPowerTable ? tables : null;
        }
        catch (Exception ex)
        {
            if (diagnostics != null)
                diagnostics.Add(
                    "モーター音テーブルを読み込めません: " + ex.Message);
            return null;
        }
    }

    private static void ParseIndexList(string text,
        List<int> indices)
    {
        if (string.IsNullOrEmpty(text))
            return;
        string[] parts = text.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            int index;
            if (int.TryParse(parts[i].Trim(),
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out index) && index >= 0 &&
                !indices.Contains(index))
                indices.Add(index);
        }
    }

    private static BveMotorNoiseTable LoadMotorNoiseTableFile(
        IBveScenarioTree tree, string parameterPath, string relativePath,
        List<string> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return null;
        var references = new List<BveScenarioReference>
        {
            new BveScenarioReference { Path = relativePath, Weight = 1f }
        };
        List<BveResolvedReference> resolved;
        IBveScenarioSelectiveTree selectiveTree =
            tree as IBveScenarioSelectiveTree;
        if (selectiveTree != null)
        {
            resolved = BveScenarioReferenceResolver.Resolve(
                parameterPath, references, selectiveTree);
        }
        else
        {
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (string path in tree.EnumerateFilesRecursively())
            {
                string normalized;
                if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                        path, out normalized))
                    available.Add(normalized);
            }
            resolved = BveScenarioReferenceResolver.Resolve(
                parameterPath, references, available);
        }
        if (resolved.Count == 0 || resolved[0] == null ||
            !resolved[0].Exists ||
            string.IsNullOrEmpty(resolved[0].ResolvedPath))
        {
            if (diagnostics != null)
                diagnostics.Add(
                    "モーター音テーブルが見つかりません: " + relativePath);
            return null;
        }
        byte[] bytes = tree.ReadAllBytes(resolved[0].ResolvedPath);
        if (bytes == null || bytes.Length == 0 ||
            bytes.Length > MaximumConfigBytes)
            return null;
        string text = BveTextEncodingDecoder.DecodeAuto(
            bytes, "windows-31j");
        BveMotorNoiseTable table = BveMotorNoiseTable.Parse(text);
        return table.ColumnCount > 0 ? table : null;
    }

    private static Result LoadInternal(
        IBveScenarioTree tree, string soundConfigPath, string sectionFilter)
    {
        var result = new Result();
        if (tree == null)
        {
            result.Diagnostics.Add("Scenarios ツリーが指定されていません。");
            return result;
        }

        string normalizedConfigPath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            soundConfigPath, out normalizedConfigPath))
        {
            result.Diagnostics.Add("Sound.cfg の相対パスが不正です。");
            return result;
        }

        byte[] bytes;
        try
        {
            bytes = tree.ReadAllBytes(normalizedConfigPath);
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add("Sound.cfg を読み込めません: " + ex.Message);
            return result;
        }

        if (bytes == null || bytes.Length == 0 ||
            bytes.Length > MaximumConfigBytes)
        {
            result.Diagnostics.Add("Sound.cfg が空、またはサイズ上限を超えています。");
            return result;
        }

        // Sound configs ship as UTF-8 (with/without BOM) and Shift_JIS;
        // use the shared decoder instead of strict UTF-8 only.
        string text = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");

        BveVehicleSoundConfigParser.Result parsed =
            BveVehicleSoundConfigParser.Parse(text, normalizedConfigPath);
        if (sectionFilter == null)
            result.Diagnostics.AddRange(parsed.Diagnostics);
        else
            parsed.Entries.RemoveAll(entry => !string.Equals(
                entry.Section, sectionFilter, StringComparison.OrdinalIgnoreCase));

        var references = new List<BveScenarioReference>();
        for (int i = 0; i < parsed.Entries.Count; i++)
        {
            BveVehicleSoundEntry entry = parsed.Entries[i];
            references.Add(new BveScenarioReference
            {
                Path = entry.OriginalPath,
                Weight = 1f
            });
        }

        List<BveResolvedReference> resolved;
        IBveScenarioSelectiveTree selectiveTree =
            tree as IBveScenarioSelectiveTree;
        if (selectiveTree != null)
        {
            // Android SAF resolves each declared sound through its
            // directory cache; enumerating the whole Scenarios tree here
            // would defeat the selective design and stall startup.
            resolved = BveScenarioReferenceResolver.Resolve(
                normalizedConfigPath, references, selectiveTree);
        }
        else
        {
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                            path, out normalized))
                        available.Add(normalized);
                }
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(
                    "Scenarios 内のファイル一覧を取得できません: " + ex.Message);
                return result;
            }
            resolved = BveScenarioReferenceResolver.Resolve(
                normalizedConfigPath, references, available);
        }

        for (int i = 0; i < parsed.Entries.Count; i++)
        {
            BveVehicleSoundEntry entry = parsed.Entries[i];
            if (i >= resolved.Count || resolved[i] == null)
            {
                entry.Diagnostic = "音声ファイルの参照を解決できません。";
                result.Diagnostics.Add(entry.Diagnostic + " " + entry.OriginalPath);
                result.Entries.Add(entry);
                continue;
            }

            BveResolvedReference reference = resolved[i];
            entry.ResolvedPath = reference.ResolvedPath ?? string.Empty;
            entry.Exists = reference.Exists;
            entry.Diagnostic = reference.Diagnostic ?? string.Empty;
            if (!entry.Exists)
                result.Diagnostics.Add(entry.Diagnostic);

            // The path is a Scenarios-relative document path, not a local
            // filesystem path. A later cache/stream adapter must supply audio.
            result.Entries.Add(entry);
        }

        return result;
    }
}
