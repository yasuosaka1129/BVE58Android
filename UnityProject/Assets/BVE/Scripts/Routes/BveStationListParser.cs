using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// One row in a BveTs Station List 2.00 file.
/// Times are stored as hours from midnight; pass-through and terminal
/// markers remain distinct from actual timetable times.
/// </summary>
[Serializable]
public sealed class BveStationListEntry
{
    public string Key;
    public string Name;
    public bool IsPassThrough;
    public bool IsTerminal;
    public bool HasArrivalTime;
    public float ArrivalTimeHours;
    public int ArrivalTimeSecondsOfDay;
    public bool HasDepartureTime;
    public float DepartureTimeHours;
    public int DepartureTimeSecondsOfDay;
    public bool HasStoppageTime;
    public double StoppageTimeSeconds;
    public bool HasDefaultTime;
    public float DefaultTimeHours;
    public bool HasSignalFlag;
    public int SignalFlag;
    public bool HasAlightingTime;
    public double AlightingTimeSeconds;
    public bool HasPassengers;
    public double Passengers;
    public string ArrivalSoundKey;
    public string DepartureSoundKey;
    public bool HasDoorReopen;
    public double DoorReopen;
    public bool HasStuckInDoor;
    public double StuckInDoorSeconds;
    public string SourcePath;
    public int LineNumber;
}

[Serializable]
public sealed class BveStationListDocument
{
    public string Header;
    public string SourcePath;
    public readonly List<BveStationListEntry> Stations =
        new List<BveStationListEntry>();
    public readonly Dictionary<string, BveStationListEntry> ByKey =
        new Dictionary<string, BveStationListEntry>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();
}

/// <summary>Parses the BVE 5.8 Station List 2.00 CSV format.</summary>
public static class BveStationListParser
{
    private const string HeaderPrefix = "BveTs Station List 2.00";
    private const int MaximumLineLength = 16384;
    private const int MaximumStationCount = 100000;

