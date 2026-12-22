using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Sequential BVE5 map variable support for numeric expressions.
/// Supports +, -, *, /, %, unary signs, parentheses and the BVE numeric
/// functions rand/pow/sin/cos/tan/sqrt/abs/floor/ceil/min/max. Variable
/// names may be purely numeric ($11, $15, ...), which real routes use for
/// station distances. rand uses a fixed seed so repeated loads of the same
/// route place scenery identically instead of reshuffling every launch.
/// String variables ($namen = 'LED_nakatuTK1'; Train[$namen].Stop(...))
/// and string concatenation in selector keys
/// (Structure['1603peoplel-'+(1+floor(rand(28)))+''].Put(...)) are also
/// supported; both are used throughout the Hankyu pack.
/// </summary>
public static class BveRouteVariableProcessor
{
    private static readonly Random RandomSource = new Random(12345);
    private static readonly object RandomLock = new object();

    internal static double NextRandom(double maximum)
    {
        if (double.IsNaN(maximum) || double.IsInfinity(maximum) ||
            maximum <= 0.0)
            return 0.0;
        lock (RandomLock)
            return RandomSource.NextDouble() * maximum;
    }

    /// <summary>
    /// Evaluates a complete numeric expression such as "16765-66",
    /// "$Cab16+7" (after variable expansion) or "15760+rand(150)".
    /// Returns false for commands and any non-numeric statement.
    /// </summary>
    public static bool TryEvaluateNumericExpression(
        string expression, out double value)
    {
        value = 0.0;
        if (string.IsNullOrWhiteSpace(expression)) return false;
        var evaluator = new NumericExpressionParser(expression.Trim());
        return evaluator.TryParse(out value);
    }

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

        // String assignment: $namen = 'LED_nakatuTK1'; The value is stored
        // with its quotes so Train[$namen] expands to Train['LED_nakatuTK1']
        // exactly as authored. Concatenated right-hand sides have already
        // been folded to a single quoted literal by ExpandNumericVariables.
        string trimmed = expanded.Trim();
        string stringLiteral;
        int literalEnd;
        if (TryReadQuotedLiteral(trimmed, 0, out stringLiteral,
                out literalEnd) &&
            literalEnd == trimmed.Length)
        {
            variables[name] = trimmed;
            return true;
        }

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
        if (string.IsNullOrEmpty(statement))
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

            // Variable names may start with a digit ($11, $15, ...).
            if (quote == '\0' && c == '$' &&
                i + 1 < statement.Length &&
                (char.IsLetterOrDigit(statement[i + 1]) ||
                 statement[i + 1] == '_'))
            {
                int end = i + 2;
                while (end < statement.Length &&
                    (char.IsLetterOrDigit(statement[end]) || statement[end] == '_'))
                    end++;

                string name = statement.Substring(i, end - i);
                string value;
                if (variables != null &&
                    variables.TryGetValue(name, out value))
                    output.Append(value);
                else
                    output.Append(name);
                i = end - 1;
                continue;
            }

