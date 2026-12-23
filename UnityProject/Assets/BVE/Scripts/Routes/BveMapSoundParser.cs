using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>One key/path row of a BVE Sound List (Sound.Load target).</summary>
[Serializable]
public sealed class BveMapSoundEntry
{
    public string Key;
    public string OriginalPath;
    public string ResolvedPath;
    public bool Exists;
    public string Diagnostic;
}

/// <summary>One Sound['key'].Play() command at an absolute route distance.</summary>
[Serializable]
public sealed class BveMapSoundPlayEvent
{
    public string Key;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
    public int SourceOrder;
}

[Serializable]
public sealed class BveMapSoundCatalog
{
    public readonly List<BveMapSoundEntry> Entries =
        new List<BveMapSoundEntry>();
    public readonly Dictionary<string, BveMapSoundEntry> ByKey =
        new Dictionary<string, BveMapSoundEntry>(
            StringComparer.OrdinalIgnoreCase);
    public readonly List<BveMapSoundPlayEvent> PlayEvents =
        new List<BveMapSoundPlayEvent>();
    public readonly List<string> Diagnostics = new List<string>();

    public int PlayableEventCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < PlayEvents.Count; i++)
            {
                BveMapSoundEntry entry;
                if (PlayEvents[i] != null &&
                    ByKey.TryGetValue(PlayEvents[i].Key ?? string.Empty,
                        out entry) &&
                    entry != null && entry.Exists)
                    count++;
            }
            return count;
        }
    }
}

/// <summary>
/// Parses the non-positional map sound commands of BVE 5.8:
/// Sound.Load('sounds.csv') declares a Sound List and
/// Sound['key'].Play() plays one entry when the train passes the
/// command distance (in-cab announcements in the Hankyu pack: 37 Play
/// commands in 普通1130). Sound3D positional sounds are a separate
/// command family and are deliberately not handled here.
/// </summary>
public static class BveMapSoundListParser
{
    public static BveMapSoundCatalog ParseList(string listPath, string text)
    {
        var result = new BveMapSoundCatalog();
        if (string.IsNullOrEmpty(text))
        {
            result.Diagnostics.Add("Sound List が空です: " +
                (listPath ?? string.Empty));
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n');
        bool headerFound = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith("#") ||
                line.StartsWith(";"))
                continue;
            if (!headerFound)
            {
                if (line.StartsWith("BveTs Sound List",
                        StringComparison.OrdinalIgnoreCase))
                {
                    headerFound = true;
                    continue;
                }
                result.Diagnostics.Add(
                    "BveTs Sound List 形式のヘッダーが見つかりません: " +
                    (listPath ?? string.Empty));
                return result;
            }

            int comma = line.IndexOf(',');
            string key = (comma < 0 ? line : line.Substring(0, comma))
                .Trim();
            if (key.Length == 0) continue;
            string path = string.Empty;
            if (comma >= 0)
            {
                string rest = line.Substring(comma + 1);
                int nextComma = rest.IndexOf(',');
                // A third column (used by Sound3D lists for radius) is
                // not part of the path.
                path = (nextComma < 0 ? rest : rest.Substring(0, nextComma))
                    .Trim();
            }

            var entry = new BveMapSoundEntry
            {
                Key = key,
                OriginalPath = path,
                ResolvedPath = string.Empty,
                Exists = false,
                Diagnostic = string.Empty
            };
            if (result.ByKey.ContainsKey(key))
            {
                result.Diagnostics.Add("Sound List のキーが重複しています: " +
                    key + "（後の定義を無視します）");
                continue;
            }
            result.Entries.Add(entry);
            result.ByKey[key] = entry;
        }

        if (!headerFound)
            result.Diagnostics.Add(
                "BveTs Sound List 形式のヘッダーが見つかりません: " +
                (listPath ?? string.Empty));
        return result;
    }
}

/// <summary>
/// Finds Sound.Load declarations in a route document, loads their Sound
/// Lists from the selected Scenarios tree, resolves each declared WAV
/// relative to its list file, and collects Sound['key'].Play() events.
/// Resolution mirrors the vehicle-sound loader: selective (Android SAF)
/// trees resolve per file through their directory cache and are never
/// enumerated recursively here.
/// </summary>
public static class BveMapSoundLoader
{
    private const int MaximumListBytes = 4 * 1024 * 1024;

    public static BveMapSoundCatalog Load(
        BveRouteDocument route, IBveScenarioTree tree)
    {
        var result = new BveMapSoundCatalog();
        if (route == null || route.Commands == null)
        {
            result.Diagnostics.Add(
                "Sound.Load を検索する路線ドキュメントがありません。");
            return result;
        }
        if (tree == null)
        {
            result.Diagnostics.Add(
                "Sound.Load の参照先を読む Scenarios フォルダーがありません。");
            return result;
        }

        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            if (command == null || !string.Equals(
                    command.CommandName, "Sound.Load",
                    StringComparison.OrdinalIgnoreCase))
                continue;
            LoadOneList(route, tree, command, result);
        }

