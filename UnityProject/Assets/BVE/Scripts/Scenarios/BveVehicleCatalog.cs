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
    /// Reads only Vehicle.txt files explicitly referenced by root-level
    /// scenarios. BVE 5.8 scenario selection does not offer an unrelated
    /// manual vehicle picker, so unreferenced Vehicle.txt files are ignored.
    /// </summary>
    public static List<BveVehicleCatalogEntry> ScanReferenced(
        IBveScenarioTree tree, IList<BveScenarioInfo> scenarios,
        IList<string> diagnostics = null)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        var entries = new List<BveVehicleCatalogEntry>();
        var referencedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scenarios == null) return entries;

        // Read the exact paths declared by Scenario files. Do not rediscover
        // them by filename: BVE packages may reference a Vehicle definition
        // whose filename is not literally "Vehicle.txt".
        for (int i = 0; i < scenarios.Count; i++)
        {
            BveScenarioInfo scenario = scenarios[i];
            if (scenario == null || scenario.ResolvedVehicles == null)
                continue;

            for (int j = 0; j < scenario.ResolvedVehicles.Count; j++)
            {
                BveResolvedReference reference = scenario.ResolvedVehicles[j];
                if (reference == null || !reference.Exists ||
                    string.IsNullOrWhiteSpace(reference.ResolvedPath))
                    continue;

                string normalized;
                if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                    reference.ResolvedPath, out normalized) ||
                    !referencedPaths.Add(normalized))
                    continue;

                BveVehicleCatalogEntry entry = ReadReferencedVehicle(
                    tree, normalized, diagnostics);
                if (entry != null) entries.Add(entry);
            }
        }

        entries.Sort(delegate(BveVehicleCatalogEntry a, BveVehicleCatalogEntry b)
        {
            return StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });
        return entries;
    }

    /// <summary>
    /// Incremental version used by the Android selection screen. It resolves
    /// the unique Vehicle references first, then reads at most one Vehicle
    /// definition per coroutine step so the UI can repaint between files.
    /// </summary>
    public static System.Collections.IEnumerator ScanReferencedIncrementally(
        IBveScenarioTree tree, IList<BveScenarioInfo> scenarios,
        List<BveVehicleCatalogEntry> entries, IList<string> diagnostics,
        Action<int, int> reportProgress)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        entries.Clear();

        var referencedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var orderedPaths = new List<string>();
        if (scenarios != null)
        {
            for (int i = 0; i < scenarios.Count; i++)
            {
                BveScenarioInfo scenario = scenarios[i];
                if (scenario == null || scenario.ResolvedVehicles == null)
                    continue;

                for (int j = 0; j < scenario.ResolvedVehicles.Count; j++)
                {
                    BveResolvedReference reference = scenario.ResolvedVehicles[j];
                    if (reference == null || !reference.Exists ||
                        string.IsNullOrWhiteSpace(reference.ResolvedPath))
                        continue;

                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                        reference.ResolvedPath, out normalized) &&
                        referencedPaths.Add(normalized))
                        orderedPaths.Add(normalized);
                }
            }
        }

        reportProgress?.Invoke(0, orderedPaths.Count);
        for (int i = 0; i < orderedPaths.Count; i++)
        {
            BveVehicleCatalogEntry entry = ReadReferencedVehicle(
                tree, orderedPaths[i], diagnostics);
            if (entry != null) entries.Add(entry);
            reportProgress?.Invoke(i + 1, orderedPaths.Count);
            yield return null;
        }

        entries.Sort(delegate(BveVehicleCatalogEntry a, BveVehicleCatalogEntry b)
        {
            return StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });
    }

    private static BveVehicleCatalogEntry ReadReferencedVehicle(
        IBveScenarioTree tree, string normalizedPath, IList<string> diagnostics)
    {
        // Cataloging only needs to validate Vehicle.txt and confirm that its
        // required dependency paths exist. Do not load/parse PerformanceCurve,
        // Parameters, Panel2, Sound or image assets here: a single large train
        // package can otherwise block the scenario-selection screen for a long
        // time. Full dependency loading is deferred until the user starts it.
        byte[] bytes;
        try
        {
            bytes = tree.ReadAllBytes(normalizedPath);
        }
        catch (Exception ex)
        {
            if (diagnostics != null)
                diagnostics.Add(normalizedPath + " を読み込めません: " + ex.Message);
            return null;
        }

        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            if (diagnostics != null)
                diagnostics.Add(normalizedPath + " が空、またはサイズ上限を超えています。");
            return null;
        }

        BveVehicleFileDocument document;
        try
        {
            document = BveVehicleFileParser.Parse(
                normalizedPath, DecodeVehicleText(bytes));
        }
        catch (Exception ex)
        {
            if (diagnostics != null)
                diagnostics.Add(normalizedPath + " の解析に失敗しました: " + ex.Message);
            return null;
        }

        if (document == null || !string.Equals(
            document.Header, "BveTs Vehicle 2.00",
            StringComparison.OrdinalIgnoreCase))
        {
            if (diagnostics != null)
            {
                if (document != null)
                    for (int i = 0; i < document.Diagnostics.Count && i < 8; i++)
                        diagnostics.Add(normalizedPath + ": " + document.Diagnostics[i]);
                else
                    diagnostics.Add(normalizedPath + " は有効な Vehicle 2.00 形式ではありません。");
            }
            return null;
        }

        var requiredDeclarations = new List<BveScenarioReference>();
        var requiredKeysPresent = new List<string>();
        string[] requiredKeys = { "Parameters", "PerformanceCurve" };
        for (int i = 0; i < requiredKeys.Length; i++)
        {
            BveVehicleFileReference declaration = document.Get(requiredKeys[i]);
            if (declaration != null)
            {
                requiredKeysPresent.Add(requiredKeys[i]);
                requiredDeclarations.Add(new BveScenarioReference
                {
                    Path = declaration.OriginalPath,
                    Weight = 1f
                });
            }
        }

        var selectiveTree = tree as IBveScenarioSelectiveTree;
        List<BveResolvedReference> resolved;
        if (selectiveTree != null)
        {
            resolved = BveScenarioReferenceResolver.Resolve(
                normalizedPath, requiredDeclarations, selectiveTree);
        }
        else
        {
            var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                        available.Add(normalized);
                }
                resolved = BveScenarioReferenceResolver.Resolve(
                    normalizedPath, requiredDeclarations, available);
            }
            catch (Exception ex)
            {
                if (diagnostics != null)
                    diagnostics.Add(normalizedPath + " の参照先一覧を確認できません: " + ex.Message);
                return null;
            }
        }

        bool hasParameters = false;
        bool hasPerformance = false;
        for (int i = 0; i < requiredKeys.Length; i++)
        {
            string key = requiredKeys[i];
            int referenceIndex = requiredKeysPresent.IndexOf(key);
            BveResolvedReference reference = referenceIndex >= 0 &&
                referenceIndex < resolved.Count ? resolved[referenceIndex] : null;
            bool exists = referenceIndex >= 0 && reference != null &&
                reference.Exists && !string.IsNullOrWhiteSpace(reference.ResolvedPath);
            if (key == "Parameters") hasParameters = exists;
            else hasPerformance = exists;

            if (!exists && diagnostics != null)
                diagnostics.Add(normalizedPath + ": 必須項目 " +
                    key + " の参照先を確認できません。");
        }

        string directory = GetDirectory(normalizedPath);
        string display = directory.Length == 0
            ? normalizedPath
            : directory + " / " + GetFileName(normalizedPath);

        return new BveVehicleCatalogEntry
        {
            RelativePath = normalizedPath,
            DisplayName = display,
            HasPerformanceCurve = hasPerformance,
            HasParameters = hasParameters
        };
    }

    /// <summary>
    /// BVE Vehicle 2.00 declares its own character encoding in the first-line
    /// header. The previous implementation guessed Windows-31J for every
    /// vehicle file, which mis-decoded valid UTF-8/other declared encodings.
    /// A BOM takes precedence; otherwise the header's encoding is authoritative.
    /// </summary>
    private static string DecodeVehicleText(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        // BOM-marked files are decoded by the shared BOM-aware decoder.
        bool hasBom = (bytes.Length >= 3 &&
            bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ||
            (bytes.Length >= 2 &&
            ((bytes[0] == 0xFF && bytes[1] == 0xFE) ||
             (bytes[0] == 0xFE && bytes[1] == 0xFF)));
        if (hasBom)
            return BveTextEncodingDecoder.DecodeAuto(bytes, "utf-8");
        if (BveTextEncodingDecoder.IsLikelyUtf16(bytes))
            return BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");

        int lineEnd = 0;
        while (lineEnd < bytes.Length && bytes[lineEnd] != 0x0A &&
            bytes[lineEnd] != 0x0D)
            lineEnd++;

        string headerLine = Encoding.ASCII.GetString(bytes, 0, lineEnd).Trim();
        int colon = headerLine.IndexOf(':');
        string encodingName = colon < 0
            ? "utf-8"
            : headerLine.Substring(colon + 1).Trim();

        if (encodingName.Length == 0)
            throw new FormatException("Vehicle.txt の文字コード指定が空です。");

        return BveTextEncodingDecoder.Decode(bytes, encodingName);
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

    private static string GetFileName(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? path : path.Substring(slash + 1);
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
                string decoded = DecodeVehicleText(bytes);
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

    private static string GetDirectory(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }
}
