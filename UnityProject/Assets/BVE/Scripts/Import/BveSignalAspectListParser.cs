using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// One named signal aspect from a BveTs Signal Aspects List 2.00 file.
/// StructureKeys are kept in file order because their positions are the
/// signal indexes referenced by Section.Begin.
/// </summary>
[Serializable]
public sealed class BveSignalAspectEntry
{
    public string Key;
    public int Index;
    public List<string> StructureKeys = new List<string>();
    public List<string> GlareStructureKeys = new List<string>();
    public string SourcePath;
    public int LineNumber;
}

/// <summary>A parsed BVE signal-aspect list.</summary>
[Serializable]
public sealed class BveSignalAspectListDocument
{
    public string Header;
    public string SourcePath;
    public List<BveSignalAspectEntry> Aspects = new List<BveSignalAspectEntry>();
    public Dictionary<string, BveSignalAspectEntry> ByKey =
        new Dictionary<string, BveSignalAspectEntry>(StringComparer.OrdinalIgnoreCase);
    public List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Parses BVE 5.8 signal aspect list files. Blank first columns are glare
/// rows for the preceding aspect; ordinary structure columns preserve their
/// exact zero-based signal-index order, including empty placeholders.
/// </summary>
public static class BveSignalAspectListParser
{
    private const string HeaderPrefix = "BveTs Signal Aspects List 2.00";

    public static BveSignalAspectListDocument Parse(string sourcePath, string text)
    {
        var result = new BveSignalAspectListDocument
        {
            SourcePath = sourcePath ?? string.Empty
        };
        if (string.IsNullOrWhiteSpace(text))
        {
            result.Diagnostics.Add("Signal Aspects List が空です: " + result.SourcePath);
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerFound = false;
        BveSignalAspectEntry previousAspect = null;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;

            if (!headerFound)
            {
                if (!line.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " BveTs Signal Aspects List 2.00 ヘッダーがありません。");
                    return result;
                }
                result.Header = line;
                headerFound = true;
                continue;
            }

            List<string> fields;
            string csvDiagnostic;
            if (!TrySplitCsv(line, out fields, out csvDiagnostic) || fields.Count < 1)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 信号現示リストのCSVを解析できません。" +
                    (string.IsNullOrEmpty(csvDiagnostic) ? string.Empty : " " + csvDiagnostic));
                continue;
            }

            string key = fields[0].Trim();
            if (key.Length == 0)
            {
                if (previousAspect == null)
                {
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " グレア光の行に対応する信号現示がありません。");
                    continue;
                }
                AppendStructureKeys(fields, previousAspect.GlareStructureKeys);
                continue;
            }

            if (key.Length > 256)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 信号現示名が長すぎます。");
                previousAspect = null;
                continue;
            }
            if (result.ByKey.ContainsKey(key))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 信号現示名が重複しています: " + key);
                previousAspect = null;
                continue;
            }

            var aspect = new BveSignalAspectEntry
            {
                Key = key,
                Index = result.Aspects.Count,
                SourcePath = result.SourcePath,
                LineNumber = i + 1
            };
            AppendStructureKeys(fields, aspect.StructureKeys);
            result.Aspects.Add(aspect);
            result.ByKey.Add(key, aspect);
            previousAspect = aspect;
        }

        if (!headerFound)
            result.Diagnostics.Add("BveTs Signal Aspects List 2.00 ヘッダーが見つかりません: " +
                result.SourcePath);
        if (result.Aspects.Count == 0)
            result.Diagnostics.Add("有効な信号現示がありません: " + result.SourcePath);
        return result;
    }

    private static void AppendStructureKeys(List<string> fields, List<string> destination)
    {
        for (int i = 1; i < fields.Count; i++)
            destination.Add(fields[i].Trim());
    }

    private static string StripComment(string line)
    {
        if (line == null) return string.Empty;
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < line.Length && line[i + 1] == c)
                {
                    i++;
                    continue;
                }
                if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
            }
            else if (c == '#' && quote == '\0')
                return line.Substring(0, i);
        }
        return line;
    }

    private static bool TrySplitCsv(
        string line, out List<string> fields, out string diagnostic)
    {
        fields = new List<string>();
        diagnostic = string.Empty;
        var current = new StringBuilder();
        char quote = '\0';

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' || c == '\'')
            {
                if (quote == c && i + 1 < line.Length && line[i + 1] == c)
                {
                    current.Append(c);
                    i++;
                }
                else if (quote == '\0') quote = c;
                else if (quote == c) quote = '\0';
                else current.Append(c);
            }
            else if (c == ',' && quote == '\0')
            {
                fields.Add(current.ToString().Trim());
                current.Length = 0;
            }
            else current.Append(c);
        }

        if (quote != '\0')
        {
            diagnostic = "引用符が閉じていません。";
            return false;
        }
        fields.Add(current.ToString().Trim());
        return true;
    }

    private static string Source(string path, int line)
    {
        return "[" + (path ?? string.Empty) + ":" + line + "]";
    }
}

