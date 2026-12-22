using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Reads and resolves Vehicle.txt references inside an attached Scenarios tree.
/// ATS plugin paths are recorded as data only and are never loaded or executed.
/// </summary>
public static class BveVehicleFileLoader
{
    private const int MaximumFileBytes = 1024 * 1024;

    public static BveVehicleFileDocument Load(IBveScenarioTree tree, string vehiclePath)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        string normalizedPath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(vehiclePath, out normalizedPath))
        {
            var invalid = new BveVehicleFileDocument { SourcePath = vehiclePath ?? string.Empty };
            invalid.Diagnostics.Add("Vehicle.txt の相対パスが不正です。");
            return invalid;
        }

        byte[] bytes;
        try { bytes = tree.ReadAllBytes(normalizedPath); }
        catch (Exception ex)
        {
            var failed = new BveVehicleFileDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Vehicle.txt を読み込めません: " + ex.Message);
            return failed;
        }

        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            var failed = new BveVehicleFileDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Vehicle.txt が空、またはサイズ上限を超えています。");
            return failed;
        }

        string decoded;
        try
        {
            bool hasBom = (bytes.Length >= 3 &&
                bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ||
                (bytes.Length >= 2 &&
                ((bytes[0] == 0xFF && bytes[1] == 0xFE) ||
                 (bytes[0] == 0xFE && bytes[1] == 0xFF)));
            if (hasBom || BveTextEncodingDecoder.IsLikelyUtf16(bytes))
            {
                // BOM/UTF-16 files must flow through the same reference
                // resolution as every other encoding. Returning the parsed
                // document here left Panel/Parameters/PerformanceCurve/
                // Sound with Exists=false, so e.g. Panel2.cfg never loaded
                // for the many vehicle files that ship with a UTF-8 BOM.
                decoded = BveTextEncodingDecoder.DecodeAuto(
                    bytes, "windows-31j");
            }
            else
            {
                string header = Encoding.ASCII.GetString(bytes, 0,
                    Math.Min(bytes.Length, 256));
                string firstLine = FirstNonEmptyLine(header);
                int colon = firstLine.IndexOf(':');
                string encodingName = colon < 0 ? "utf-8" :
                    firstLine.Substring(colon + 1).Trim().TrimEnd(',');
                decoded = BveTextEncodingDecoder.Decode(bytes, encodingName);
            }
        }
        catch (Exception ex)
        {
            var failed = new BveVehicleFileDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Vehicle.txt の文字コード変換に失敗しました: " + ex.Message);
            return failed;
        }

        BveVehicleFileDocument document =
            BveVehicleFileParser.Parse(normalizedPath, decoded);
        ResolveReferences(tree, normalizedPath, document);
        return document;
    }

    private static void ResolveReferences(
        IBveScenarioTree tree, string normalizedPath,
        BveVehicleFileDocument document)
    {
        var references = new List<BveScenarioReference>();
        var keys = new List<string>();
        foreach (KeyValuePair<string, BveVehicleFileReference> pair in document.References)
        {
            keys.Add(pair.Key);
            references.Add(new BveScenarioReference
            {
                Path = pair.Value.OriginalPath,
                Weight = 1f
            });
        }

        List<BveResolvedReference> resolved;
        IBveScenarioSelectiveTree selectiveTree = tree as IBveScenarioSelectiveTree;
        if (selectiveTree != null)
        {
            // Android SAF can resolve each declared reference through its
            // directory cache. Avoid recursively enumerating the entire
            // Scenarios tree just to validate a handful of Vehicle.txt paths.
            resolved = BveScenarioReferenceResolver.Resolve(
                normalizedPath, references, selectiveTree);
        }
        else
        {
            var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                        available.Add(normalized);
                }
            }
            catch (Exception ex)
            {
                document.Diagnostics.Add("Scenarios 内のファイル一覧を取得できません: " + ex.Message);
                return;
            }

            resolved = BveScenarioReferenceResolver.Resolve(
                normalizedPath, references, available);
        }
        for (int i = 0; i < keys.Count && i < resolved.Count; i++)
        {
            BveVehicleFileReference reference = document.References[keys[i]];
            BveResolvedReference item = resolved[i];
            reference.ResolvedPath = item.ResolvedPath ?? string.Empty;
            reference.Exists = item.Exists;
            reference.Diagnostic = item.Diagnostic ?? string.Empty;
            if (!reference.Exists)
                document.Diagnostics.Add("Vehicle.txt の " + reference.Key +
                    " : " + reference.Diagnostic);
        }

        BveVehicleFileReference legacyAts = document.Get("Ats");
        BveVehicleFileReference ats64 = document.Get("Ats64");
        BveVehicleFileReference ats32 = document.Get("Ats32");
        if ((legacyAts != null && legacyAts.Exists) ||
            (ats64 != null && ats64.Exists) || (ats32 != null && ats32.Exists))
            document.Diagnostics.Add(
                "ATSプラグインの参照先は確認しましたが、Windows用DLLはAndroid上で実行しません。");
    }

    private static string FirstNonEmptyLine(string text)
    {
        string[] lines = (text ?? string.Empty).Replace("\r\n", "\n")
            .Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal) &&
                !line.StartsWith(";", StringComparison.Ordinal))
                return line;
        }
        return string.Empty;
    }
}
