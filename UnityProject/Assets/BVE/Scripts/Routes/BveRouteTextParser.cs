using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// One raw BVE route statement associated with the most recently declared
/// track distance. This is syntax data only; it has not been interpreted.
/// </summary>
[Serializable]
public sealed class BveRouteCommand
{
    // Keep the originating map path on each command so included maps can be
    // diagnosed independently after their commands enter a shared timeline.
    public string SourcePath;
    public double TrackPosition;
    public int LineNumber;
    public string RawStatement;
    public string CommandName;
    public List<string> Arguments = new List<string>();
    public string CommandSuffix;
    public bool HasParentheses;
}

/// <summary>
/// Parsed route text metadata and raw command stream.
/// </summary>
[Serializable]
public sealed class BveRouteDocument
{
    public string SourcePath;
    public string Header;
    public string EncodingName;
    public List<BveRouteCommand> Commands = new List<BveRouteCommand>();
    public List<string> Diagnostics = new List<string>();
}

/// <summary>
/// First-stage BVE route text reader. It recognizes the BveTs Map header,
/// distance markers and semicolon-delimited statements while preserving each
/// command as raw text. It deliberately does not execute BVE commands.
/// </summary>
public static class BveRouteTextParser
{
    public static BveRouteDocument Parse(string sourcePath, string text)
    {
        return Parse(sourcePath, text, null);
    }

