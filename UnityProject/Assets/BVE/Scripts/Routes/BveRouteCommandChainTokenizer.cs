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
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(statement)) return result;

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
            else if (c == ')' && depth > 0)
            {
                depth--;
                if (depth == 0) closedTopLevelExpression = true;
            }
            else if (c == '.' && depth == 0 && closedTopLevelExpression)
            {
                string segment = statement.Substring(segmentStart, i - segmentStart).Trim();
                if (segment.Length > 0) result.Add(segment);
                segmentStart = i;
                closedTopLevelExpression = false;
            }
        }

        string last = statement.Substring(segmentStart).Trim();
        if (last.Length > 0) result.Add(last);
        return result;
    }
}
