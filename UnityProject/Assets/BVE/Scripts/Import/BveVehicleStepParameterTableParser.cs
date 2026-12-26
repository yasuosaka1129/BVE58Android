using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// One BVE step-parameter row. Values map to individual performance curves.
/// </summary>
public sealed class BveVehicleStepParameterRow
{
    public string Name;
    public double[] Values;
}

/// <summary>
/// BveTs Vehicle Performance Table 2.01 parameter table. Unlike speed tables,
/// the first column is a parameter name rather than a speed.
/// </summary>
public sealed class BveVehicleStepParameterTable
{
    public string SourcePath;
    public string Header;
    public string EncodingName;
    public readonly Dictionary<string, BveVehicleStepParameterRow> Rows =
        new Dictionary<string, BveVehicleStepParameterRow>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();
    public int CurveCount { get; internal set; }
}

public static class BveVehicleStepParameterTableParser
{
    private const int MaximumTextLength = 2 * 1024 * 1024;
    private const int MaximumRows = 256;
    private const int MaximumColumns = 129;
    private static readonly HashSet<string> KnownParameters =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BreakerDelay_On", "BreakerDelay_Off", "ResetTime",
            "CurrentReducingTime", "JerkRegulation_Up", "JerkRegulation_Down",
            "RequiredNotch_Up", "RequiredNotch_Down",
            "StepDelay_Up", "StepDelay_Down",
            "CurrentLimitingValue_Empty", "CurrentLimitingValue_Full",
            "CutOffCurrent_Empty", "CutOffCurrent_Full"
        };

    public static bool IsSupportedHeader(string header)
    {
        return BveVehiclePerformanceTableParser.IsSupportedHeader(header);
    }

    public static BveVehicleStepParameterTable Parse(string sourcePath, string text)
    {
        var result = new BveVehicleStepParameterTable
        {
            SourcePath = sourcePath ?? string.Empty
        };
        if (text == null || text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add(text == null
                ? "進段パラメーターテーブルの内容がありません。"
                : "進段パラメーターテーブルがサイズ上限を超えています。");
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int headerLine = -1;
        string headerText = string.Empty;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            headerLine = i;
            headerText = line;
            break;
        }

        int colon = headerText.IndexOf(':');
        string format = (colon < 0 ? headerText :
            headerText.Substring(0, colon)).Trim().TrimEnd(',').Trim();
        if (headerLine < 0 || !IsSupportedHeader(format))
        {
            result.Diagnostics.Add(
                "進段パラメーターテーブルのヘッダーが不正です: " + headerText);
            return result;
        }
        result.Header = format;
        result.EncodingName = BveVehiclePerformanceTableParser
            .NormalizeHeaderEncodingName(
                colon < 0 ? null : headerText.Substring(colon + 1));
        if (result.EncodingName.IndexOfAny(new[] { ' ', '\t' }) >= 0)
        {
            result.Diagnostics.Add("進段パラメーターテーブルの文字コード指定が不正です。");
            return result;
        }

        int expectedColumns = -1;
        for (int i = headerLine + 1; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;
            string[] fields = line.Split(',');
            if (fields.Length < 2 || fields.Length > MaximumColumns)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) + " 列数が不正です。");
                continue;
            }
            if (expectedColumns < 0) expectedColumns = fields.Length;
            else if (fields.Length != expectedColumns)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 行ごとの列数が一致しません。");
                continue;
            }

            string name = fields[0].Trim();
            if (name.Length == 0 || name.Length > 128)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " パラメーター名が不正です。");
                continue;
            }
            if (result.Rows.ContainsKey(name))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 重複したパラメーターを無視しました: " + name);
                continue;
            }

            var values = new double[fields.Length - 1];
            bool valid = true;
            for (int column = 1; column < fields.Length; column++)
            {
                if (!double.TryParse(fields[column].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out values[column - 1]) ||
                    double.IsNaN(values[column - 1]) ||
                    double.IsInfinity(values[column - 1]))
                {
                    valid = false;
                    break;
                }
            }
            if (!valid)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " パラメーター値が不正です。");
                continue;
            }
            if (result.Rows.Count >= MaximumRows)
            {
                result.Diagnostics.Add("進段パラメーターテーブルの行数が上限を超えました。");
                break;
            }

            result.Rows.Add(name, new BveVehicleStepParameterRow
            {
                Name = name,
                Values = values
            });
            if (!KnownParameters.Contains(name))
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 未対応パラメーターを保持しました: " + name);
        }

        if (expectedColumns > 0) result.CurveCount = expectedColumns - 1;
        if (result.Rows.Count == 0)
            result.Diagnostics.Add("進段パラメーターテーブルにデータがありません。");
        return result;
    }

    private static string StripComment(string line)
    {
        int comment = (line ?? string.Empty).IndexOf('#');
        return comment < 0 ? (line ?? string.Empty) : line.Substring(0, comment);
    }

    private static string Source(string path, int line)
    {
        return "[" + (string.IsNullOrEmpty(path) ? "Params" : path) +
            ":" + line + "]";
    }
}
