using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Result of reading and tokenizing the route selected by a launch plan.
/// A successful result means text statements were extracted, not that the
/// route is fully supported or renderable.
/// </summary>
public sealed class BveRouteLoadResult
{
    public BveRouteDocument Document;
    public BveRouteTimeline Timeline;
    public BveRouteRailIndex RailIndex;
    public string Error;

    public bool Success
    {
        get { return Document != null && string.IsNullOrEmpty(Error); }
    }
}

/// <summary>
/// Connects the scenario launch plan to the route text parser through the
/// platform-neutral Scenarios tree interface. No Unity APIs are required.
/// Include targets are resolved case-insensitively, matching Windows
/// authoring semantics of BVE route packs.
/// </summary>
public static class BveRouteLoader
{
    private const int MaximumMapFileBytes = 64 * 1024 * 1024;
    private const int MaximumIncludedFiles = 256;
    private const int MaximumIncludeDepth = 16;
    private const long MaximumTotalMapBytes = 128L * 1024L * 1024L;

    public static BveRouteLoadResult Load(BveScenarioLaunchPlan plan, IBveScenarioTree tree)
    {
        var result = new BveRouteLoadResult();

        if (plan == null || string.IsNullOrWhiteSpace(plan.RoutePath))
        {
            result.Error = "読み込む Route が指定されていません。";
            return result;
        }

        if (tree == null)
        {
            result.Error = "Scenarios フォルダーへの読み込み元がありません。";
            return result;
        }

        try
        {
            string rootPath;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                plan.RoutePath, out rootPath))
            {
                result.Error = "Route の相対パスが不正です。";
                return result;
            }

            var includeContext = new IncludeContext();
            string actualRootPath;
            byte[] bytes = ReadMapBytesWithCaseFallback(
                tree, rootPath, includeContext, out actualRootPath);
            rootPath = actualRootPath;
            if (bytes == null)
            {
                result.Error = "Route ファイルの読み込み結果が null です。";
                return result;
            }

            includeContext.ActivePaths.Add(rootPath);
            includeContext.TotalBytes = bytes.Length;
            BveRouteDocument rootDocument =
                BveRouteTextParser.ParseBytes(
                    rootPath, bytes, includeContext.Variables);
            result.Document = ExpandIncludes(
                rootDocument, tree, includeContext, 0);
            if (result.Document == null)
            {
                result.Error = "Route の解析結果がありません。";
                return result;
            }