    /// <summary>
    /// Parses one map file. When sharedVariables is supplied, variable
    /// assignments are read from and written to that dictionary so a wrapper
    /// map can define $a/$car for the files it includes (and included files
    /// can define variables for later includes), matching BVE's textual
    /// include semantics for the common wrapper pattern.
    /// </summary>
    public static BveRouteDocument Parse(
        string sourcePath, string text,
        IDictionary<string, string> sharedVariables)
    {
        var document = new BveRouteDocument
        {
            SourcePath = sourcePath ?? string.Empty
        };

        if (string.IsNullOrEmpty(text))
        {
            document.Diagnostics.Add("路線ファイルが空です。");
            return document;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerFound = false;
        double currentPosition = 0.0;
        // Legacy "With <context>" declaration (BVE2/4-era syntax,
        // absent from the official BVE5.8 map format and from the
        // Hankyu/Osaka-monorail packs: 0 occurrences). Tracked only
        // so a following bare ".Load(...)" can be normalised to
        // "<context>.Load(...)" for the list-loading contexts;
        // chained segments such as ".Rail(0).Curve(0)" under
        // "With Track" must not be rewritten.
        string withContext = null;
        IDictionary<string, string> routeVariables = sharedVariables ??
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            string line = StripInlineComment(lines[lineIndex]).Trim().TrimStart('\uFEFF');
            if (line.Length == 0) continue;

            if (!headerFound)
            {
                if (line.StartsWith("BveTs Map", StringComparison.OrdinalIgnoreCase))
                {
                    headerFound = true;
                    document.Header = line;
                    document.EncodingName = ReadEncodingName(line);
                }
                else
                {
                    document.Diagnostics.Add("BveTs Map 形式のヘッダーが見つかりません。");
                    return document;
                }
                continue;
            }

            string[] statements = SplitStatements(line);
            for (int statementIndex = 0; statementIndex < statements.Length; statementIndex++)
            {
                string statement = statements[statementIndex].Trim();
                if (statement.Length == 0) continue;

                string variableDiagnostic;
                if (BveRouteVariableProcessor.TryApplyNumericAssignment(
                    statement, routeVariables, out variableDiagnostic))
                    continue;
                if (!string.IsNullOrEmpty(variableDiagnostic))
                {
                    document.Diagnostics.Add("行 " +
                        (lineIndex + 1).ToString(CultureInfo.InvariantCulture) +
                        ": " + variableDiagnostic);
                    continue;
                }
                statement = BveRouteVariableProcessor.ExpandNumericVariables(
                    statement, routeVariables);

                if (statement.StartsWith("With ",
                        StringComparison.OrdinalIgnoreCase) &&
                    statement.IndexOf('(') < 0)
                {
                    string context = statement.Substring(5).Trim();
                    if (context.Length > 0 &&
                        context.IndexOfAny(new[] { ' ', '\t', '.' }) < 0)
                        withContext = context;
                }
                else if (withContext != null &&
                    IsListLoadContext(withContext) &&
                    statement.StartsWith(".Load(",
                        StringComparison.OrdinalIgnoreCase))
                {
                    statement = withContext + statement;
                }

                // Distance statements are numeric expressions in real maps:
                // "9981;", "16765-66;", "$Cab16+7;", "15760+rand(150);".
                // Treating only plain numbers as distances left the current
                // position stale and misplaced every following structure.
                double distance;
                if (BveRouteVariableProcessor.TryEvaluateNumericExpression(
                    statement, out distance))
                {
                    if (distance < 0.0 || double.IsNaN(distance) || double.IsInfinity(distance))
                    {
                        document.Diagnostics.Add("不正な距離指定です（行 " +
                            (lineIndex + 1).ToString(CultureInfo.InvariantCulture) + "）。");
                        continue;
                    }

                    currentPosition = distance;
                    continue;
                }

                // BVE map files may declare global settings and command
                // context (for example, With Structure / Structure.Load)
                // before the first explicit distance marker. BVE's initial
                // track position is zero, so retain those commands at 0 m
                // instead of rejecting them as malformed.
                List<string> chainSegments;
                string chainDiagnostic;
                bool chainValid = BveRouteCommandChainTokenizer.TrySplit(
                    statement, out chainSegments, out chainDiagnostic);
                if (!chainValid)
                {
                    document.Diagnostics.Add("行 " +
                        (lineIndex + 1).ToString(CultureInfo.InvariantCulture) +
                        ": " + chainDiagnostic);
                    // A malformed chain is one invalid statement. Do not
                    // execute a valid-looking prefix while silently dropping
                    // the malformed remainder.
                    continue;
                }

                var parsedCommands = new List<BveRouteCommand>();
                string segmentDiagnostic = null;
                for (int segmentIndex = 0; segmentIndex < chainSegments.Count; segmentIndex++)
                {
                    string segment = chainSegments[segmentIndex];
                    BveRouteCommandArguments parsed =
                        BveRouteCommandTokenizer.Tokenize(segment);
                    if (!string.IsNullOrEmpty(parsed.Diagnostic))
                    {
                        segmentDiagnostic = parsed.Diagnostic;
                        break;
                    }

                    var command = new BveRouteCommand
                    {
                        SourcePath = document.SourcePath,
                        TrackPosition = currentPosition,
                        LineNumber = lineIndex + 1,
                        RawStatement = segment,
                        CommandName = parsed.CommandName,
                        CommandSuffix = parsed.Suffix,
                        HasParentheses = parsed.HasParentheses
                    };
                    // Arguments are numeric expressions in real maps
                    // (Enable($a+45), Put(0,-3,-1.3,-2,...) after variable
                    // expansion). Evaluate complete numeric expressions so
                    // downstream parsers see plain numbers; string keys,
                    // paths and times do not evaluate and pass through.
                    for (int argumentIndex = 0;
                        argumentIndex < parsed.Values.Count; argumentIndex++)
                    {
                        string argument = parsed.Values[argumentIndex];
                        double numericArgument;
                        if (BveRouteVariableProcessor
                            .TryEvaluateNumericExpression(
                                argument, out numericArgument))
                            argument = numericArgument.ToString(
                                "R", CultureInfo.InvariantCulture);
                        command.Arguments.Add(argument);
                    }
                    parsedCommands.Add(command);
                }

                if (segmentDiagnostic != null)
                {
                    document.Diagnostics.Add("行 " +
                        (lineIndex + 1).ToString(CultureInfo.InvariantCulture) +
                        ": " + segmentDiagnostic);
                    // A statement containing a malformed segment is rejected
                    // as a whole, rather than executing its valid neighbors.
                    continue;
                }

                document.Commands.AddRange(parsedCommands);
            }
        }

        if (!headerFound)
            document.Diagnostics.Add("BveTs Map 形式のヘッダーが見つかりません。");

        if (document.Commands.Count == 0)
            document.Diagnostics.Add("解析できる路線コマンドがありません。");

        return document;
    }