            output.Append(c);
        }
        return FoldStringConcatenations(
            EvaluateFunctionCalls(output.ToString()));
    }

    /// <summary>
    /// Reads a quoted literal starting at start. A doubled quote inside the
    /// literal is an escaped quote when followed by a word character, which
    /// keeps the empty literal '' (followed by ']', ',' or an operator)
    /// distinct from an escaped quote. Returns the unescaped content and
    /// the index just past the closing quote.
    /// </summary>
    private static bool TryReadQuotedLiteral(
        string text, int start, out string content, out int end)
    {
        content = null;
        end = start;
        if (text == null || start < 0 || start >= text.Length)
            return false;
        char quote = text[start];
        if (quote != '\'' && quote != '"') return false;

        var builder = new StringBuilder();
        int i = start + 1;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == quote)
            {
                if (i + 2 < text.Length && text[i + 1] == quote &&
                    (char.IsLetterOrDigit(text[i + 2]) ||
                     text[i + 2] == '_' || text[i + 2] == '-'))
                {
                    builder.Append(quote);
                    i += 2;
                    continue;
                }
                content = builder.ToString();
                end = i + 1;
                return true;
            }
            builder.Append(c);
            i++;
        }
        return false;
    }

    /// <summary>
    /// Folds BVE string concatenation such as
    /// '1603peoplel-'+(1+floor(rand(28)))+'' into a single quoted literal
    /// '1603peoplel-13'. Real routes build selector keys this way; without
    /// folding the whole statement is rejected by the command tokenizer and
    /// the placement is lost. A chain is folded only when it has at least
    /// two operands, at least one quoted operand, and every other operand
    /// is a numeric expression; anything else is left untouched so existing
    /// diagnostics still fire.
    /// </summary>
    private static string FoldStringConcatenations(string statement)
    {
        if (string.IsNullOrEmpty(statement) ||
            statement.IndexOf('+') < 0 ||
            (statement.IndexOf('\'') < 0 && statement.IndexOf('"') < 0))
            return statement;

        var output = new StringBuilder(statement.Length);
        int i = 0;
        while (i < statement.Length)
        {
            char c = statement[i];
            if (c != '\'' && c != '"')
            {
                output.Append(c);
                i++;
                continue;
            }

            string folded;
            int chainEnd;
            if (TryFoldChainAt(statement, i, out folded, out chainEnd))
            {
                output.Append(folded);
                i = chainEnd;
            }
            else
            {
                // Copy the literal verbatim so a '+' inside it is never
                // mistaken for concatenation.
                string content;
                int literalEnd;
                if (TryReadQuotedLiteral(statement, i, out content,
                        out literalEnd))
                {
                    output.Append(statement, i, literalEnd - i);
                    i = literalEnd;
                }
                else
                {
                    output.Append(c);
                    i++;
                }
            }
        }
        return output.ToString();
    }

    private static bool TryFoldChainAt(
        string statement, int start, out string folded, out int chainEnd)
    {
        folded = null;
        chainEnd = start;
        var builder = new StringBuilder();
        int operandCount = 0;
        int pos = start;
        while (true)
        {
            while (pos < statement.Length &&
                   char.IsWhiteSpace(statement[pos]))
                pos++;
            if (pos >= statement.Length) return false;

            char c = statement[pos];
            if (c == '\'' || c == '"')
            {
                string content;
                int literalEnd;
                if (!TryReadQuotedLiteral(statement, pos, out content,
                        out literalEnd))
                    return false;
                builder.Append(content);
                pos = literalEnd;
            }
            else
            {
                // Numeric operand: read to the next top-level '+' or to a
                // statement terminator. Parentheses may nest.
                int operandStart = pos;
                int depth = 0;
                while (pos < statement.Length)
                {
                    char ch = statement[pos];
                    if (ch == '(') depth++;
                    else if (ch == ')')
                    {
                        if (depth == 0) break;
                        depth--;
                    }
                    else if (depth == 0 &&
                             (ch == '+' || ch == ',' || ch == ']' ||
                              ch == ';' || ch == '\'' || ch == '"'))
                        break;
                    pos++;
                }
                if (depth != 0 || pos == operandStart) return false;
                double value;
                if (!TryEvaluateNumericExpression(
                        statement.Substring(operandStart, pos - operandStart),
                        out value) ||
                    double.IsNaN(value) || double.IsInfinity(value))
                    return false;
                builder.Append(FormatConcatenatedNumber(value));
            }
            operandCount++;

            int afterOperand = pos;
            while (pos < statement.Length &&
                   char.IsWhiteSpace(statement[pos]))
                pos++;
            if (pos < statement.Length && statement[pos] == '+')
            {
                pos++;
                continue;
            }
            pos = afterOperand;
            break;
        }

        if (operandCount < 2) return false;
        folded = "'" + builder.ToString().Replace("'", "''") + "'";
        chainEnd = pos;
        return true;
    }

    private static string FormatConcatenatedNumber(double value)
    {
        // BVE keys built by concatenation use integer suffixes
        // ('1603peoplel-13'); avoid a trailing ".0" that would miss the
        // structure-list key.
        if (value == Math.Floor(value) && Math.Abs(value) < 1e15)
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static readonly string[] FunctionNames =
    {
        "rand", "pow", "sin", "cos", "tan", "sqrt", "abs",
        "floor", "ceil", "min", "max"
    };

    /// <summary>
    /// Replaces BVE numeric function calls outside quotes with their value,
    /// so downstream argument parsers see plain numbers. Calls whose
    /// arguments are not numeric are left untouched.
    /// </summary>
    private static string EvaluateFunctionCalls(string statement)
    {
        if (string.IsNullOrEmpty(statement) ||
            statement.IndexOf('(') < 0)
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

            if (quote == '\0' && (char.IsLetter(c) || c == '_') &&
                (i == 0 || !(char.IsLetterOrDigit(statement[i - 1]) ||
                             statement[i - 1] == '_' ||
                             statement[i - 1] == '.' ||
                             statement[i - 1] == '$')))
            {
                int nameEnd = i;
                while (nameEnd < statement.Length &&
                    (char.IsLetterOrDigit(statement[nameEnd]) ||
                     statement[nameEnd] == '_'))
                    nameEnd++;
                string name = statement.Substring(i, nameEnd - i);
                int open = nameEnd;
                while (open < statement.Length &&
                    char.IsWhiteSpace(statement[open]))
                    open++;
                if (IsFunctionName(name) && open < statement.Length &&
                    statement[open] == '(')
                {
                    int close = FindMatchingParenthesis(statement, open);
                    if (close > open)
                    {
                        string call = statement.Substring(i, close - i + 1);
                        double value;
                        if (TryEvaluateNumericExpression(call, out value))
                        {
                            output.Append(value.ToString(
                                "R", CultureInfo.InvariantCulture));
                            i = close;
                            continue;
                        }
                    }
                }
            }

            output.Append(c);
        }
        return output.ToString();
    }

    private static bool IsFunctionName(string name)
    {
        for (int i = 0; i < FunctionNames.Length; i++)
            if (string.Equals(name, FunctionNames[i],
                StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static int FindMatchingParenthesis(string text, int open)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c) quote = '\0';
                else if (quote == '\0') quote = c;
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

            if (position < text.Length &&
                (char.IsLetter(text[position]) || text[position] == '_'))
                return ParseFunctionCall();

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

        private double ParseFunctionCall()
        {
            int start = position;
            while (position < text.Length &&
                (char.IsLetterOrDigit(text[position]) || text[position] == '_'))
                position++;
            string name = text.Substring(start, position - start);
            if (!IsFunctionName(name)) throw new FormatException();
            SkipWhitespace();
            if (!Match('(')) throw new FormatException();

            var arguments = new List<double>();
            SkipWhitespace();
            if (!Match(')'))
            {
                while (true)
                {
                    arguments.Add(ParseExpression());
                    SkipWhitespace();
                    if (Match(',')) continue;
                    if (Match(')')) break;
                    throw new FormatException();
                }
            }

            double result;
            switch (name.ToLowerInvariant())
            {
                case "rand":
                    RequireArgumentCount(arguments, 1);
                    result = NextRandom(arguments[0]);
                    break;
                case "pow":
                    RequireArgumentCount(arguments, 2);
                    result = Math.Pow(arguments[0], arguments[1]);
                    break;
                case "sin":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Sin(arguments[0]);
                    break;
                case "cos":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Cos(arguments[0]);
                    break;
                case "tan":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Tan(arguments[0]);
                    break;
                case "sqrt":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Sqrt(arguments[0]);
                    break;
                case "abs":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Abs(arguments[0]);
                    break;
                case "floor":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Floor(arguments[0]);
                    break;
                case "ceil":
                    RequireArgumentCount(arguments, 1);
                    result = Math.Ceiling(arguments[0]);
                    break;
                case "min":
                    RequireArgumentCount(arguments, 2);
                    result = Math.Min(arguments[0], arguments[1]);
                    break;
                case "max":
                    RequireArgumentCount(arguments, 2);
                    result = Math.Max(arguments[0], arguments[1]);
                    break;
                default:
                    throw new FormatException();
            }
            if (double.IsNaN(result) || double.IsInfinity(result))
                throw new FormatException();
            return result;
        }

        private static void RequireArgumentCount(
            List<double> arguments, int expected)
        {
            if (arguments.Count != expected)
                throw new FormatException();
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
