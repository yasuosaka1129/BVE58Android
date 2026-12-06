using System;
using System.Text;

/// <summary>
/// Loads BveTs Vehicle Parameters 2.01 from an attached Scenarios tree.
/// </summary>
public static class BveVehicleParametersLoader
{
    private const int MaximumFileBytes = 4 * 1024 * 1024;

    public static BveVehicleParametersDocument Load(
        IBveScenarioTree tree, string parametersPath)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        string normalizedPath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            parametersPath, out normalizedPath))
        {
            var invalid = new BveVehicleParametersDocument
            {
                SourcePath = parametersPath ?? string.Empty
            };
            invalid.Diagnostics.Add("Parameters の相対パスが不正です。");
            return invalid;
        }

        byte[] bytes;
        try { bytes = tree.ReadAllBytes(normalizedPath); }
        catch (Exception ex)
        {
            var failed = new BveVehicleParametersDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Parameters を読み込めません: " + ex.Message);
            return failed;
        }

        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            var failed = new BveVehicleParametersDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Parameters が空、またはサイズ上限を超えています。");
            return failed;
        }

        string firstLine = FirstNonEmptyLine(bytes);
        int colon = firstLine.IndexOf(':');
        string encodingName = colon < 0 ? "utf-8" : firstLine.Substring(colon + 1);
        string text;
        try { text = BveTextEncodingDecoder.Decode(bytes, encodingName); }
        catch (Exception ex)
        {
            var failed = new BveVehicleParametersDocument { SourcePath = normalizedPath };
            failed.Diagnostics.Add("Parameters の文字コード変換に失敗しました: " + ex.Message);
            return failed;
        }

        return BveVehicleParametersParser.Parse(normalizedPath, text);
    }

    private static string FirstNonEmptyLine(byte[] bytes)
    {
        int offset = bytes.Length >= 3 && bytes[0] == 0xEF &&
            bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        int length = Math.Min(bytes.Length - offset, 256);
        string header = Encoding.ASCII.GetString(bytes, offset, length);
        string[] lines = header.Replace("\r\n", "\n")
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
