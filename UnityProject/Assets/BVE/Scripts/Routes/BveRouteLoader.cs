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

            byte[] bytes = ReadMapBytes(tree, rootPath);
            if (bytes == null)
            {
                result.Error = "Route ファイルの読み込み結果が null です。";
                return result;
            }

            var includeContext = new IncludeContext();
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
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " include の階層が上限（" + MaximumIncludeDepth + "）を超えました。");
                continue;
            }
            if (context.IncludedFileCount >= MaximumIncludedFiles)
            {
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " include ファイル数が上限（" + MaximumIncludedFiles + "）を超えました。");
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

            try
            {
                byte[] includedBytes = ReadMapBytes(tree, resolvedPath);
                if (includedBytes == null)
                    throw new InvalidOperationException("読み込み結果が null です。");
                if (context.TotalBytes + includedBytes.Length > MaximumTotalMapBytes)
                    throw new InvalidOperationException(
                        "include を含むMapファイルの合計サイズが128 MBを超えます。");

                context.TotalBytes += includedBytes.Length;
                context.IncludedFileCount++;
                context.ActivePaths.Add(resolvedPath);
                BveRouteDocument includedDocument =
                    BveRouteTextParser.ParseBytes(
                        resolvedPath, includedBytes, context.Variables);
                if (includedDocument == null ||
                    includedDocument.Diagnostics.Exists(
                        diagnostic => diagnostic.Contains("ヘッダーが見つかりません")))
                {
                    document.Diagnostics.Add(FormatIncludeSource(command) +
                        " include 先が有効な BveTs Map ファイルではありません: " +
                        resolvedPath);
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
                context.ActivePaths.Remove(resolvedPath);
            }
            catch (Exception ex)
            {
                context.ActivePaths.Remove(resolvedPath);
                document.Diagnostics.Add(FormatIncludeSource(command) +
                    " include ファイルを読み込めません: " + resolvedPath +
                    " (" + ex.Message + ")");
            }
        }

        document.Commands = expanded;
        return document;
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
