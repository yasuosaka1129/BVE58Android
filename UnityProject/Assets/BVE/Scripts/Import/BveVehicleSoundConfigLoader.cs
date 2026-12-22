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
        if (loaded.Entries.Count > 0)
            loaded.Diagnostics.Add(
                "モーター音をATSプラグインのMParameter.txtから読み込みました: " +
                loaded.Entries.Count + " 件");
        return loaded;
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