/// <summary>One Signal.Load reference found in a route document.</summary>
[Serializable]
public sealed class BveSignalAspectListReference
{
    public string ListPath;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>Signal.Load references and parsed lists for one route.</summary>
[Serializable]
public sealed class BveSignalAspectLoadResult
{
    public List<BveSignalAspectListReference> References =
        new List<BveSignalAspectListReference>();
    public List<BveSignalAspectListDocument> Lists =
        new List<BveSignalAspectListDocument>();
    public List<string> Diagnostics = new List<string>();
    public int AspectCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Lists.Count; i++)
                if (Lists[i] != null && Lists[i].Aspects != null)
                    count += Lists[i].Aspects.Count;
            return count;
        }
    }
}

/// <summary>
/// Finds Signal.Load declarations and loads their list files from the selected
/// Scenarios tree. It uses selective FileExists when available, avoiding a
/// second recursive scan of large Android folders.
/// </summary>
public static class BveSignalAspectListLoader
{
    public static BveSignalAspectLoadResult Load(
        BveRouteDocument route, IBveScenarioTree tree)
    {
        var result = new BveSignalAspectLoadResult();
        if (route == null || route.Commands == null)
        {
            result.Diagnostics.Add("Signal.Load を検索する路線ドキュメントがありません。");
            return result;
        }
        if (tree == null)
        {
            result.Diagnostics.Add("Signal.Load の参照先を読む Scenarios フォルダーがありません。");
            return result;
        }

        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            if (command == null ||
                !string.Equals(command.CommandName, "Signal.Load",
                    StringComparison.OrdinalIgnoreCase))
                continue;

            if (!command.HasParentheses || command.Arguments == null ||
                command.Arguments.Count != 1)
            {
                result.Diagnostics.Add(Source(command) +
                    " Signal.Load はファイルパス1個が必要です。");
                continue;
            }

            string normalizedReference;
            if (!BveScenarioReferenceResolver.TryNormalizeReference(
                command.Arguments[0], out normalizedReference))
            {
                result.Diagnostics.Add(Source(command) +
                    " Signal.Load のファイルパスが不正です: " + command.Arguments[0]);
                continue;
            }

            string sourcePath = string.IsNullOrEmpty(command.SourcePath)
                ? route.SourcePath : command.SourcePath;
            var reference = new BveSignalAspectListReference
            {
                ListPath = normalizedReference,
                SourcePath = sourcePath ?? string.Empty,
                LineNumber = command.LineNumber
            };
            result.References.Add(reference);

            string resolvedPath;
            string diagnostic;
            if (!TryResolvePath(tree, sourcePath, normalizedReference,
                out resolvedPath, out diagnostic))
            {
                result.Diagnostics.Add(Source(command) + " " + diagnostic);
                continue;
            }

            try
            {
                byte[] bytes = tree.ReadAllBytes(resolvedPath);
                if (bytes == null)
                    throw new InvalidOperationException("ファイルの読み込み結果が null です。");
                string listText = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
                BveSignalAspectListDocument list =
                    BveSignalAspectListParser.Parse(resolvedPath, listText);
                result.Lists.Add(list);
                result.Diagnostics.AddRange(list.Diagnostics);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(Source(command) +
                    " Signal Aspects List を読み込めません: " + resolvedPath +
                    " (" + ex.Message + ")");
            }
        }
        return result;
    }

    private static bool TryResolvePath(
        IBveScenarioTree tree, string sourcePath, string reference,
        out string resolvedPath, out string diagnostic)
    {
        resolvedPath = string.Empty;
        diagnostic = string.Empty;
        string normalizedSource;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            sourcePath, out normalizedSource))
        {
            diagnostic = "Signal.Load の参照元Mapパスが不正です。";
            return false;
        }

        int slash = normalizedSource.LastIndexOf('/');
        string directory = slash < 0 ? string.Empty :
            normalizedSource.Substring(0, slash);
        string localCandidate = directory.Length == 0
            ? reference : directory + "/" + reference;
        string safeLocal;
        bool localSafe = BveScenarioReferenceResolver.TryNormalizeTreePath(
            localCandidate, out safeLocal);
        string safeRoot;
        bool rootSafe = BveScenarioReferenceResolver.TryNormalizeTreePath(
            reference, out safeRoot);

        IBveScenarioSelectiveTree selective = tree as IBveScenarioSelectiveTree;
        if (selective != null)
        {
            if (localSafe && selective.FileExists(safeLocal))
            {
                resolvedPath = safeLocal;
                return true;
            }
            if (rootSafe && selective.FileExists(safeRoot))
            {
                resolvedPath = safeRoot;
                return true;
            }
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
            }
            catch (Exception ex)
            {
                diagnostic = "Scenarios のファイル一覧を取得できません: " + ex.Message;
                return false;
            }
            if (localSafe && available.Contains(safeLocal))
            {
                resolvedPath = safeLocal;
                return true;
            }
            if (rootSafe && available.Contains(safeRoot))
            {
                resolvedPath = safeRoot;
                return true;
            }
        }

        diagnostic = "Signal Aspects List が見つかりません: " +
            (localSafe ? safeLocal : reference);
        return false;
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" + command.TrackPosition + "m]";
    }
}


