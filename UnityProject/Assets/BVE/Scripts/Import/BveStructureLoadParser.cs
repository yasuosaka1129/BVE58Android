using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class BveStructureLoadInput
{
    public string CommandText;
    public string SourcePath;
    public int LineNumber;
    public double TrackPosition;
}

public sealed class BveStructureLoadDeclaration
{
    public int Index;
    public string ModelPath;
    public string SourcePath;
    public int LineNumber;
    public double TrackPosition;
}

public sealed class BveStructureListReference
{
    public string ListPath;
    public string SourcePath;
    public int LineNumber;
}

public sealed class BveStructureLoadCatalog
{
    public readonly Dictionary<int, BveStructureLoadDeclaration> Declarations =
        new Dictionary<int, BveStructureLoadDeclaration>();
    public readonly List<BveStructureListReference> StructureLists =
        new List<BveStructureListReference>();
    public readonly Dictionary<string, int> KeyToIndex =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Parses legacy Structure.Load(index, filename) declarations and modern
/// Structure.Load(filePath) structure-list references without Unity APIs.
/// </summary>
public static class BveStructureLoadParser
{
    private const int MaximumStructureIndex = 1000000;
    private const int MaximumPathLength = 4096;

    public static BveStructureLoadCatalog Build(
        IEnumerable<BveStructureLoadInput> inputs)
    {
        var catalog = new BveStructureLoadCatalog();
        if (inputs == null)
        {
            catalog.Diagnostics.Add("Structure.Load 入力一覧がありません。");
            return catalog;
        }

        foreach (BveStructureLoadInput input in inputs)
        {
            BveStructureListReference listReference;
            string listDiagnostic;
            if (TryParseListReference(input, out listReference, out listDiagnostic))
            {
                catalog.StructureLists.Add(listReference);
                continue;
            }
            if (!string.IsNullOrEmpty(listDiagnostic))
            {
                catalog.Diagnostics.Add(listDiagnostic);
                continue;
            }

            BveStructureLoadDeclaration declaration;
            string diagnostic;
            if (!TryParse(input, out declaration, out diagnostic))
            {
                catalog.Diagnostics.Add(diagnostic);
                continue;
            }

            if (catalog.Declarations.ContainsKey(declaration.Index))
            {
                catalog.Diagnostics.Add(FormatSource(input) +
                    " Structure.Load index " + declaration.Index +
                    " が重複しています。先に定義された宣言を維持します。");
                continue;
            }
            catalog.Declarations.Add(declaration.Index, declaration);
        }
        return catalog;
    }

    private static bool TryParseListReference(
        BveStructureLoadInput input,
        out BveStructureListReference reference,
        out string diagnostic)
    {
        reference = null;
        diagnostic = string.Empty;
        if (input == null || string.IsNullOrWhiteSpace(input.CommandText))
            return false;

        string text = input.CommandText.Trim();
        if (text.StartsWith(".", StringComparison.Ordinal))
            text = text.Substring(1).TrimStart();
        const string name = "Structure.Load";
        if (!text.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            return false;

        int open = name.Length;
        while (open < text.Length && char.IsWhiteSpace(text[open])) open++;
        if (open >= text.Length || text[open] != '(') return false;

        int close;
        List<string> arguments;
        if (!TryReadArguments(text, open, out close, out arguments, out diagnostic))
        {
            diagnostic = FormatSource(input) + " " + diagnostic;
            return false;
        }
        if (close != text.Length - 1)
        {
            diagnostic = FormatSource(input) +
                " Structure.Load の後ろに未対応の文字列があります。";
            return false;
        }
        if (arguments.Count != 1) return false;

        string path;
        if (!TryNormalizeModelPath(arguments[0], input.SourcePath, out path, out diagnostic))
        {
            diagnostic = FormatSource(input) + " " + diagnostic;
            return false;
        }

        reference = new BveStructureListReference
        {
            ListPath = path,
            SourcePath = input.SourcePath ?? string.Empty,
            LineNumber = input.LineNumber
        };
        return true;
    }

    public static BveStructureLoadCatalog ParseDocument(BveRouteDocument document)
    {
        if (document == null)
        {
            var missing = new BveStructureLoadCatalog();
            missing.Diagnostics.Add("路線ドキュメントがありません。");
            return missing;
        }

        var inputs = new List<BveStructureLoadInput>();
        if (document.Commands != null)
        {
            for (int i = 0; i < document.Commands.Count; i++)
            {
                BveRouteCommand command = document.Commands[i];
                if (command == null || string.IsNullOrWhiteSpace(command.RawStatement))
                    continue;

                string raw = command.RawStatement.Trim();
                string probe = raw.StartsWith(".", StringComparison.Ordinal)
                    ? raw.Substring(1).TrimStart() : raw;
                if (!probe.StartsWith("Structure.Load", StringComparison.OrdinalIgnoreCase))
                    continue;

                inputs.Add(new BveStructureLoadInput
                {
                    CommandText = raw,
                    SourcePath = string.IsNullOrEmpty(command.SourcePath)
                        ? document.SourcePath : command.SourcePath,
                    LineNumber = command.LineNumber,
                    TrackPosition = command.TrackPosition
                });
            }
        }
        return Build(inputs);
    }

    /// <summary>
    /// Extracts Structure.Load declarations from ordinary BVE map text.
    /// This is a focused declaration pass; the main route parser remains the
    /// authority for the complete BVE command grammar.
    /// </summary>
    public static BveStructureLoadCatalog ParseRouteText(
        string sourcePath,
        string routeText)
    {
        var inputs = new List<BveStructureLoadInput>();
        var extractionDiagnostics = new List<string>();
        if (string.IsNullOrEmpty(routeText))
        {
            var empty = new BveStructureLoadCatalog();
            empty.Diagnostics.Add("路線テキストが空のため Structure.Load を検索できません。");
            return empty;
        }

        string[] lines = routeText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        double currentTrackPosition = 0.0;
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            string line = lines[lineIndex].Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) ||
                line.StartsWith("#", StringComparison.Ordinal) ||
                line.StartsWith(";", StringComparison.Ordinal))
                continue;