    public static BveStationListDocument Parse(string sourcePath, string text)
    {
        var result = new BveStationListDocument
        {
            SourcePath = sourcePath ?? string.Empty
        };
        if (string.IsNullOrWhiteSpace(text))
        {
            result.Diagnostics.Add("停車場リストが空です: " + result.SourcePath);
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerFound = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i] == null || lines[i].Length > MaximumLineLength)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 停車場リストの行が長すぎます。");
                continue;
            }

            string line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;
            if (!headerFound)
            {
                if (!line.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                        " BveTs Station List 2.00 ヘッダーがありません。");
                    return result;
                }
                result.Header = line;
                headerFound = true;
                continue;
            }

            List<string> fields;
            string csvDiagnostic;
            if (!TrySplitCsv(line, out fields, out csvDiagnostic))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 停車場リストのCSVを解析できません。" +
                    (string.IsNullOrEmpty(csvDiagnostic) ? string.Empty : " " + csvDiagnostic));
                continue;
            }
            if (fields.Count < 2 || fields.Count > 13)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " 停車場リストの列数は2～13個である必要があります。");
                continue;
            }
            if (result.Stations.Count >= MaximumStationCount)
            {
                result.Diagnostics.Add("停車場数が上限 " + MaximumStationCount + " 件を超えました。");
                break;
            }

            string key = fields[0].Trim();
            if (key.Length == 0 || key.Length > 256)
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " stationKey が空、または長すぎます。");
                continue;
            }
            if (result.ByKey.ContainsKey(key))
            {
                result.Diagnostics.Add(Source(result.SourcePath, i + 1) +
                    " stationKey が重複しています: " + key);
                continue;
            }

            var station = new BveStationListEntry
            {
                Key = key,
                Name = fields[1].Trim(),
                SourcePath = result.SourcePath,
                LineNumber = i + 1
            };
            if (station.Name.Length == 0) station.Name = key;

            string value;
            if (TryField(fields, 2, out value) && value.Length > 0)
            {
                if (string.Equals(value, "p", StringComparison.OrdinalIgnoreCase))
                    station.IsPassThrough = true;
                else if (TryParseTime(value, out station.ArrivalTimeHours,
                    out station.ArrivalTimeSecondsOfDay))
                    station.HasArrivalTime = true;
                else
                    AddFieldDiagnostic(result, i + 1, "arrivalTime", value);
            }

            if (TryField(fields, 3, out value) && value.Length > 0)
            {
                if (string.Equals(value, "t", StringComparison.OrdinalIgnoreCase))
                    station.IsTerminal = true;
                else if (TryParseTime(value, out station.DepartureTimeHours,
                    out station.DepartureTimeSecondsOfDay))
                    station.HasDepartureTime = true;
                else
                    AddFieldDiagnostic(result, i + 1, "depertureTime", value);
            }

            if (TryField(fields, 4, out value) && value.Length > 0)
            {
                double number;
                if (TryNonNegative(value, out number))
                {
                    station.HasStoppageTime = true;
                    station.StoppageTimeSeconds = number;
                }
                else AddFieldDiagnostic(result, i + 1, "stoppageTime", value);
            }

            if (TryField(fields, 5, out value) && value.Length > 0)
            {
                if (TryParseTime(value, out station.DefaultTimeHours, out int ignoredDefaultSeconds))
                    station.HasDefaultTime = true;
                else AddFieldDiagnostic(result, i + 1, "defaultTime", value);
            }

            if (TryField(fields, 6, out value) && value.Length > 0)
            {
                int flag;
                if (int.TryParse(value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out flag) && (flag == 0 || flag == 1))
                {
                    station.HasSignalFlag = true;
                    station.SignalFlag = flag;
                }
                else AddFieldDiagnostic(result, i + 1, "signalFlag", value);
            }

            if (TryField(fields, 7, out value) && value.Length > 0)
            {
                double number;
                if (TryNonNegative(value, out number))
                {
                    station.HasAlightingTime = true;
                    station.AlightingTimeSeconds = number;
                }
                else AddFieldDiagnostic(result, i + 1, "alightingTime", value);
            }

            if (TryField(fields, 8, out value) && value.Length > 0)
            {
                double number;
                if (TryNonNegative(value, out number))
                {
                    station.HasPassengers = true;
                    station.Passengers = number;
                }
                else AddFieldDiagnostic(result, i + 1, "passengers", value);
            }

            if (TryField(fields, 9, out value)) station.ArrivalSoundKey = value;
            if (TryField(fields, 10, out value)) station.DepartureSoundKey = value;

            if (TryField(fields, 11, out value) && value.Length > 0)
            {
                double number;
                if (TryNumber(value, out number) && number >= 0.0 && number <= 1.0)
                {
                    station.HasDoorReopen = true;
                    station.DoorReopen = number;
                }
                else AddFieldDiagnostic(result, i + 1, "doorReopen", value);
            }

            if (TryField(fields, 12, out value) && value.Length > 0)
            {
                double number;
                if (TryNonNegative(value, out number))
                {
                    station.HasStuckInDoor = true;
                    station.StuckInDoorSeconds = number;
                }
                else AddFieldDiagnostic(result, i + 1, "stuckInDoor", value);
            }

            result.Stations.Add(station);
            result.ByKey.Add(key, station);
        }

        if (!headerFound)
            result.Diagnostics.Add("BveTs Station List 2.00 ヘッダーが見つかりません: " +
                result.SourcePath);
        if (result.Stations.Count == 0)
            result.Diagnostics.Add("有効な停車場定義がありません: " + result.SourcePath);
        return result;
    }

    private static bool TryField(List<string> fields, int index, out string value)
    {
        value = string.Empty;
        if (fields == null || index < 0 || index >= fields.Count) return false;
        value = fields[index] == null ? string.Empty : fields[index].Trim();
        return true;
    }

    private static void AddFieldDiagnostic(
        BveStationListDocument result, int line, string field, string value)
    {
        result.Diagnostics.Add(Source(result.SourcePath, line) + " " + field +
            " の値が不正です: " + value);
    }

    private static bool TryParseTime(
        string source, out float hours, out int secondsOfDay)
    {
        hours = 0f;
        secondsOfDay = 0;
        string value = (source ?? string.Empty).Trim().Trim('"', '\'');
        string[] parts = value.Split(':');
        if (parts.Length != 2 && parts.Length != 3) return false;
        int h, m, s = 0;
        if (!int.TryParse(parts[0], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out h) ||
            !int.TryParse(parts[1], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out m) ||
            (parts.Length == 3 && !int.TryParse(parts[2], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out s)) ||
            h < 0 || m < 0 || m > 59 || s < 0 || s > 59)
            return false;

        // Timetable times are elapsed hours from the service-day midnight.
        // Hours may exceed 23 (for example, 24:02:00 is 00:02 on day two).
        // Keep the legacy int field representable rather than allowing a
        // multiplication overflow to wrap a valid timetable value.
        long totalSeconds = (long)h * 3600L + (long)m * 60L + s;
        if (totalSeconds > int.MaxValue) return false;
        secondsOfDay = (int)totalSeconds;
        hours = secondsOfDay / 3600f;
        return !float.IsNaN(hours) && !float.IsInfinity(hours);
    }

    private static bool TryNonNegative(string source, out double value)
    {
        return TryNumber(source, out value) && value >= 0.0;
    }

    private static bool TryNumber(string source, out double value)
    {
        return double.TryParse(source, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
            !double.IsNaN(value) && !double.IsInfinity(value);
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

[Serializable]
public sealed class BveStationListReference
{
    public string ListPath;
    public string SourcePath;
    public int LineNumber;
}

[Serializable]
public sealed class BveStationListLoadResult
{
    public readonly List<BveStationListReference> References =
        new List<BveStationListReference>();
    public readonly List<BveStationListDocument> Lists =
        new List<BveStationListDocument>();
    public readonly List<string> Diagnostics = new List<string>();

    public int StationCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Lists.Count; i++)
                if (Lists[i] != null && Lists[i].Stations != null)
                    count += Lists[i].Stations.Count;
            return count;
        }
    }

    public bool TryFindUnique(string key, out BveStationListEntry station)
    {
        station = null;
        if (string.IsNullOrWhiteSpace(key)) return false;
        int matches = 0;
        for (int i = 0; i < Lists.Count; i++)
        {
            BveStationListEntry candidate;
            if (Lists[i] != null && Lists[i].ByKey != null &&
                Lists[i].ByKey.TryGetValue(key, out candidate))
            {
                station = candidate;
                matches++;
            }
        }
        return matches == 1;
    }
}

