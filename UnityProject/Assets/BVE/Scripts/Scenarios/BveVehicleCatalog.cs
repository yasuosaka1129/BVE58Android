using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// One Vehicle.txt discovered inside the user-selected Scenarios tree.
/// DisplayName is deliberately based on its folder so multiple Vehicle.txt
/// files can be distinguished in a simple selection screen.
/// </summary>
[Serializable]
public sealed class BveVehicleCatalogEntry
{
    public string RelativePath;
    public string DisplayName;
    public bool HasPerformanceCurve;
    public bool HasParameters;

    public string ReadinessLabel
    {
        get
        {
            if (HasPerformanceCurve && HasParameters) return "性能・車両設定あり";
            if (HasPerformanceCurve) return "性能データあり / 車両設定なし";
            if (HasParameters) return "車両設定あり / 性能データなし";
            return "基本設定のみ・簡易走行";
        }
    }
}

/// <summary>
/// Discovers BveTs Vehicle 2.00 files in the selected Scenarios tree.
/// This is a read-only index; it does not execute ATS plugins or load models.
/// </summary>
public static class BveVehicleCatalog
{
    private const int MaximumFileBytes = 1024 * 1024;

    public static List<BveVehicleCatalogEntry> Scan(
        IBveScenarioTree tree, IList<string> diagnostics = null)
    {
        return ScanInternal(tree, null, diagnostics);
    }

    /// <summary>
    /// Reads only Vehicle.txt files referenced by the discovered root-level
    /// scenarios. If any scenario has no usable Vehicle reference, retain the
    /// existing manual Vehicle.txt fallback by indexing Vehicle.txt candidates.
    /// </summary>
    public static List<BveVehicleCatalogEntry> ScanReferenced(
        IBveScenarioTree tree, IList<BveScenarioInfo> scenarios,
        IList<string> diagnostics = null)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        var referencedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool needsManualFallback = scenarios == null || scenarios.Count == 0;
        if (scenarios != null)
        {
            for (int i = 0; i < scenarios.Count; i++)
            {
                BveScenarioInfo scenario = scenarios[i];
                if (scenario == null || scenario.ResolvedVehicles == null ||
                    scenario.ResolvedVehicles.Count == 0)
                {
                    needsManualFallback = true;
                    continue;
                }

                bool hasUsableReference = false;
                for (int j = 0; j < scenario.ResolvedVehicles.Count; j++)
                {
                    BveResolvedReference reference = scenario.ResolvedVehicles[j];
                    if (reference == null || !reference.Exists ||
                        string.IsNullOrWhiteSpace(reference.ResolvedPath))
                        continue;
                    referencedPaths.Add(reference.ResolvedPath);
                    hasUsableReference = true;
                }
                if (!hasUsableReference) needsManualFallback = true;
            }
        }

        return ScanInternal(tree, needsManualFallback ? null : referencedPaths,
            diagnostics);
    }

    private static List<BveVehicleCatalogEntry> ScanInternal(
        IBveScenarioTree tree, ISet<string> allowedPaths,
        IList<string> diagnostics)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        var entries = new List<BveVehicleCatalogEntry>();
        IEnumerable<string> paths;
        try { paths = tree.EnumerateFilesRecursively(); }
        catch (Exception ex)
        {
            if (diagnostics != null)
                diagnostics.Add("Vehicle.txt の一覧を取得できません: " + ex.Message);
            return entries;
        }

        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;
            int separator = path.LastIndexOf('/');
            string fileName = separator < 0 ? path : path.Substring(separator + 1);
            // Only Vehicle.txt can be a vehicle definition. Avoid opening every
            // unrelated Route/Scenario/Structure text file in a multi-GB tree.
            if (!string.Equals(fileName, "Vehicle.txt",
                StringComparison.OrdinalIgnoreCase))
                continue;

            string normalized;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                continue;
            if (allowedPaths != null && !allowedPaths.Contains(normalized))
                continue;

            byte[] bytes;
            try { bytes = tree.ReadAllBytes(normalized); }
            catch (Exception ex)
            {
                if (diagnostics != null)
                    diagnostics.Add(normalized + " を確認できません: " + ex.Message);
                continue;
            }
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
                continue;

            try
            {
                // Vehicle files also commonly use Windows-31J without an
                // explicit encoding declaration; use the same robust decoder.
                string decoded = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
                BveVehicleFileDocument document =
                    BveVehicleFileParser.Parse(normalized, decoded);
                if (!string.Equals(document.Header, "BveTs Vehicle 2.00",
                    StringComparison.OrdinalIgnoreCase))
                    continue;

                string directory = GetDirectory(normalized);
                string display = directory.Length == 0
                    ? "Scenarios 直下 / Vehicle.txt"
                    : directory + " / Vehicle.txt";
                entries.Add(new BveVehicleCatalogEntry
                {
                    RelativePath = normalized,
                    DisplayName = display,
                    HasPerformanceCurve = document.Get("PerformanceCurve") != null,
                    HasParameters = document.Get("Parameters") != null
                });
            }
            catch (Exception ex)
            {
                if (diagnostics != null)
                    diagnostics.Add(normalized + " の車両形式を確認できません: " + ex.Message);
            }
        }

        entries.Sort(delegate(BveVehicleCatalogEntry a, BveVehicleCatalogEntry b)
        {
            return StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });
        return entries;
    }

    public static bool ContainsPath(
        IList<BveVehicleCatalogEntry> entries, string path)
    {
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized) ||
            entries == null)
            return false;

        for (int i = 0; i < entries.Count; i++)
            if (entries[i] != null && string.Equals(
                entries[i].RelativePath, normalized,
                StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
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

    private static string GetDirectory(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }
}
