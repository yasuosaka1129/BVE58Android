using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Minimal sequential support for numeric BVE5 map variables.
/// Expressions beyond a single numeric literal are deliberately diagnosed
/// rather than evaluated incorrectly.
/// </summary>
public static class BveRouteVariableProcessor
{
    public static bool TryApplyNumericAssignment(
        string statement,
        IDictionary<string, string> variables,
        out string diagnostic)
    {
        diagnostic = null;
        if (string.IsNullOrWhiteSpace(statement) || variables == null)
            return false;

        int equals = statement.IndexOf('=');
        if (equals < 0) return false;

        string name = statement.Substring(0, equals).Trim();
        if (name.Length < 2 || name[0] != '$')
            return false;
        for (int i = 1; i < name.Length; i++)
        {
            char c = name[i];
            if (!(char.IsLetterOrDigit(c) || c == '_'))
            {
                diagnostic = "変数名が不正です: " + name;
                return false;
            }
        }

        string expression = statement.Substring(equals + 1).Trim();
        double number;
        if (!double.TryParse(expression, NumberStyles.Float,
            CultureInfo.InvariantCulture, out number) ||
            double.IsNaN(number) || double.IsInfinity(number))
        {
            diagnostic = "変数 " + name +
                " の式は現在、有限の数値リテラルのみ対応しています。";
            return false;
        }

        variables[name] = number.ToString("R", CultureInfo.InvariantCulture);
        return true;
    }

    public static string ExpandNumericVariables(
        string statement,
        IDictionary<string, string> variables)
    {
        if (string.IsNullOrEmpty(statement) || variables == null ||
            variables.Count == 0)
            return statement ?? string.Empty;

        var output = new StringBuilder(statement.Length);
        char quote = '\0';
        for (int i = 0; i < statement.Length; i++)
        {
            char c = statement[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c) quote = '\0';
                else if (quote == '\0') quote = c;
                output.Append(c);
                continue;
            }

            if (quote == '\0' && c == '$' &&
                i + 1 < statement.Length &&
                (char.IsLetter(statement[i + 1]) || statement[i + 1] == '_'))
            {
                int end = i + 2;
                while (end < statement.Length &&
                    (char.IsLetterOrDigit(statement[end]) || statement[end] == '_'))
                    end++;

                string name = statement.Substring(i, end - i);
                string value;
                if (variables.TryGetValue(name, out value))
                    output.Append(value);
                else
                    output.Append(name);
                i = end - 1;
                continue;
            }

            output.Append(c);
        }
        return output.ToString();
    }
}