        ParsePlayEvents(route, result);
        return result;
    }

    private static void LoadOneList(
        BveRouteDocument route, IBveScenarioTree tree,
        BveRouteCommand command, BveMapSoundCatalog result)
    {
        if (!command.HasParentheses || command.Arguments == null ||
            command.Arguments.Count != 1)
        {
            result.Diagnostics.Add(Source(command) +
                " Sound.Load はファイルパス1個が必要です。");
            return;
        }

        string normalizedReference;
        if (!BveScenarioReferenceResolver.TryNormalizeReference(
                command.Arguments[0], out normalizedReference))
        {
            result.Diagnostics.Add(Source(command) +
                " Sound.Load のファイルパスが不正です: " +
                command.Arguments[0]);
            return;
        }

        string sourcePath = string.IsNullOrEmpty(command.SourcePath)
            ? route.SourcePath : command.SourcePath;
        string resolvedListPath;
        string diagnostic;
        if (!TryResolveListPath(tree, sourcePath, normalizedReference,
                out resolvedListPath, out diagnostic))
        {
            result.Diagnostics.Add(Source(command) + " " + diagnostic);
            return;
        }

        BveMapSoundCatalog list;
        try
        {
            byte[] bytes = tree.ReadAllBytes(resolvedListPath);
            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaximumListBytes)
                throw new InvalidOperationException(
                    "Sound List が空、またはサイズ上限を超えています。");
            string text = BveTextEncodingDecoder.DecodeAuto(
                bytes, "windows-31j");
            list = BveMapSoundListParser.ParseList(resolvedListPath, text);
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add(Source(command) +
                " Sound List を読み込めません: " + resolvedListPath +
                " (" + ex.Message + ")");
            return;
        }
        result.Diagnostics.AddRange(list.Diagnostics);

        ResolveEntryPaths(tree, resolvedListPath, list, result);

        for (int i = 0; i < list.Entries.Count; i++)
        {
            BveMapSoundEntry entry = list.Entries[i];
            if (result.ByKey.ContainsKey(entry.Key))
            {
                result.Diagnostics.Add(
                    "Sound List のキーが重複しています: " + entry.Key +
                    "（後の定義を無視します）");
                continue;
            }
            result.Entries.Add(entry);
            result.ByKey[entry.Key] = entry;
        }
    }

    private static void ResolveEntryPaths(
        IBveScenarioTree tree, string listPath,
        BveMapSoundCatalog list, BveMapSoundCatalog result)
    {
        var references = new List<BveScenarioReference>();
        var owners = new List<BveMapSoundEntry>();
        for (int i = 0; i < list.Entries.Count; i++)
        {
            BveMapSoundEntry entry = list.Entries[i];
            // An empty path is an intentionally silent key in real packs
            // (Hankyu 普通1130 declares umeda_1/umeda_1a with no file);
            // keep the key so Play events resolve, but never diagnose it.
            if (string.IsNullOrWhiteSpace(entry.OriginalPath)) continue;
            references.Add(new BveScenarioReference
            {
                Path = entry.OriginalPath,
                Weight = 1f
            });
            owners.Add(entry);
        }
        if (references.Count == 0) return;

        List<BveResolvedReference> resolved;
        IBveScenarioSelectiveTree selective =
            tree as IBveScenarioSelectiveTree;
        if (selective != null)
        {
            resolved = BveScenarioReferenceResolver.Resolve(
                listPath, references, selective);
        }
        else
        {
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                            path, out normalized))
                        available.Add(normalized);
                }
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(
                    "Scenarios 内のファイル一覧を取得できません: " +
                    ex.Message);
                return;
            }
            resolved = BveScenarioReferenceResolver.Resolve(
                listPath, references, available);
        }

        for (int i = 0; i < owners.Count; i++)
        {
            BveMapSoundEntry entry = owners[i];
            if (i >= resolved.Count || resolved[i] == null)
            {
                entry.Diagnostic = "マップ音声の参照を解決できません: " +
                    entry.Key + " (" + entry.OriginalPath + ")";
                result.Diagnostics.Add(entry.Diagnostic);
                continue;
            }
            entry.ResolvedPath = resolved[i].ResolvedPath ?? string.Empty;
            entry.Exists = resolved[i].Exists;
            entry.Diagnostic = resolved[i].Diagnostic ?? string.Empty;
            if (!entry.Exists)
                result.Diagnostics.Add("マップ音声ファイルが見つかりません: " +
                    entry.Key + " (" + entry.OriginalPath + ")");
        }
    }

    private static void ParsePlayEvents(
        BveRouteDocument route, BveMapSoundCatalog result)
    {
        var unknownKeys = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            string key;
            if (command == null ||
                !TryParsePlayCommand(command.CommandName, out key))
                continue;
            if (double.IsNaN(command.TrackPosition) ||
                double.IsInfinity(command.TrackPosition) ||
                command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) +
                    " Sound['" + key + "'].Play の距離程が不正です。");
                continue;
            }
            result.PlayEvents.Add(new BveMapSoundPlayEvent
            {
                Key = key,
                TrackPosition = command.TrackPosition,
                SourcePath = command.SourcePath ??
                    route.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber,
                SourceOrder = i
            });
            if (!result.ByKey.ContainsKey(key) && unknownKeys.Add(key))
                result.Diagnostics.Add("Sound['" + key +
                    "'].Play のキーが Sound List にありません。");
        }

        result.PlayEvents.Sort(delegate(
            BveMapSoundPlayEvent a, BveMapSoundPlayEvent b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
    }

    internal static bool TryParsePlayCommand(
        string commandName, out string key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        const string prefix = "Sound[";
        // Sound3D['key'].Put(...) must not match: its name continues
        // with "3D[" after "Sound", not "[".
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;
        int close = value.IndexOf(']', prefix.Length);
        if (close <= prefix.Length || close + 1 >= value.Length ||
            value[close + 1] != '.')
            return false;
        string method = value.Substring(close + 2).Trim();
        if (!string.Equals(method, "Play", StringComparison.OrdinalIgnoreCase))
            return false;
        key = value.Substring(prefix.Length, close - prefix.Length).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2).Trim();
        return key.Length > 0 && key.Length <= 256;
    }

    private static bool TryResolveListPath(
        IBveScenarioTree tree, string sourcePath, string reference,
        out string resolvedPath, out string diagnostic)
    {
        resolvedPath = string.Empty;
        diagnostic = string.Empty;
        string normalizedSource;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                sourcePath, out normalizedSource))
        {
            diagnostic = "Sound.Load の参照元Mapパスが不正です。";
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

        IBveScenarioSelectiveTree selective =
            tree as IBveScenarioSelectiveTree;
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
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                            path, out normalized))
                        available.Add(normalized);
                }
            }
            catch (Exception ex)
            {
                diagnostic = "Scenarios のファイル一覧を取得できません: " +
                    ex.Message;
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

        diagnostic = "Sound List が見つかりません: " +
            (localSafe ? safeLocal : reference);
        return false;
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" +
            command.TrackPosition.ToString("0.###",
                CultureInfo.InvariantCulture) + "m]";
    }
}

