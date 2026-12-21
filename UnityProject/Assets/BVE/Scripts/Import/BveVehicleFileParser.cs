using System;
using System.Collections.Generic;

/// <summary>
/// Parsed references from BveTs Vehicle 1.00 and 2.00 files.
/// This stage resolves file declarations only; it does not execute ATS plugins.
/// </summary>
[Serializable]
public sealed class BveVehicleFileReference
{
    public string Key;
    public string OriginalPath;
    public string ResolvedPath;
    public bool Exists;
    public string Diagnostic;
    public int LineNumber;
}

public sealed class BveVehicleFileDocument
{
    public string SourcePath;
    public string Header;
    public string EncodingName;
    public readonly Dictionary<string, BveVehicleFileReference> References =
        new Dictionary<string, BveVehicleFileReference>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();

    public BveVehicleFileReference Get(string key)
    {
        BveVehicleFileReference value;
        return References.TryGetValue(key ?? string.Empty, out value) ? value : null;
    }
}

public static class BveVehicleFileParser
{
    private const int MaximumTextLength = 1024 * 1024;
    private const int MaximumReferences = 128;
    private const int MaximumPathLength = 4096;

    private static readonly HashSet<string> SupportedKeys =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PerformanceCurve", "Parameters", "Panel", "Sound",
            "Ats", "Ats64", "Ats32", "MotorNoise"
        };

    public static bool IsSupportedHeader(string header)
    {
        return string.Equals(header, "BveTs Vehicle 1.00", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(header, "BveTs Vehicle 2.00", StringComparison.OrdinalIgnoreCase);
    }

    public static BveVehicleFileDocument Parse(string sourcePath, string text)
    {
        var result = new BveVehicleFileDocument { SourcePath = sourcePath ?? string.Empty };
        if (text == null)
        {
            result.Diagnostics.Add("Vehicle.txt の内容が null です。");
            return result;
        }
        if (text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add("Vehicle.txt がサイズ上限を超えています。");
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int headerLine = -1;
        string headerText = string.Empty;
        for (int i = 0; i < lines.Length; i++)
        {
            string candidate = StripComment(lines[i]).Trim().TrimStart('\uFEFF');
            if (candidate.Length == 0) continue;
            headerLine = i;
            headerText = candidate;
            break;
        }

        if (headerLine < 0)
        {
            result.Diagnostics.Add("Vehicle.txt にファイルヘッダーがありません。");
            return result;
        }

        int colon = headerText.IndexOf(':');
        string format = colon < 0 ? headerText : headerText.Substring(0, colon);
        if (!IsSupportedHeader(format.Trim()))
        {
            result.Diagnostics.Add("未対応の車両ファイルヘッダーです: " + headerText);
            return result;
        }
        result.Header = format.Trim();
        result.EncodingName = colon < 0 ? "utf-8" :
            headerText.Substring(colon + 1).Trim().TrimEnd(',').Trim();
        if (string.IsNullOrWhiteSpace(result.EncodingName) ||
            result.EncodingName.IndexOfAny(new[] { ' ', '\t' }) >= 0)
        {
            result.Diagnostics.Add("Vehicle.txt の文字コード指定が不正です。");
            return result;
        }

        for (int i = headerLine + 1; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;
            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) + " key=value 形式ではありません。");
                continue;
            }

            string key = line.Substring(0, equals).Trim();
            string value = line.Substring(equals + 1).Trim();
            if (key.Length == 0 || key.Length > 128)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) + " 項目名が不正です。");
                continue;
            }
            if (!SupportedKeys.Contains(key))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 未対応の項目を無視しました: " + key);
                continue;
            }
            if (result.References.ContainsKey(key))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 項目が重複しています。後の値を無視しました: " + key);
                continue;
            }

            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                value = value.Substring(1, value.Length - 2);
            value = value.Replace('\\', '/');
            if (value.Length == 0 || value.Length > MaximumPathLength ||
                value.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) + " ファイル参照が空、または不正です: " + key);
                continue;
            }
            if (result.References.Count >= MaximumReferences)
            {
                result.Diagnostics.Add("Vehicle.txt の参照数が上限を超えました。");
                break;
            }

            string normalized;
            if (!BveScenarioReferenceResolver.TryNormalizeReference(value, out normalized))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " Scenarios 外または絶対パスへの参照を拒否しました: " + key);
                continue;
            }

            result.References.Add(key, new BveVehicleFileReference
            {
                Key = key,
                OriginalPath = value,
                ResolvedPath = string.Empty,
                Exists = false,
                Diagnostic = "参照先の確認待ち",
                LineNumber = i + 1
            });
        }

        if (result.Get("PerformanceCurve") == null)
            result.Diagnostics.Add("PerformanceCurve が指定されていません。");
        if (result.Get("Parameters") == null)
            result.Diagnostics.Add("Parameters が指定されていません。");

        return result;
    }

    private static string StripComment(string line)
    {
        if (line == null) return string.Empty;
        int hash = line.IndexOf('#');
        int semicolon = line.IndexOf(';');
        int cut = hash < 0 ? semicolon :
            (semicolon < 0 ? hash : Math.Min(hash, semicolon));
        return cut < 0 ? line : line.Substring(0, cut);
    }

    private static string Source(string path, int line)
    {
        return "[" + (string.IsNullOrEmpty(path) ? "Vehicle.txt" : path) +
            ":" + line + "]";
    }
}
