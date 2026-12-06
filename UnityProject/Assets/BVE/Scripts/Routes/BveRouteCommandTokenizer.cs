using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Parsed argument list for a single BVE route statement.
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
/// Tokenizes BVE command(expression) syntax. Both quote styles are accepted,
/// including modern selectors such as Track['Right'].Position(...).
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
        char quote = '\0';
        for (int i = 0; i < argumentText.Length; i++)
        {
            char c = argumentText[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < argumentText.Length && argumentText[i + 1] == c)
                {
                    current.Append(c);
                    i++;
                }
                else if (quote == '\0')
                {
                    quote = c;
                }
                else if (quote == c)
                {
                    quote = '\0';
                }
                else
                {
                    current.Append(c);
                }
            }
            else if ((c == ',' || c == ';') && quote == '\0')
            {
                result.Values.Add(current.ToString().Trim());
                current.Length = 0;
            }
            else
            {
                current.Append(c);
            }
        }

        if (quote != '\0')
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
        char quote = '\0';
        for (int i = openIndex; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < value.Length && value[i + 1] == c)
                {
                    i++;
                    continue;
                }
                if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
                continue;
            }
            if (quote != '\0') continue;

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
