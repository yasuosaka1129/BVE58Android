using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Platform adapter for the user-selected Scenarios document tree.
/// Android implementation will use Storage Access Framework document URIs;
/// Editor/test implementation may use ordinary files.
/// Paths returned here are relative to the selected Scenarios root.
/// </summary>
public interface IBveScenarioTree
{
    IEnumerable<string> EnumerateFilesRecursively();
    byte[] ReadAllBytes(string relativePath);
}

/// <summary>
/// Read-only catalog builder. It never extracts, deletes, or modifies route files.
/// </summary>
public static class BveScenarioCatalog
{
    public static List<BveScenarioInfo> Scan(IBveScenarioTree tree)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));

        var scenarios = new List<BveScenarioInfo>();
        foreach (string relativePath in tree.EnumerateFilesRecursively())
        {
            if (string.IsNullOrWhiteSpace(relativePath) ||
                !relativePath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                continue;

            byte[] bytes;
            try
            {
                bytes = tree.ReadAllBytes(relativePath);
            }
            catch (Exception ex)
            {
                var failed = new BveScenarioInfo { SourceName = relativePath };
                failed.Diagnostics.Add("ファイルを読み込めません: " + ex.Message);
                scenarios.Add(failed);
                continue;
            }

            string text;
            try
            {
                string header = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 256));
                string encodingName = DetectEncodingName(header);
                text = BveScenarioParser.Decode(bytes, encodingName);
            }
            catch (Exception ex)
            {
                var failed = new BveScenarioInfo { SourceName = relativePath };
                failed.Diagnostics.Add("文字コードを判定・変換できません: " + ex.Message);
                scenarios.Add(failed);
                continue;
            }

            // Ignore ordinary text files that are not BVE scenario files.
            string firstNonEmpty = FindFirstNonEmptyLine(text);
            if (!firstNonEmpty.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase))
                continue;

            BveScenarioInfo info = BveScenarioParser.Parse(relativePath, text);
            scenarios.Add(info);
        }

        return scenarios;
    }

    private static string DetectEncodingName(string header)
    {
        string firstLine = FindFirstNonEmptyLine(header);
        int colon = firstLine.IndexOf(':');
        if (colon >= 0 && colon < firstLine.Length - 1)
            return firstLine.Substring(colon + 1).Trim();
        return "utf-8";
    }

    private static string FindFirstNonEmptyLine(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length > 0 && !line.StartsWith(";", StringComparison.Ordinal))
                return line;
        }
        return string.Empty;
    }
}