            List<string> segments = SplitOutsideQuotes(line, ';');
            int commandStart = 0;
            double parsedPosition;
            if (segments.Count > 1 &&
                double.TryParse(segments[0].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out parsedPosition))
            {
                if (double.IsNaN(parsedPosition) || double.IsInfinity(parsedPosition) ||
                    parsedPosition < 0.0)
                {
                    extractionDiagnostics.Add("[" + sourcePath + ":" +
                        (lineIndex + 1) + "] 路線距離が不正です。");
                    continue;
                }
                currentTrackPosition = parsedPosition;
                commandStart = 1;
            }

            for (int segmentIndex = commandStart; segmentIndex < segments.Count; segmentIndex++)
            {
                string command = segments[segmentIndex].Trim();
                string probe = command.StartsWith(".", StringComparison.Ordinal)
                    ? command.Substring(1).TrimStart() : command;
                if (!probe.StartsWith("Structure.Load", StringComparison.OrdinalIgnoreCase))
                    continue;

                inputs.Add(new BveStructureLoadInput
                {
                    CommandText = command,
                    SourcePath = sourcePath ?? string.Empty,
                    LineNumber = lineIndex + 1,
                    TrackPosition = currentTrackPosition
                });
            }
        }

        BveStructureLoadCatalog catalog = Build(inputs);
        catalog.Diagnostics.InsertRange(0, extractionDiagnostics);
        return catalog;
    }

    private static List<string> SplitOutsideQuotes(string text, char separator)
    {
        var parts = new List<string>();
        var current = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"')
            {
                if (quoted && i + 1 < text.Length && text[i + 1] == '"')
                {
                    current.Append(c);
                    current.Append(c);
                    i++;
                    continue;
                }
                quoted = !quoted;
            }
            if (c == separator && !quoted)
            {
                parts.Add(current.ToString());
                current.Length = 0;
            }
            else
            {
                current.Append(c);
            }
        }
        parts.Add(current.ToString());
        return parts;
    }

    public static bool TryParse(
        BveStructureLoadInput input,
        out BveStructureLoadDeclaration declaration,
        out string diagnostic)
    {
        declaration = null;
        diagnostic = string.Empty;
        if (input == null)
        {
            diagnostic = "Structure.Load 入力が null です。";
            return false;
        }
        if (double.IsNaN(input.TrackPosition) ||
            double.IsInfinity(input.TrackPosition) || input.TrackPosition < 0.0)
        {
            diagnostic = FormatSource(input) +
                " Structure.Load の距離が不正です。";
            return false;
        }

        string text = input.CommandText == null
            ? string.Empty : input.CommandText.Trim();
        if (text.StartsWith(".", StringComparison.Ordinal))
            text = text.Substring(1).TrimStart();

        const string commandName = "Structure.Load";
        if (!text.StartsWith(commandName, StringComparison.OrdinalIgnoreCase))
        {
            diagnostic = FormatSource(input) +
                " Structure.Load 以外のコマンドが渡されました。";
            return false;
        }

        int open = commandName.Length;
        while (open < text.Length && char.IsWhiteSpace(text[open])) open++;
        if (open >= text.Length || text[open] != '(')
        {
            diagnostic = FormatSource(input) +
                " Structure.Load の引数開始括弧がありません。";
            return false;
        }

        int close;
        List<string> arguments;
        if (!TryReadArguments(text, open, out close, out arguments, out diagnostic))
        {
            diagnostic = FormatSource(input) + " " + diagnostic;
            return false;
        }
        if (close != text.Length - 1)
        {
            diagnostic = FormatSource(input) +
                " Structure.Load の後ろに未対応の文字列があります。";
            return false;
        }
        if (arguments.Count != 2)
        {
            diagnostic = FormatSource(input) +
                " Structure.Load は旧形式なら index と filename の2引数、BVE 5.8形式なら filename の1引数が必要です。";
            return false;
        }

        int index;
        if (!int.TryParse(arguments[0].Trim(), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out index) ||
            index < 0 || index > MaximumStructureIndex)
        {
            diagnostic = FormatSource(input) +
                " Structure.Load の index が範囲外または不正です。";
            return false;
        }

        string path;
        if (!TryNormalizeModelPath(arguments[1], input.SourcePath, out path, out diagnostic))
        {
            diagnostic = FormatSource(input) + " " + diagnostic;
            return false;
        }

        declaration = new BveStructureLoadDeclaration
        {
            Index = index,
            ModelPath = path,
            SourcePath = input.SourcePath ?? string.Empty,
            LineNumber = input.LineNumber,
            TrackPosition = input.TrackPosition
        };
        return true;
    }

    private static bool TryReadArguments(
        string text,
        int open,
        out int close,
        out List<string> arguments,
        out string diagnostic)
    {
        close = -1;
        arguments = new List<string>();
        diagnostic = string.Empty;
        var current = new System.Text.StringBuilder();
        bool quoted = false;

        for (int i = open + 1; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"')
            {
                if (quoted && i + 1 < text.Length && text[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                    current.Append(c);
                }
                continue;
            }

            if (!quoted && c == ',')
            {
                arguments.Add(current.ToString().Trim());
                current.Length = 0;
                continue;
            }
            if (!quoted && c == ')')
            {
                arguments.Add(current.ToString().Trim());
                close = i;
                return true;
            }
            current.Append(c);
        }

        diagnostic = quoted
            ? "Structure.Load の引用符が閉じていません。"
            : "Structure.Load の閉じ括弧がありません。";
        return false;
    }

    private static bool TryNormalizeModelPath(
        string raw,
        string sourcePath,
        out string normalized,
        out string diagnostic)
    {
        normalized = string.Empty;
        diagnostic = string.Empty;
        string value = raw == null ? string.Empty : raw.Trim();
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[value.Length - 1] == '"') ||
             (value[0] == '\'' && value[value.Length - 1] == '\'')))
        {
            char quote = value[0];
            value = value.Substring(1, value.Length - 2);
            value = quote == '"'
                ? value.Replace("\"\"", "\"")
                : value.Replace("''", "'");
        }

        if (value.Length == 0 || value.Length > MaximumPathLength)
        {
            diagnostic = "Structure.Load の model path が空、または長すぎます。";
            return false;
        }
        if (value.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0)
        {
            diagnostic = "Structure.Load の model path に制御文字があります。";
            return false;
        }

        value = value.Replace('\\', '/');
        if (value.StartsWith("/", StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            (value.Length >= 2 && char.IsLetter(value[0]) && value[1] == ':'))
        {
            diagnostic = "Structure.Load の絶対パスは使用できません。";
            return false;
        }

        // BVE route packs often keep shared structures in a sibling folder.
        // Preserve relative ".." segments here; BveAssetReferenceResolver
        // resolves them against the declaring Map/Structure List and rejects
        // only references that actually escape the selected Scenarios tree.
        string reference;
        if (!BveScenarioReferenceResolver.TryNormalizeReference(value, out reference) ||
            string.IsNullOrWhiteSpace(reference) ||
            !TryNormalizeReferenceSegments(reference, out normalized) ||
            !IsReferenceWithinScenarios(sourcePath, normalized))
        {
            diagnostic = "Structure.Load の model path が不正、または Scenarios フォルダー外を指しています。";
            return false;
        }
        return true;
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
            safe.Add(segment); // Preserve ".." for source-relative tree validation.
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

    private static string FormatSource(BveStructureLoadInput input)
    {
        if (input == null) return "[unknown source]";
        string path = string.IsNullOrEmpty(input.SourcePath)
            ? "route" : input.SourcePath;
        return "[" + path + ":" + input.LineNumber + " @ " +
            input.TrackPosition.ToString("0.###", CultureInfo.InvariantCulture) + "m]";
    }
}