/// <summary>Loads Station.Load list files without requiring a full SAF rescan.</summary>
public static class BveStationListLoader
{
    public static BveStationListLoadResult Load(
        BveRouteDocument route, IBveScenarioTree tree)
    {
        var result = new BveStationListLoadResult();
        if (route == null || route.Commands == null)
        {
            result.Diagnostics.Add("Station.Load を検索する路線ドキュメントがありません。");
            return result;
        }
        if (tree == null)
        {
            result.Diagnostics.Add("Station.Load の参照先を読む Scenarios フォルダーがありません。");
            return result;
        }

        HashSet<string> available = null;
        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            if (command == null || !string.Equals(
                command.CommandName, "Station.Load", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!command.HasParentheses || command.Arguments == null ||
                command.Arguments.Count != 1)
            {
                result.Diagnostics.Add(Source(command) +
                    " Station.Load はファイルパス1個が必要です。");
                continue;
            }

            string sourcePath = string.IsNullOrEmpty(command.SourcePath)
                ? route.SourcePath : command.SourcePath;
            string reference;
            if (!BveScenarioReferenceResolver.TryNormalizeReference(
                command.Arguments[0], out reference) ||
                reference.Length > 4096 ||
                reference.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0)
            {
                result.Diagnostics.Add(Source(command) +
                    " Station.Load のファイルパスが不正です: " + command.Arguments[0]);
                continue;
            }

            string resolvedPath;
            string diagnostic;
            if (!TryResolvePath(tree, sourcePath, reference,
                ref available, out resolvedPath, out diagnostic))
            {
                result.Diagnostics.Add(Source(command) + " " + diagnostic);
                continue;
            }

            result.References.Add(new BveStationListReference
            {
                ListPath = reference,
                SourcePath = sourcePath ?? string.Empty,
                LineNumber = command.LineNumber
            });

            try
            {
                byte[] bytes = tree.ReadAllBytes(resolvedPath);
                if (bytes == null || bytes.Length == 0)
                    throw new InvalidOperationException("ファイルが空か、読み込み結果が null です。");
                if (bytes.Length > 16 * 1024 * 1024)
                    throw new InvalidOperationException("Station List が16 MBを超えています。");
                string listText = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
                BveStationListDocument list = BveStationListParser.Parse(
                    resolvedPath, listText);
                result.Lists.Add(list);
                result.Diagnostics.AddRange(list.Diagnostics);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(Source(command) +
                    " Station List を読み込めません: " + resolvedPath +
                    " (" + ex.Message + ")");
            }
        }
        return result;
    }

    private static bool TryResolvePath(
        IBveScenarioTree tree, string sourcePath, string reference,
        ref HashSet<string> available,
        out string resolvedPath, out string diagnostic)
    {
        resolvedPath = string.Empty;
        diagnostic = string.Empty;
        string normalizedSource;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            sourcePath, out normalizedSource))
        {
            diagnostic = "Station.Load の参照元Mapパスが不正です。";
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
            if (available == null)
            {
                available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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

        diagnostic = "Station List が見つかりません: " +
            (localSafe ? safeLocal : reference);
        return false;
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" + command.TrackPosition + "m]";
    }
}