/// <summary>
/// Fires map-sound Play events as the train passes their distances.
/// Events at or behind the start position never fire late, a backward
/// jump (restart/teleport) re-arms later events, and a forward jump of
/// more than <see cref="MaximumAdvanceMeters"/> in one step is treated
/// as a teleport so announcements do not all play at once.
/// </summary>
public sealed class BveMapSoundEventScheduler
{
    public const double MaximumAdvanceMeters = 2000.0;

    private readonly List<BveMapSoundPlayEvent> events =
        new List<BveMapSoundPlayEvent>();
    private int nextIndex;
    private double lastPosition;
    private bool configured;

    public BveMapSoundPlayEvent NextEvent
    {
        get
        {
            return nextIndex < events.Count ? events[nextIndex] : null;
        }
    }

    public int RemainingCount
    {
        get { return events.Count - nextIndex; }
    }

    public void Configure(
        IList<BveMapSoundPlayEvent> playEvents, double startPosition)
    {
        events.Clear();
        if (playEvents != null)
            for (int i = 0; i < playEvents.Count; i++)
                if (playEvents[i] != null) events.Add(playEvents[i]);
        events.Sort(delegate(BveMapSoundPlayEvent a, BveMapSoundPlayEvent b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
        lastPosition = startPosition;
        configured = true;
        SeekPast(startPosition);
    }

    /// <summary>Returns events crossed since the previous position.</summary>
    public List<BveMapSoundPlayEvent> Advance(double position)
    {
        var due = new List<BveMapSoundPlayEvent>();
        if (!configured || double.IsNaN(position) ||
            double.IsInfinity(position))
            return due;

        if (position < lastPosition - 1.0 ||
            position - lastPosition > MaximumAdvanceMeters)
        {
            // Teleport/restart: do not replay or burst-fire; resume
            // from the first event still ahead of the train.
            lastPosition = position;
            SeekPast(position);
            return due;
        }
        if (position <= lastPosition) return due;

        while (nextIndex < events.Count &&
               events[nextIndex].TrackPosition <= position)
        {
            due.Add(events[nextIndex]);
            nextIndex++;
        }
        lastPosition = position;
        return due;
    }

    private void SeekPast(double position)
    {
        nextIndex = 0;
        while (nextIndex < events.Count &&
               events[nextIndex].TrackPosition <= position)
            nextIndex++;
    }
}
