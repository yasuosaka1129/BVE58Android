using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Parsed argument list for a single raw BVE route statement.
/// Values remain strings because command-specific typing is handled later.
/// </summary>
[Serializable]
public sealed class BveRouteCommandArguments
{
    public string CommandName;
    public List<string> Values = new List<string>();
    public string Suffix;
    public bool HasParentheses;
    public string Diagnostic;
}

/// <summary>
/// Tokenizes the common command(expression) shape without assigning BVE
/// semantics. Quoted commas and escaped doubled quotes are preserved.
/// </summary>
public static class BveRouteCommandTokenizer
{
    public static BveRouteCommandArguments Tokenize(string statement)
    {
        var result = new BveRouteCommandArguments();
        if (string.IsNullOrWhiteSpace(statement))
        {
            result.Diagnostic = "空のコマンドです。";
            return result;
        }

        string value = statement.Trim();
        if (value.StartsWith(".", StringComparison.Ordinal))
            value = value.Substring(1);

        int open = value.IndexOf('(');
        if (open < 0)
        {
            result.CommandName = value.Trim();
            if (result.CommandName.Length == 0)
                result.Diagnostic = "コマンド名がありません。";
            return result;
        }

        result.CommandName = value.Substring(0, open).Trim();
        result.HasParentheses = true;
        if (result.CommandName.Length == 0)
        {
            result.Diagnostic = "コマンド名がありません。";
            return result;
        }

        int close = FindClosingParenthesis(value, open);
        if (close < 0)
        {
            result.Diagnostic = "コマンドの閉じ括弧 ')' がありません。";
            return result;
        }

        result.Suffix = value.Substring(close + 1).Trim();
        if (result.Suffix.Length > 0)
        {
            result.Diagnostic = "コマンドの閉じ括弧 ')' の後に余分な文字があります: " +
                result.Suffix;
            return result;
        }

        string argumentText = value.Substring(open + 1, close - open - 1);
        if (argumentText.Trim().Length == 0) return result;

        var current = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < argumentText.Length; i++)
        {
            char c = argumentText[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < argumentText.Length && argumentText[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                result.Values.Add(current.ToString().Trim());
                current.Length = 0;
            }
            else
            {
                current.Append(c);
            }
        }

        if (inQuotes)
        {
            result.Diagnostic = "文字列引数の引用符が閉じていません。";
            return result;
        }

        result.Values.Add(current.ToString().Trim());
        return result;
    }

    private static int FindClosingParenthesis(string value, int openIndex)
    {
        int depth = 0;
        bool inQuotes = false;
        for (int i = openIndex; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '"')
            {
                // A doubled quote inside a quoted string represents one literal quote.
                if (inQuotes && i + 1 < value.Length && value[i + 1] == '"')
                {
                    i++;
                    continue;
                }
                inQuotes = !inQuotes;
                continue;
            }
            if (inQuotes) continue;

            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }
}