[Serializable]
public sealed class BveStationPlacement
{
    public string StationKey;
    public int DoorDirection;
    public double RearStopMarginM;
    public double ForwardStopMarginM;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
}

[Serializable]
public sealed class BveStationPlacementCatalog
{
    public readonly List<BveStationPlacement> Placements =
        new List<BveStationPlacement>();
    public readonly List<string> Diagnostics = new List<string>();
}

/// <summary>Parses Station[key].Put stop-position declarations from a route Map.</summary>
public static class BveStationPlacementParser
{
    public static BveStationPlacementCatalog ParseDocument(BveRouteDocument document)
    {
        var result = new BveStationPlacementCatalog();
        if (document == null || document.Commands == null)
        {
            result.Diagnostics.Add("Station.Put の路線コマンドがありません。");
            return result;
        }

        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null) continue;
            string key, method;
            if (!TryGetStationMethod(command.CommandName, out key, out method))
                continue;
            if (!string.Equals(method, "Put", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add(Source(command) +
                    " 未対応の Station メソッドです: " + method);
                continue;
            }
            if (!command.HasParentheses || command.Arguments == null ||
                command.Arguments.Count != 3)
            {
                result.Diagnostics.Add(Source(command) +
                    " Station[key].Put は door, margin1, margin2 の3引数が必要です。");
                continue;
            }

            int door;
            double margin1, margin2;
            if (!int.TryParse(command.Arguments[0], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out door) ||
                (door != -1 && door != 1) ||
                !TryNumber(command.Arguments[1], out margin1) ||
                !TryNumber(command.Arguments[2], out margin2) ||
                margin1 > 0.0 || margin2 < 0.0)
            {
                result.Diagnostics.Add(Source(command) +
                    " Station.Put の door は -1/1、margin1 は0以下、margin2 は0以上の有限値が必要です。");
                continue;
            }
            if (command.TrackPosition < 0.0 ||
                double.IsNaN(command.TrackPosition) ||
                double.IsInfinity(command.TrackPosition))
            {
                result.Diagnostics.Add(Source(command) +
                    " Station.Put の距離程が不正です。");
                continue;
            }

            result.Placements.Add(new BveStationPlacement
            {
                StationKey = key,
                DoorDirection = door,
                RearStopMarginM = margin1,
                ForwardStopMarginM = margin2,
                TrackPosition = command.TrackPosition,
                SourcePath = command.SourcePath ?? document.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber
            });
        }
        return result;
    }

    public static List<string> Validate(
        BveStationPlacementCatalog placements, BveStationListLoadResult lists)
    {
        var diagnostics = new List<string>();
        if (placements == null || placements.Placements == null) return diagnostics;
        for (int i = 0; i < placements.Placements.Count; i++)
        {
            BveStationPlacement placement = placements.Placements[i];
            if (placement == null) continue;
            BveStationListEntry station;
            if (lists == null || lists.Lists.Count == 0)
            {
                diagnostics.Add(Source(placement) +
                    " Station.Put がありますが Station.Load の停車場リストが読み込まれていません。");
            }
            else if (!lists.TryFindUnique(placement.StationKey, out station))
            {
                diagnostics.Add(Source(placement) +
                    " Station.Put の停車場キーが未定義、または複数のリストで重複しています: " +
                    placement.StationKey);
            }
        }
        return diagnostics;
    }

    private static bool TryGetStationMethod(
        string commandName, out string key, out string method)
    {
        key = null;
        method = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        if (!value.StartsWith("Station[", StringComparison.OrdinalIgnoreCase))
            return false;
        int close = value.IndexOf(']', 8);
        if (close <= 8 || close + 2 >= value.Length || value[close + 1] != '.')
            return false;
        key = value.Substring(8, close - 8).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2);
        method = value.Substring(close + 2).Trim();
        return key.Length > 0 && key.Length <= 256 && method.Length > 0;
    }

    private static bool TryNumber(string text, out double value)
    {
        return double.TryParse(text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
            !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" + command.TrackPosition + "m]";
    }

    private static string Source(BveStationPlacement placement)
    {
        return "[" + (placement.SourcePath ?? string.Empty) + ":" +
            placement.LineNumber + " @" + placement.TrackPosition + "m]";
    }
}