/// <summary>
/// Cross-checks Section.Begin signal indexes and Section.SetSpeedLimit tables
/// against a single loaded signal-aspect list. It reports inconsistencies
/// without discarding the route or guessing which of multiple lists is active.
/// </summary>
public static class BveRouteSignalAspectValidator
{
    public static List<string> Validate(
        BveRouteSafetyEventCatalog routeEvents,
        BveSignalAspectLoadResult signalAspects)
    {
        var diagnostics = new List<string>();
        if (routeEvents == null || routeEvents.Events == null)
            return diagnostics;

        int sectionBeginCount = 0;
        for (int i = 0; i < routeEvents.Events.Count; i++)
        {
            BveRouteSafetyEvent routeEvent = routeEvents.Events[i];
            if (routeEvent != null && routeEvent.CommandName == "Section.Begin")
                sectionBeginCount++;
        }

        if (sectionBeginCount == 0) return diagnostics;
        if (signalAspects == null || signalAspects.Lists == null ||
            signalAspects.Lists.Count == 0)
        {
            diagnostics.Add("Section.Begin がありますが Signal.Load の信号現示リストが読み込まれていないため、信号インデックスを検証できません。");
            return diagnostics;
        }
        if (signalAspects.Lists.Count != 1)
        {
            diagnostics.Add("Signal.Load が複数あります。信号インデックスの参照先を自動決定せず、整合性検証を保留しました。");
            return diagnostics;
        }

        BveSignalAspectListDocument list = signalAspects.Lists[0];
        int aspectCount = list == null || list.Aspects == null
            ? 0 : list.Aspects.Count;

        for (int i = 0; i < routeEvents.Events.Count; i++)
        {
            BveRouteSafetyEvent routeEvent = routeEvents.Events[i];
            if (routeEvent == null) continue;

            string source = "[" + (routeEvent.SourcePath ?? string.Empty) + ":" +
                routeEvent.LineNumber + " @" + routeEvent.TrackPosition + "m] ";

            if (routeEvent.CommandName == "Section.Begin")
            {
                for (int j = 0; j < routeEvent.SignalAspectIndexes.Count; j++)
                {
                    int index = routeEvent.SignalAspectIndexes[j];
                    if (index >= aspectCount)
                        diagnostics.Add(source + "Section.Begin の信号インデックス " +
                            index + " は Signal.Load の現示数 " + aspectCount +
                            " の範囲外です。");
                }
            }
            else if (routeEvent.CommandName == "Section.SetSpeedLimit" &&
                routeEvent.SignalSpeedLimitsKph.Count != aspectCount)
            {
                diagnostics.Add(source + "Section.SetSpeedLimit の速度数 " +
                    routeEvent.SignalSpeedLimitsKph.Count +
                    " と Signal.Load の現示数 " + aspectCount +
                    " が一致しません。");
            }
        }
        return diagnostics;
    }
}
