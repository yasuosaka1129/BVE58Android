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
        var allPaths = new List<string>();
        var availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string path in tree.EnumerateFilesRecursively())
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            allPaths.Add(path);

            string normalized;
            if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                availablePaths.Add(normalized);
        }

        foreach (string relativePath in allPaths)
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

            if (bytes == null)
            {
                var failed = new BveScenarioInfo { SourceName = relativePath };
                failed.Diagnostics.Add("ファイルの読み込み結果が null です。");
                scenarios.Add(failed);
                continue;
            }

            string text;
            try
            {
                int headerOffset = HasUtf8Bom(bytes) ? 3 : 0;
                string header = Encoding.ASCII.GetString(
                    bytes, headerOffset, Math.Min(Math.Max(0, bytes.Length - headerOffset), 256));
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

            info.ResolvedRoutes =
                BveScenarioReferenceResolver.Resolve(relativePath, info.Routes, availablePaths);
            info.ResolvedVehicles =
                BveScenarioReferenceResolver.Resolve(relativePath, info.Vehicles, availablePaths);

            AddReferenceDiagnostics(info, info.ResolvedRoutes, "Route");
            AddReferenceDiagnostics(info, info.ResolvedVehicles, "Vehicle");

            // Scenario preview images are also relative to the scenario file.
            // Validate the path without loading image bytes in the catalog phase.
            if (!string.IsNullOrWhiteSpace(info.ImagePath))
            {
                var imageReference = new List<BveScenarioReference>
                {
                    new BveScenarioReference { Path = info.ImagePath, Weight = 1f }
                };
                List<BveResolvedReference> imageResults =
                    BveScenarioReferenceResolver.Resolve(relativePath, imageReference, availablePaths);
                AddReferenceDiagnostics(info, imageResults, "Image");
                if (imageResults.Count > 0 && imageResults[0].Exists)
                    info.ResolvedImagePath = imageResults[0].ResolvedPath;
            }

            scenarios.Add(info);
        }

        return scenarios;
    }

    private static void AddReferenceDiagnostics(BveScenarioInfo info,
        List<BveResolvedReference> references, string kind)
    {
        for (int i = 0; i < references.Count; i++)
        {
            BveResolvedReference reference = references[i];
            if (reference != null && !reference.Exists &&
                !string.IsNullOrEmpty(reference.Diagnostic))
                info.Diagnostics.Add(kind + ": " + reference.Diagnostic);
        }
    }

    private static bool HasUtf8Bom(byte[] bytes)
    {
        return bytes != null && bytes.Length >= 3 &&
            bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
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
