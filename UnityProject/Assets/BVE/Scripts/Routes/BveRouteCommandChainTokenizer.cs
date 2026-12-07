using System;
using System.Collections.Generic;

/// <summary>
/// Splits a route statement containing chained command expressions into
/// individual expressions. Dots inside either quoted string style are preserved.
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
        int bracketDepth = 0;
        char quote = '\0';
        bool closedTopLevelExpression = false;

        for (int i = 0; i < statement.Length; i++)
        {
            char c = statement[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < statement.Length && statement[i + 1] == c)
                {
                    i++;
                    continue;
                }
                if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
                continue;
            }

            if (quote != '\0') continue;
            if (c == '[')
            {
                bracketDepth++;
            }
            else if (c == ']')
            {
                if (bracketDepth == 0)
                {
                    diagnostic = "対応する '[' がない閉じ角括弧 ']' があります。";
                    break;
                }
                bracketDepth--;
            }
            else if (c == '(')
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
            else if (c == '.' && depth == 0 && bracketDepth == 0 && closedTopLevelExpression)
            {
                AddSegment(segments, statement, segmentStart, i);
                segmentStart = i;
                closedTopLevelExpression = false;
            }
        }

        if (diagnostic == null && quote != '\0')
            diagnostic = "コマンド文字列の引用符が閉じていません。";
        if (diagnostic == null && depth > 0)
            diagnostic = "コマンドの閉じ括弧 ')' がありません。";
        if (diagnostic == null && bracketDepth > 0)
            diagnostic = "コマンドの閉じ角括弧 ']' がありません。";

        if (diagnostic != null)
        {
            // The chain is a single syntactic unit. Never expose a valid-looking
            // prefix to callers when any later expression is malformed.
            segments.Clear();
            return false;
        }

        AddSegment(segments, statement, segmentStart, statement.Length);
        return true;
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
