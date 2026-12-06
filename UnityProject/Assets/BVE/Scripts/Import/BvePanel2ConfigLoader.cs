using System;
using System.Text;

/// <summary>
/// Loads Panel2.cfg through the scenario tree and decodes its declared charset.
/// The parser only retains safe, normalized references; it never opens paths
/// outside the Scenarios tree.
/// </summary>
public static class BvePanel2ConfigLoader
{
    private const int MaximumFileBytes = 1024 * 1024;

    public static BvePanel2ConfigDocument Load(IBveScenarioTree tree, string panelPath)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        string normalizedPath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(panelPath, out normalizedPath))
        {
            var invalid = new BvePanel2ConfigDocument { SourcePath = panelPath ?? string.Empty };
            invalid.Diagnostics.Add("Panel2.cfg の相対パスが不正です。");
            return invalid;
        }

        byte[] bytes;
        try { bytes = tree.ReadAllBytes(normalizedPath); }
        catch (Exception ex)
        {
            var failed = new BvePanel2ConfigDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Panel2.cfg を読み込めません: " + ex.Message);
            return failed;
        }

        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            var failed = new BvePanel2ConfigDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Panel2.cfg が空、またはサイズ上限を超えています。");
            return failed;
        }

        string header = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 256));
        string firstLine = FirstNonEmptyLine(header);
        int colon = firstLine.IndexOf(':');
        string encodingName = colon < 0 ? "utf-8" : firstLine.Substring(colon + 1).Trim();
        try
        {
            string decoded = BveTextEncodingDecoder.Decode(bytes, encodingName);
            return BvePanel2ConfigParser.Parse(normalizedPath, decoded);
        }
        catch (Exception ex)
        {
            var failed = new BvePanel2ConfigDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Panel2.cfg の文字コード変換に失敗しました: " + ex.Message);
            return failed;
        }
    }

    private static string FirstNonEmptyLine(string text)
    {
        string[] lines = (text ?? string.Empty).Replace("\r\n", "\n")
            .Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal) &&
                !line.StartsWith(";", StringComparison.Ordinal))
                return line;
        }
        return string.Empty;
    }
}
