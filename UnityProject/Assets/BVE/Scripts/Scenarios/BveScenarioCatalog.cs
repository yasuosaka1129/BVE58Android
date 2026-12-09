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

/// <summary>Selective access for a fast home-screen Scenario scan.</summary>
public interface IBveScenarioSelectiveTree : IBveScenarioTree
{
    IEnumerable<string> EnumerateRootTextFiles();
    bool FileExists(string relativePath);
}

/// <summary>Optional file-size metadata used to reject pathological text files before allocation.</summary>
public interface IBveScenarioFileSizeProvider
{
    bool TryGetFileSize(string relativePath, out long sizeBytes);
}

/// <summary>Optional live progress details supplied by a tree enumerator.</summary>
public interface IBveScenarioTreeProgress
{
    int CurrentDirectoryProgressPercent { get; }
    string CurrentDirectoryPath { get; }
}

/// <summary>
/// Read-only catalog builder. It never extracts, deletes, or modifies route files.
/// </summary>
public static class BveScenarioCatalog
{
    public static List<BveScenarioInfo> Scan(IBveScenarioTree tree)
    {
        return Scan(tree, null);
    }

    /// <summary>
    /// Scans the selected tree and reports unreadable non-scenario files
    /// separately, so unrelated Route/Vehicle text files do not appear as
    /// broken scenario cards.
    /// </summary>
    public static List<BveScenarioInfo> Scan(
        IBveScenarioTree tree, IList<string> scanDiagnostics)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));

        var scenarios = new List<BveScenarioInfo>();
        var allPaths = new List<string>();
        var availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int textFileCount = 0;
        int scenarioHeaderCount = 0;
        var headerMissSamples = new List<string>();

        var selectiveTree = tree as IBveScenarioSelectiveTree;
        IEnumerable<string> initialPaths = selectiveTree == null
            ? tree.EnumerateFilesRecursively() : selectiveTree.EnumerateRootTextFiles();
        foreach (string path in initialPaths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            allPaths.Add(path);
            string normalized;
            if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                availablePaths.Add(normalized);
        }

        foreach (string relativePath in allPaths)
        {
            // Scenario definitions are supported only in the selected
            // Scenarios root. Nested Route/Vehicle folders are indexed for
            // reference resolution, but their TXT contents are not opened here.
            if (!IsRootScenarioCandidate(relativePath))
                continue;

            textFileCount++;
            byte[] bytes;
            try
            {
                bytes = tree.ReadAllBytes(relativePath);
            }
            catch (Exception ex)
            {
                if (scanDiagnostics != null)
                    scanDiagnostics.Add(relativePath +
                        ": ファイルを読み込めません: " + ex.Message);
                continue;
            }

            if (bytes == null)
            {
                if (scanDiagnostics != null)
                    scanDiagnostics.Add(relativePath +
                        ": ファイルの読み込み結果が null です。");
                continue;
            }

            string text;
            try
            {
                // BVE Scenario files are commonly saved as Windows-31J/Shift-JIS
                // without an encoding declaration. Detect BOMs, prefer strict
                // UTF-8, then fall back to Windows-31J instead of assuming UTF-8.
                text = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
            }
            catch (Exception ex)
            {
                if (scanDiagnostics != null)
                    scanDiagnostics.Add(relativePath +
                        ": 文字コードを判定・変換できません: " + ex.Message);
                continue;
            }

            // Ignore ordinary text files that are not BVE scenario files.
            string firstNonEmpty = FindFirstNonEmptyLine(text);
            if (!BveScenarioParser.IsScenarioHeaderLine(firstNonEmpty))
            {
                AddHeaderMissSample(headerMissSamples, relativePath, firstNonEmpty);
                continue;
            }

            scenarioHeaderCount++;
            BveScenarioInfo info = BveScenarioParser.Parse(relativePath, text);

            info.ResolvedRoutes =
                ResolveReferences(tree, relativePath, info.Routes, availablePaths);
            info.ResolvedVehicles =
                ResolveReferences(tree, relativePath, info.Vehicles, availablePaths);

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
                    ResolveReferences(tree, relativePath, imageReference, availablePaths);
                AddReferenceDiagnostics(info, imageResults, "Image");
                if (imageResults.Count > 0 && imageResults[0].Exists)
                    info.ResolvedImagePath = imageResults[0].ResolvedPath;
            }

            scenarios.Add(info);
        }

        string summary = "Scenarios スキャン結果: ファイル " + allPaths.Count +
            " 件 / 直下 .txt " + textFileCount + " 件 / BveTs Scenario ヘッダー " +
            scenarioHeaderCount + " 件 / 登録 " + scenarios.Count + " 件。";
        if (scanDiagnostics != null)
        {
            scanDiagnostics.Insert(0, summary);
            for (int i = 0; i < headerMissSamples.Count; i++)
                scanDiagnostics.Insert(i + 1, headerMissSamples[i]);
        }
        UnityEngine.Debug.Log("[BVE Scenario Catalog] " + summary);

        return scenarios;
    }

    /// <summary>
    /// Incremental catalog scan for a Unity coroutine. Each enumerated document
    /// and each inspected text file yields control so the UI can repaint.
    /// Android SAF access remains on Unity's main thread.
    /// </summary>
    public static System.Collections.IEnumerator ScanIncrementally(
        IBveScenarioTree tree,
        List<BveScenarioInfo> scenarios,
        IList<string> scanDiagnostics,
        Action<string, int, int> reportProgress)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        if (scenarios == null) throw new ArgumentNullException(nameof(scenarios));
        scenarios.Clear();

        var allPaths = new List<string>();
        var availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int discovered = 0;
        reportProgress?.Invoke("ファイル一覧を取得中", 0, -1);

        var selectiveTree = tree as IBveScenarioSelectiveTree;
        IEnumerable<string> initialPaths = selectiveTree == null
            ? tree.EnumerateFilesRecursively() : selectiveTree.EnumerateRootTextFiles();
        foreach (string path in initialPaths)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                allPaths.Add(path);
                string normalized;
                if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                    availablePaths.Add(normalized);
            }
            discovered++;
            reportProgress?.Invoke("Scenario直下のTXTを確認中", discovered, -1);
            yield return null;
        }

        var textPaths = new List<string>();
        for (int i = 0; i < allPaths.Count; i++)
            if (IsRootScenarioCandidate(allPaths[i]))
                textPaths.Add(allPaths[i]);

        int scenarioHeaderCount = 0;
        int readableTextCount = 0;
        int emptyTextCount = 0;
        var headerMissSamples = new List<string>();
        for (int i = 0; i < textPaths.Count; i++)
        {
            string relativePath = textPaths[i];
            reportProgress?.Invoke("シナリオ情報を確認中", i, textPaths.Count);
            // Scenario definitions are small metadata files. Avoid allocating
            // very large/unexpected TXT files on Android, where a single byte[]
            // plus decoded string can exhaust the app's memory.
            var sizeProvider = tree as IBveScenarioFileSizeProvider;
            long declaredSize;
            if (sizeProvider != null &&
                sizeProvider.TryGetFileSize(relativePath, out declaredSize) &&
                declaredSize > 8L * 1024L * 1024L)
            {
                scanDiagnostics?.Add(relativePath + ": Scenario候補TXTが大きすぎるため読み込みを省略しました (" +
                    declaredSize + " bytes / 上限 8 MB)。");
                reportProgress?.Invoke("シナリオ情報を確認中", i + 1, textPaths.Count);
                yield return null;
                continue;
            }

            byte[] bytes = null;
            try
            {
                bytes = tree.ReadAllBytes(relativePath);
            }
            catch (Exception ex)
            {
                scanDiagnostics?.Add(relativePath + ": ファイルを読み込めません: " + ex.Message);
            }

            if (bytes == null || bytes.Length == 0)
            {
                emptyTextCount++;
                scanDiagnostics?.Add(relativePath +
                    (bytes == null ? ": 読み込み結果が null です。" : ": ファイルが空です。"));
            }
            else
            {
                readableTextCount++;
                try
                {
                    string text = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
                    string firstNonEmpty = FindFirstNonEmptyLine(text);
                    if (BveScenarioParser.IsScenarioHeaderLine(firstNonEmpty))
                    {
                        scenarioHeaderCount++;
                        BveScenarioInfo info = BveScenarioParser.Parse(relativePath, text);
                        info.ResolvedRoutes = ResolveReferences(tree, relativePath, info.Routes, availablePaths);
                        info.ResolvedVehicles = ResolveReferences(tree, relativePath, info.Vehicles, availablePaths);
                        AddReferenceDiagnostics(info, info.ResolvedRoutes, "Route");
                        AddReferenceDiagnostics(info, info.ResolvedVehicles, "Vehicle");

                        if (!string.IsNullOrWhiteSpace(info.ImagePath))
                        {
                            var imageReference = new List<BveScenarioReference>
                            {
                                new BveScenarioReference { Path = info.ImagePath, Weight = 1f }
                            };
                            List<BveResolvedReference> imageResults =
                                ResolveReferences(tree, relativePath, imageReference, availablePaths);
                            AddReferenceDiagnostics(info, imageResults, "Image");
                            if (imageResults.Count > 0 && imageResults[0].Exists)
                                info.ResolvedImagePath = imageResults[0].ResolvedPath;
                        }
                        scenarios.Add(info);
                    }
                    else
                    {
                        AddHeaderMissSample(headerMissSamples, relativePath, firstNonEmpty);
                    }
                }
                catch (Exception ex)
                {
                    scanDiagnostics?.Add(relativePath +
                        ": シナリオ情報を解析できません: " + ex.Message);
                }
            }
            reportProgress?.Invoke("シナリオ情報を確認中", i + 1, textPaths.Count);
            yield return null;
        }

        string summary = "Scenarios スキャン結果: ファイル " + allPaths.Count +
            " 件 / 直下 .txt " + textPaths.Count + " 件 / 読取成功 " +
            readableTextCount + " 件 / 空ファイル " + emptyTextCount +
            " 件 / BveTs Scenario ヘッダー " + scenarioHeaderCount +
            " 件 / 登録 " + scenarios.Count + " 件。";
        scanDiagnostics?.Insert(0, summary);
        if (scanDiagnostics != null)
        {
            for (int i = 0; i < headerMissSamples.Count; i++)
                scanDiagnostics.Insert(i + 1, headerMissSamples[i]);
        }
        UnityEngine.Debug.Log("[BVE Scenario Catalog] " + summary);
        reportProgress?.Invoke("シナリオ一覧を作成中", 1, 1);
    }

    private static List<BveResolvedReference> ResolveReferences(
        IBveScenarioTree tree, string scenarioPath,
        IList<BveScenarioReference> references, ISet<string> availablePaths)
    {
        var selectiveTree = tree as IBveScenarioSelectiveTree;
        return selectiveTree == null
            ? BveScenarioReferenceResolver.Resolve(scenarioPath, references, availablePaths)
            : BveScenarioReferenceResolver.Resolve(scenarioPath, references, selectiveTree);
    }

    private static bool IsRootScenarioCandidate(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            !relativePath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            return false;
        // Paths are normalized to '/' by the tree adapters, but also reject
        // backslashes so test adapters cannot accidentally scan nested files.
        return relativePath.IndexOf('/') < 0 &&
            relativePath.IndexOf("\\\\", StringComparison.Ordinal) < 0;
    }

    private static void AddHeaderMissSample(List<string> samples,
        string path, string firstLine)
    {
        if (samples == null || samples.Count >= 5) return;
        string visible = string.IsNullOrEmpty(firstLine)
            ? "(空行またはデコード結果なし)"
            : firstLine.Replace("\t", "[TAB]").Replace("\0", "[NUL]");
        if (visible.Length > 100) visible = visible.Substring(0, 100) + "...";
        samples.Add("ヘッダー未認識サンプル: " + path + " / 先頭行=[" + visible + "]");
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
