using System;
using System.Collections.Generic;

/// <summary>
/// Reads the INI-style section/key/path subset used by vehicle sound configuration.
/// It preserves section and key names and deliberately does not claim to parse
/// timing curves or every BVE vehicle sound extension.
/// </summary>
public static class BveVehicleSoundConfigParser
{
    private const int MaximumTextLength = 4 * 1024 * 1024;
    private const int MaximumEntries = 10000;
    private const int MaximumPathLength = 4096;

    public sealed class Result
    {
        public readonly List<BVE.Unity.Import.BveVehicleSoundEntry> Entries =
            new List<BVE.Unity.Import.BveVehicleSoundEntry>();
        public readonly List<string> Diagnostics = new List<string>();
    }

    public static Result Parse(string text, string sourcePath)
    {
        var result = new Result();
        if (text == null)
        {
            result.Diagnostics.Add("車両音声設定が null です。");
            return result;
        }
        if (text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add("車両音声設定がサイズ上限を超えています。");
            return result;
        }

        string section = string.Empty;
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripInlineComment(lines[i]).Trim();
            if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) ||
                line.StartsWith("#", StringComparison.Ordinal) ||
                line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                if (!line.EndsWith("]", StringComparison.Ordinal) || line.Length < 3)
                {
                    result.Diagnostics.Add(Source(sourcePath, i + 1) + " セクション名が不正です。");
                    section = string.Empty;
                    continue;
                }
                section = line.Substring(1, line.Length - 2).Trim();
                if (section.Length == 0 || section.Length > 128)
                {
                    result.Diagnostics.Add(Source(sourcePath, i + 1) + " セクション名が空、または長すぎます。");
                    section = string.Empty;
                }
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                result.Diagnostics.Add(Source(sourcePath, i + 1) + " key=value 形式ではありません。");
                continue;
            }
            if (section.Length == 0)
            {
                result.Diagnostics.Add(Source(sourcePath, i + 1) + " セクション外の項目を無視しました。");
                continue;
            }

            string key = line.Substring(0, equals).Trim();
            string path = line.Substring(equals + 1).Trim();
            if (key.Length == 0 || key.Length > 128)
            {
                result.Diagnostics.Add(Source(sourcePath, i + 1) + " key が空、または長すぎます。");
                continue;
            }
            if (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"')
                path = path.Substring(1, path.Length - 2).Replace("\"\"", "\"");
            if (path.Length == 0 || path.Length > MaximumPathLength ||
                path.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0)
            {
                result.Diagnostics.Add(Source(sourcePath, i + 1) + " 音声ファイルのパスが不正です。");
                continue;
            }
            path = path.Replace('\\', '/');
            if (path.StartsWith("/", StringComparison.Ordinal) ||
                (path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':'))
            {
                result.Diagnostics.Add(Source(sourcePath, i + 1) + " 絶対パスは使用できません。");
                continue;
            }
            // ".." segments are normal in BVE sound packs (shared sounds
            // live in sibling folders, e.g. ..\..\Common\Sound\...).
            // Escaping the Scenarios root is rejected later by the
            // reference resolver's tree-path normalization.

            string identity = section + "\n" + key;
            if (!seen.Add(identity))
            {
                result.Diagnostics.Add(Source(sourcePath, i + 1) + " 同じ section/key が重複しています。後の項目を無視しました。");
                continue;
            }
            if (result.Entries.Count >= MaximumEntries)
            {
                result.Diagnostics.Add("車両音声項目数が上限を超えました。");
                break;
            }

            result.Entries.Add(new BVE.Unity.Import.BveVehicleSoundEntry
            {
                Section = section,
                Key = key,
                OriginalPath = path,
                ResolvedPath = string.Empty,
                Exists = false,
                Diagnostic = "パス解決待ち"
            });
        }
        return result;
    }

    // BVE treats ';' and '#' as comment starts anywhere on the line
    // (outside quotes), e.g. "[Run] ; rolling" or "0 = run.wav # note".
    private static string StripInlineComment(string line)
    {
        if (line == null) return string.Empty;
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') inQuotes = !inQuotes;
            else if (!inQuotes && (c == ';' || c == '#'))
                return line.Substring(0, i);
        }
        return line;
    }

    private static string Source(string path, int line)
    {
        return "[" + (string.IsNullOrEmpty(path) ? "vehicle sound" : path) +
            ":" + line + "]";
    }
}
