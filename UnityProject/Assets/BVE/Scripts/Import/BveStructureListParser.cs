using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// One named entry from a BveTs Structure List 1.00/2.00 file.
/// </summary>
public sealed class BveStructureListEntry
{
    public string Key;
    public string ModelPath;
    public int Index;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>
/// Parsed BVE 5.8 structure-list document. Index values are stable in file order
/// and provide an internal bridge to the existing integer-index model pipeline.
/// </summary>
public sealed class BveStructureListDocument
{
    public string Header;
    public readonly Dictionary<string, BveStructureListEntry> Entries =
        new Dictionary<string, BveStructureListEntry>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();
}

public static class BveStructureListParser
{
    // Hankyu pack lists are all "BveTs Structure List 1.00:shift_jis,,,,,,"
    // (27 files measured); Osaka Monorail uses 2.00. Both share the
    // key,path row layout, with CSV padding commas after the encoding and
    // after each row.
    private static readonly string[] SupportedHeaderPrefixes =
    {
        "BveTs Structure List 2.00",
        "BveTs Structure List 1.00"
    };

    public static bool IsSupportedHeader(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        string candidate = line.Trim();
        for (int i = 0; i < SupportedHeaderPrefixes.Length; i++)
            if (candidate.StartsWith(SupportedHeaderPrefixes[i],
                StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static BveStructureListDocument Parse(string sourcePath, string text)
    {
        var result = new BveStructureListDocument();
        if (string.IsNullOrWhiteSpace(text))
        {
            result.Diagnostics.Add("Structure List が空です: " + (sourcePath ?? string.Empty));
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerFound = false;
        int nextIndex = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;

            if (!headerFound)
            {
                if (!IsSupportedHeader(line))
                {
                    result.Diagnostics.Add("[" + sourcePath + ":" + (i + 1) +
                        "] BveTs Structure List 1.00/2.00 ヘッダーがありません: " +
                        line);
                    return result;
                }
                result.Header = line;
                headerFound = true;
                continue;
            }

            List<string> fields;
            string diagnostic;
            bool splitOk = TrySplitCsv(line, out fields, out diagnostic);
            if (splitOk && fields != null)
            {
                // Real rows carry CSV padding: "ballast,Structures\\Default\\Ballast.x,,,,,"
                while (fields.Count > 2 &&
                    string.IsNullOrWhiteSpace(fields[fields.Count - 1]))
                    fields.RemoveAt(fields.Count - 1);
            }
            if (!splitOk || fields == null || fields.Count < 2)
            {
                result.Diagnostics.Add("[" + sourcePath + ":" + (i + 1) +
                    "] Structure List の行は key,path の2項目が必要です。" +
                    (string.IsNullOrEmpty(diagnostic) ? string.Empty : " " + diagnostic));
                continue;
            }

            string key = fields[0].Trim();
            // Authored intentional blank: "null," rows place nothing.
            if (string.Equals(key, "null", StringComparison.OrdinalIgnoreCase))
                continue;
            string modelPath;
            string rawModelPath = fields[1].Trim().Replace('\\', '/');
            if (key.Length == 0 || key.Length > 256)
            {
                result.Diagnostics.Add("[" + sourcePath + ":" + (i + 1) +
                    "] Structure List の key が空、または長すぎます。");
                continue;
            }
            string normalizedReference;
            if (rawModelPath.Length > 4096 ||
                rawModelPath.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0 ||
                !BveScenarioReferenceResolver.TryNormalizeReference(
                    rawModelPath, out normalizedReference) ||
                !TryNormalizeReferenceSegments(normalizedReference, out modelPath) ||
                !IsReferenceWithinScenarios(sourcePath, modelPath))
            {
                result.Diagnostics.Add("[" + sourcePath + ":" + (i + 1) +
                    "] Structure List のモデルパスが不正です: " + fields[1]);
                continue;
            }
            if (result.Entries.ContainsKey(key))
            {
                result.Diagnostics.Add("[" + sourcePath + ":" + (i + 1) +
                    "] Structure List の key が重複しています: " + key);
                continue;
            }

            result.Entries.Add(key, new BveStructureListEntry
            {
                Key = key,
                ModelPath = modelPath,
                Index = nextIndex++,
                SourcePath = sourcePath ?? string.Empty,
                LineNumber = i + 1
            });
        }

        if (!headerFound)
            result.Diagnostics.Add("BveTs Structure List 1.00/2.00 ヘッダーが見つかりません。");
        if (result.Entries.Count == 0)
            result.Diagnostics.Add("有効な Structure List エントリーがありません。");
        return result;
    }

    private static bool TryNormalizeReferenceSegments(
        string reference, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(reference)) return false;
        string[] segments = reference.Replace('\\', '/').Split('/');
        var safe = new List<string>();
        for (int i = 0; i < segments.Length; i++)
        {
            string segment = segments[i].Trim();
            if (segment.Length == 0 || segment == ".") continue;
            safe.Add(segment); // Keep parent segments for source-relative resolution.
        }
        if (safe.Count == 0) return false;
        normalized = string.Join("/", safe.ToArray());
        return true;
    }

    private static bool IsReferenceWithinScenarios(
        string sourcePath, string reference)
    {
        string normalizedSource = string.Empty;
        if (!string.IsNullOrWhiteSpace(sourcePath) &&
            !BveScenarioReferenceResolver.TryNormalizeTreePath(
                sourcePath, out normalizedSource))
            return false;

        int slash = normalizedSource.LastIndexOf('/');
        string directory = slash < 0
            ? string.Empty : normalizedSource.Substring(0, slash);
        string combined = directory.Length == 0
            ? reference : directory + "/" + reference;
        string resolved;
        return BveScenarioReferenceResolver.TryNormalizeTreePath(
            combined, out resolved);
    }

    private static string StripComment(string line)
    {
        if (line == null) return string.Empty;
        bool quoted = false;
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if ((c == '"' || c == '\'') && (!quoted || c == quote))
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == quote)
                {
                    i++;
                    continue;
                }
                quoted = !quoted;
                quote = quoted ? c : '\0';
            }
            else if (!quoted && (c == '#' || (c == ';' && i > 0 && (line[i-1] == ' ' || line[i-1] == ','))))
            {
                return line.Substring(0, i);
            }
        }
        return line;
    }

    private static bool TrySplitCsv(string line, out List<string> fields, out string diagnostic)
    {
        fields = new List<string>();
        diagnostic = string.Empty;
        var current = new StringBuilder();
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < line.Length && line[i + 1] == c)
                {
                    current.Append(c);
                    i++;
                }
                else if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
                else current.Append(c);
            }
            else if (c == ',' && quote == '\0')
            {
                fields.Add(current.ToString().Trim());
                current.Length = 0;
            }
            else current.Append(c);
        }
        if (quote != '\0')
        {
            diagnostic = "引用符が閉じていません。";
            return false;
        }
        fields.Add(current.ToString().Trim());
        return true;
    }
}