    // Contexts whose bare ".Load(...)" under a legacy With
    // declaration means the same list load as the BVE5 spelling.
    private static bool IsListLoadContext(string context)
    {
        return string.Equals(context, "Structure",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(context, "Signal",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(context, "Sound",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(context, "Sound3D",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(context, "Station",
                StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Decodes bytes using the encoding declared in the BveTs Map header.
    /// Android decoding is delegated to the platform charset implementation.
    /// </summary>
    public static BveRouteDocument ParseBytes(string sourcePath, byte[] bytes)
    {
        return ParseBytes(sourcePath, bytes, null);
    }

    public static BveRouteDocument ParseBytes(
        string sourcePath, byte[] bytes,
        IDictionary<string, string> sharedVariables)
    {
        if (bytes == null)
        {
            var failed = new BveRouteDocument { SourcePath = sourcePath ?? string.Empty };
            failed.Diagnostics.Add("路線ファイルの読み込み結果が null です。");
            return failed;
        }

        bool hasUtf8Bom = bytes.Length >= 3 &&
            bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        bool hasUtf16Bom = bytes.Length >= 2 &&
            ((bytes[0] == 0xFF && bytes[1] == 0xFE) ||
             (bytes[0] == 0xFE && bytes[1] == 0xFF));
        string firstLine = string.Empty;
        string encodingName = "utf-8";

        try
        {
            // Some Japanese BVE packages contain BOM-less UTF-16 map files.
            // Their ASCII header looks like B\\0v\\0e\\0T\\0s\\0 to a byte reader.
            if (!hasUtf8Bom && !hasUtf16Bom &&
                BveTextEncodingDecoder.IsLikelyUtf16(bytes))
                return Parse(sourcePath,
                    BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j"),
                    sharedVariables);
            if (hasUtf8Bom || hasUtf16Bom)
            {
                // ASCII decoding corrupts UTF-16 headers with embedded NULs.
                // Decode the BOM-marked header first, then let the BOM select
                // the actual decoder regardless of the header's declared charset.
                string bomText = BveTextEncodingDecoder.DecodeAuto(bytes, "utf-8");
                firstLine = FirstNonEmptyLine(bomText);
                encodingName = ReadEncodingName(firstLine);
            }
            else
            {
                string asciiHeader = Encoding.ASCII.GetString(
                    bytes, 0, Math.Min(bytes.Length, 256));
                firstLine = FirstNonEmptyLine(asciiHeader);
                encodingName = ReadEncodingName(firstLine);
            }

            string decoded = hasUtf8Bom || hasUtf16Bom
                ? BveTextEncodingDecoder.DecodeAuto(bytes, encodingName)
                : BveTextEncodingDecoder.Decode(bytes, encodingName);
            return Parse(sourcePath, decoded, sharedVariables);
        }
        catch (Exception ex)
        {
            var failed = new BveRouteDocument
            {
                SourcePath = sourcePath ?? string.Empty,
                Header = firstLine,
                EncodingName = encodingName
            };
            failed.Diagnostics.Add("路線ファイルの文字コードを変換できません: " + ex.Message);
            return failed;
        }
    }

    private static string[] SplitStatements(string line)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        char quote = '\0';
        int parenthesisDepth = 0;
        int bracketDepth = 0;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < line.Length && line[i + 1] == c)
                {
                    current.Append(c);
                    current.Append(line[++i]);
                    continue;
                }
                if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
                current.Append(c);
                continue;
            }

            if (quote == '\0')
            {
                if (c == '(') parenthesisDepth++;
                else if (c == ')' && parenthesisDepth > 0) parenthesisDepth--;
                else if (c == '[') bracketDepth++;
                else if (c == ']' && bracketDepth > 0) bracketDepth--;
            }

            // In BVE5, semicolons inside command parentheses separate
            // arguments (e.g. Legacy.Curve(500; 0.1)); only top-level
            // semicolons terminate a statement.
            if (c == ';' && quote == '\0' &&
                parenthesisDepth == 0 && bracketDepth == 0)
            {
                result.Add(current.ToString());
                current.Length = 0;
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0) result.Add(current.ToString());
        return result.ToArray();
    }

    private static string StripInlineComment(string line)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;
        char quote = '\0';

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' || c == '\'')
            {
                // Doubled matching quotes represent a literal quote character.
                if (quote == c && i + 1 < line.Length && line[i + 1] == c)
                {
                    i++;
                    continue;
                }
                if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
                continue;
            }

            // BVE map comments start with '#' or '//' and run to end of
            // line. Without '#' handling, comment text after a statement
            // (for example "$a=42240; #11:44:00") was tokenized as a
            // bogus command.
            if (quote == '\0' && c == '#')
                return line.Substring(0, i);
            if (quote == '\0' && c == '/' &&
                i + 1 < line.Length && line[i + 1] == '/')
                return line.Substring(0, i);
        }
        return line;
    }

    private static string ReadEncodingName(string header)
    {
        if (string.IsNullOrEmpty(header)) return "utf-8";
        int colon = header.IndexOf(':');
        return colon >= 0 && colon < header.Length - 1
            ? header.Substring(colon + 1).Trim()
            : "utf-8";
    }

    private static string FirstNonEmptyLine(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string value = lines[i].Trim().TrimStart('\uFEFF');
            if (value.Length > 0) return value;
        }
        return string.Empty;
    }
}