            result.Timeline = BveRouteTimelineBuilder.Build(result.Document);
            result.RailIndex = BveRouteRailIndexBuilder.Build(result.Timeline);
            if (result.Document.Diagnostics.Count > 0 &&
                result.Document.Commands.Count == 0)
            {
                result.Error = "Route のコマンドを解析できませんでした。";
            }
            else if (includeContext.IncludeFailures.Count > 0 &&
                !HasGeometryOrStructureCommands(result.Document))
            {
                // A wrapper map whose Include target cannot be read has
                // no track geometry at all. Report that as the start
                // failure reason instead of letting the launch fail later
                // with unrelated unsupported-command warnings. Missing
                // optional includes on an otherwise complete route stay
                // warnings, matching real route packs.
                result.Error = "Include先を読み込めないため路線を生成できません: " +
                    includeContext.IncludeFailures[0];
            }
        }
        catch (Exception ex)
        {
            result.Error = "Route ファイルを読み込めません: " + ex.Message;
        }

        return result;
    }

    private sealed class IncludeContext
    {
        public readonly HashSet<string> ActivePaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // BVE include is textual: variables defined by a wrapper map
        // ($a, $car, ...) are visible inside included files, and variables
        // defined by an included file are visible to later includes.
        public readonly Dictionary<string, string> Variables =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public int IncludedFileCount;
        public long TotalBytes;
        public readonly List<string> IncludeFailures = new List<string>();
        // Lazily built case-insensitive path index, used only when an
        // exact-case read fails. BVE route packs are authored on Windows
        // and routinely reference files with different letter casing
        // (for example Include'...-finej.txt' for ...-Finej.txt; 294 of
        // 1995 includes in the Hankyu pack differ only by case).
        public Dictionary<string, string> CaseInsensitivePaths;
        public bool CaseInsensitiveIndexBuilt;
    }

    private static BveRouteDocument ExpandIncludes(
        BveRouteDocument document,
        IBveScenarioTree tree,
        IncludeContext context,
        int depth)
    {
        if (document == null) return null;
        if (document.Commands == null) document.Commands = new List<BveRouteCommand>();
        if (document.Diagnostics == null) document.Diagnostics = new List<string>();

        var expanded = new List<BveRouteCommand>(document.Commands.Count);
        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            string includePath;
            string includeDiagnostic = string.Empty;
            if (command == null || !TryParseInclude(
                command.RawStatement, out includePath, out includeDiagnostic))
            {
                if (!string.IsNullOrEmpty(includeDiagnostic))
                    document.Diagnostics.Add(FormatIncludeSource(command) +
                        " " + includeDiagnostic);
                if (command != null) expanded.Add(command);
                continue;
            }
            if (!string.IsNullOrEmpty(includeDiagnostic))
            {
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " " + includeDiagnostic);
                continue;
            }

            if (depth >= MaximumIncludeDepth)
            {
                string depthFailure = FormatIncludeSource(command) +
                    " include の階層が上限（" + MaximumIncludeDepth + "）を超えました。";
                document.Diagnostics.Add(depthFailure);
                context.IncludeFailures.Add(depthFailure);
                continue;
            }
            if (context.IncludedFileCount >= MaximumIncludedFiles)
            {
                string countFailure = FormatIncludeSource(command) +
                    " include ファイル数が上限（" + MaximumIncludedFiles + "）を超えました。";
                document.Diagnostics.Add(countFailure);
                context.IncludeFailures.Add(countFailure);
                continue;
            }

            string normalizedReference;
            if (!BveScenarioReferenceResolver.TryNormalizeReference(
                includePath, out normalizedReference))
            {
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " include のパスが不正、または絶対パスです: " + includePath);
                continue;
            }

            string sourcePath;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                command.SourcePath, out sourcePath))
                sourcePath = document.SourcePath ?? string.Empty;
            int slash = sourcePath.LastIndexOf('/');
            string directory = slash < 0 ? string.Empty :
                sourcePath.Substring(0, slash);
            string combined = directory.Length == 0
                ? normalizedReference
                : directory + "/" + normalizedReference;
            string resolvedPath;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                combined, out resolvedPath))
            {
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " include の参照先が Scenarios フォルダー外です: " + includePath);
                continue;
            }

            if (context.ActivePaths.Contains(resolvedPath))
            {
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " include が循環しています: " + resolvedPath);
                continue;
            }

            string actualPath = resolvedPath;
            try
            {
                byte[] includedBytes = ReadMapBytesWithCaseFallback(
                    tree, resolvedPath, context, out actualPath);
                if (includedBytes == null)
                    throw new InvalidOperationException("読み込み結果が null です。");
                if (context.TotalBytes + includedBytes.Length > MaximumTotalMapBytes)
                    throw new InvalidOperationException(
                        "include を含むMapファイルの合計サイズが128 MBを超えます。");

                context.TotalBytes += includedBytes.Length;
                context.IncludedFileCount++;
                context.ActivePaths.Add(actualPath);
                BveRouteDocument includedDocument =
                    BveRouteTextParser.ParseBytes(
                        actualPath, includedBytes, context.Variables);
                if (includedDocument == null ||
                    includedDocument.Diagnostics.Exists(
                        diagnostic => diagnostic.Contains("ヘッダーが見つかりません")))
                {
                    string failure = FormatIncludeSource(command) +
                        " include 先が有効な BveTs Map ファイルではありません: " +
                        actualPath;
                    document.Diagnostics.Add(failure);
                    context.IncludeFailures.Add(failure);
                }
                else
                {
                    BveRouteDocument expandedInclude = ExpandIncludes(
                        includedDocument, tree, context, depth + 1);
                    if (expandedInclude != null)
                    {
                        // Included commands retain their own SourcePath and
                        // line numbers so later object diagnostics identify the
                        // actual split map file, not only the root map.
                        expanded.AddRange(expandedInclude.Commands);
                        document.Diagnostics.AddRange(expandedInclude.Diagnostics);
                    }
                }
                context.ActivePaths.Remove(actualPath);
            }
            catch (Exception ex)
            {
                context.ActivePaths.Remove(actualPath);
                string failure = FormatIncludeSource(command) +
                    " include ファイルを読み込めません: " + resolvedPath +
                    " (" + ex.Message + ")";
                document.Diagnostics.Add(failure);
                context.IncludeFailures.Add(failure);
            }
        }

        document.Commands = expanded;
        return document;
    }

    private static bool HasGeometryOrStructureCommands(
        BveRouteDocument document)
    {
        if (document == null || document.Commands == null) return false;
        for (int i = 0; i < document.Commands.Count; i++)
        {
            string name = document.Commands[i] == null
                ? null : document.Commands[i].CommandName;
            if (string.IsNullOrEmpty(name)) continue;
            if (name.StartsWith("Curve", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Gradient", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Rail", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Track[", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Structure", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Repeater[", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    // Reads a map file, retrying with the actual on-disk casing when the
    // referenced casing does not match. The case-insensitive index is
    // built at most once per route load and only after an exact read
    // fails, so the common path costs nothing. Selective trees (the
    // Android SAF adapter) already resolve paths case-insensitively per
    // directory, so enumerating the whole tree there would only add a
    // potentially very slow scan; for them a failed read is final.
    private static byte[] ReadMapBytesWithCaseFallback(
        IBveScenarioTree tree, string path, IncludeContext context,
        out string actualPath)
    {
        actualPath = path;
        try
        {
            return ReadMapBytes(tree, path);
        }
        catch (Exception)
        {
            if (tree is IBveScenarioSelectiveTree)
                throw;
            string actual = FindCaseInsensitivePath(tree, path, context);
            if (string.IsNullOrEmpty(actual) ||
                string.Equals(actual, path, StringComparison.Ordinal))
                throw;
            actualPath = actual;
            return ReadMapBytes(tree, actual);
        }
    }

    private static string FindCaseInsensitivePath(
        IBveScenarioTree tree, string path, IncludeContext context)
    {
        if (!context.CaseInsensitiveIndexBuilt)
        {
            context.CaseInsensitiveIndexBuilt = true;
            context.CaseInsensitivePaths =
                new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string candidate in tree.EnumerateFilesRecursively())
                {
                    if (string.IsNullOrWhiteSpace(candidate)) continue;
                    string normalized;
                    if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                            candidate, out normalized))
                        continue;
                    if (!context.CaseInsensitivePaths.ContainsKey(normalized))
                        context.CaseInsensitivePaths[normalized] = normalized;
                }
            }
            catch (Exception)
            {
                // Enumeration is only a fallback; keep the original
                // read failure as the reported error.
                context.CaseInsensitivePaths.Clear();
            }
        }
        string actual;
        return context.CaseInsensitivePaths.TryGetValue(path, out actual)
            ? actual : null;
    }

    private static byte[] ReadMapBytes(IBveScenarioTree tree, string path)
    {
        IBveScenarioFileSizeProvider sizeProvider = tree as IBveScenarioFileSizeProvider;
        long size;
        if (sizeProvider != null && sizeProvider.TryGetFileSize(path, out size) &&
            (size <= 0 || size > MaximumMapFileBytes))
            throw new InvalidOperationException(
                "Mapファイルのサイズが対応範囲外です（1 byte～64 MB）: " + path);

        byte[] bytes = tree.ReadAllBytes(path);
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumMapFileBytes)
            throw new InvalidOperationException(
                "Mapファイルのサイズが対応範囲外です（1 byte～64 MB）: " + path);
        return bytes;
    }

    private static bool TryParseInclude(
        string statement, out string path, out string diagnostic)
    {
        path = string.Empty;
        diagnostic = string.Empty;
        if (string.IsNullOrWhiteSpace(statement)) return false;

        string value = statement.Trim();
        if (value.StartsWith(".", StringComparison.Ordinal))
            value = value.Substring(1).TrimStart();
        if (!value.StartsWith("include", StringComparison.OrdinalIgnoreCase))
            return false;
        if (value.Length <= 7 ||
            !(char.IsWhiteSpace(value[7]) || value[7] == '\'' ||
              value[7] == '"' || value[7] == '('))
            return false;

        // Standard BVE syntax is "include 'file.map'". Some legacy
        // route packs omit the separating whitespace or wrap the path in
        // parentheses; accept those spellings without weakening path checks.
        value = value.Substring(7).Trim();
        if (value.StartsWith("(", StringComparison.Ordinal))
        {
            value = value.Substring(1).Trim();
            if (value.EndsWith(")", StringComparison.Ordinal))
                value = value.Substring(0, value.Length - 1).TrimEnd();
        }
        if (value.Length < 2 || (value[0] != '\'' && value[0] != '"'))
        {
            diagnostic = "include のファイルパスは引用符で囲んでください。";
            return true;
        }

        char quote = value[0];
        var parsed = new StringBuilder();
        int index = 1;
        bool closed = false;
        while (index < value.Length)
        {
            char current = value[index++];
            if (current == quote)
            {
                if (index < value.Length && value[index] == quote)
                {
                    parsed.Append(quote);
                    index++;
                    continue;
                }
                closed = true;
                break;
            }
            parsed.Append(current);
        }
        if (!closed || value.Substring(index).Trim().Length != 0)
        {
            diagnostic = "include の引用符が閉じていないか、後ろに余分な文字があります。";
            return true;
        }
        path = parsed.ToString().Trim();
        if (path.Length == 0)
            diagnostic = "include のファイルパスが空です。";
        return true;
    }

    private static string FormatIncludeSource(BveRouteCommand command)
    {
        if (command == null) return "[include]";
        return "[" + (command.SourcePath ?? "Route") + ":" +
            command.LineNumber + "]";
    }
}
