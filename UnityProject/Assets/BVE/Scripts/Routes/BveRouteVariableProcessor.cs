using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Sequential BVE5 map variable support for numeric expressions.
/// Supports +, -, *, /, %, unary signs and parentheses.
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
        string expanded = ExpandNumericVariables(expression, variables);
        double number;
        var evaluator = new NumericExpressionParser(expanded);
        if (!evaluator.TryParse(out number) ||
            double.IsNaN(number) || double.IsInfinity(number))
        {
            diagnostic = "変数 " + name +
                " の数式を評価できません。数値、変数、+ - * / %、括弧を確認してください。";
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

    private sealed class NumericExpressionParser
    {
        private readonly string text;
        private int position;

        public NumericExpressionParser(string value)
        {
            text = value ?? string.Empty;
        }

        public bool TryParse(out double value)
        {
            value = 0.0;
            try
            {
                SkipWhitespace();
                value = ParseExpression();
                SkipWhitespace();
                return position == text.Length &&
                    !double.IsNaN(value) && !double.IsInfinity(value);
            }
            catch (FormatException)
            {
                value = 0.0;
                return false;
            }
            catch (DivideByZeroException)
            {
                value = 0.0;
                return false;
            }
        }

        private double ParseExpression()
        {
            double value = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (Match('+')) value += ParseTerm();
                else if (Match('-')) value -= ParseTerm();
                else return value;
            }
        }

        private double ParseTerm()
        {
            double value = ParseUnary();
            while (true)
            {
                SkipWhitespace();
                if (Match('*')) value *= ParseUnary();
                else if (Match('/'))
                {
                    double divisor = ParseUnary();
                    if (divisor == 0.0) throw new DivideByZeroException();
                    value /= divisor;
                }
                else if (Match('%'))
                {
                    double divisor = ParseUnary();
                    if (divisor == 0.0) throw new DivideByZeroException();
                    value %= divisor;
                }
                else return value;
            }
        }

        private double ParseUnary()
        {
            SkipWhitespace();
            if (Match('+')) return ParseUnary();
            if (Match('-')) return -ParseUnary();
            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            SkipWhitespace();
            if (Match('('))
            {
                double nested = ParseExpression();
                SkipWhitespace();
                if (!Match(')')) throw new FormatException();
                return nested;
            }

            int start = position;
            bool hasDigit = false;
            while (position < text.Length && char.IsDigit(text[position]))
            {
                hasDigit = true;
                position++;
            }
            if (position < text.Length && text[position] == '.')
            {
                position++;
                while (position < text.Length && char.IsDigit(text[position]))
                {
                    hasDigit = true;
                    position++;
                }
            }
            if (!hasDigit) throw new FormatException();

            if (position < text.Length &&
                (text[position] == 'e' || text[position] == 'E'))
            {
                int exponentStart = position++;
                if (position < text.Length &&
                    (text[position] == '+' || text[position] == '-'))
                    position++;
                int digitsStart = position;
                while (position < text.Length && char.IsDigit(text[position]))
                    position++;
                if (digitsStart == position)
                {
                    position = exponentStart;
                    throw new FormatException();
                }
            }

            double value;
            if (!double.TryParse(text.Substring(start, position - start),
                NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
                throw new FormatException();
            return value;
        }

        private bool Match(char expected)
        {
            if (position >= text.Length || text[position] != expected)
                return false;
            position++;
            return true;
        }

        private void SkipWhitespace()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
                position++;
        }
    }
}
