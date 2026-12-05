using System;
using System.Collections.Generic;

/// <summary>
/// Splits a route statement containing chained command expressions into
/// individual expressions. It only splits a dot after a balanced expression
/// at top level; dots inside arguments and quoted strings are preserved.
/// </summary>
public static class BveRouteCommandChainTokenizer
{
    public static List<string> Split(string statement)
    {
        List<string> segments;
        string diagnostic;
        TrySplit(statement, out segments, out diagnostic);
        return segments;
    }

    /// <summary>
    /// Splits a command chain and reports malformed quote/parenthesis structure.
    /// Segments are still returned on failure so callers can retain diagnostic
    /// context rather than silently discarding the original statement.
    /// </summary>
    public static bool TrySplit(
        string statement,
        out List<string> segments,
        out string diagnostic)
    {
        segments = new List<string>();
        diagnostic = null;

        if (string.IsNullOrWhiteSpace(statement)) return true;

        int segmentStart = 0;
        int depth = 0;
        bool inQuotes = false;
        bool closedTopLevelExpression = false;

        for (int i = 0; i < statement.Length; i++)
        {
            char c = statement[i];

            if (c == '"')
            {
                if (inQuotes && i + 1 < statement.Length && statement[i + 1] == '"')
                {
                    i++;
                    continue;
                }
                inQuotes = !inQuotes;
                continue;
            }

            if (inQuotes) continue;

            if (c == '(')
            {
                depth++;
                closedTopLevelExpression = false;
            }
            else if (c == ')')
            {
                if (depth == 0)
                {
                    diagnostic = "対応する '(' がない閉じ括弧 ')' があります。";
                    break;
                }

                depth--;
                if (depth == 0) closedTopLevelExpression = true;
            }
            else if (c == '.' && depth == 0 && closedTopLevelExpression)
            {
                AddSegment(segments, statement, segmentStart, i);
                segmentStart = i;
                closedTopLevelExpression = false;
            }
        }

        if (diagnostic == null && inQuotes)
            diagnostic = "コマンド文字列の引用符が閉じていません。";
        if (diagnostic == null && depth > 0)
            diagnostic = "コマンドの閉じ括弧 ')' がありません。";

        AddSegment(segments, statement, segmentStart, statement.Length);
        return diagnostic == null;
    }

    private static void AddSegment(
        List<string> segments,
        string statement,
        int start,
        int end)
    {
        string segment = statement.Substring(start, end - start).Trim();
        if (segment.Length > 0) segments.Add(segment);
    }
}
