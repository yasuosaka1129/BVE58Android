using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// A legacy or BVE 5.8 named structure placement.
/// </summary>
public sealed class BveStructurePlacement
{
    public int StructureIndex;
    public string StructureKey;
    public int RailIndex;
    public string RailKey;
    public string RailKey2;
    public bool IsBetween;
    public int BetweenFlag;
    public double X;
    public double Y;
    public double Z;
    public double RotationX;
    public double RotationY;
    public double RotationZ;
    public int Tilt;
    public bool HasBveOrientation;
    public double Span;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>
/// Parsed placement stream. Named track keys are resolved by the route
/// geometry interpreter after Track[key] commands have been indexed.
/// </summary>
public sealed class BveStructurePlacementCatalog
{
    public readonly List<BveStructurePlacement> Placements =
        new List<BveStructurePlacement>();
    public readonly List<string> Diagnostics = new List<string>();
    public readonly Dictionary<string, int> TrackKeyToRailIndex =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
}

public static class BveStructurePlacementParser
{
    public static BveStructurePlacementCatalog ParseDocument(BveRouteDocument document)
    {
        var result = new BveStructurePlacementCatalog();
        if (document == null || document.Commands == null)
        {
            result.Diagnostics.Add("Structure.Put の路線コマンドがありません。");
            return result;
        }

        int? selectedStructure = null;
        int selectedRail = 0;
        var activeRepeaters = new Dictionary<string, BveRepeaterPlacementState>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null) continue;

            if (string.Equals(command.CommandName, "Rail",
                StringComparison.OrdinalIgnoreCase))
            {
                int rail;
                if (command.Arguments == null || command.Arguments.Count != 1 ||
                    !int.TryParse(command.Arguments[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out rail) || rail < 0)
                {
                    result.Diagnostics.Add(Source(command) + " Rail の番号が不正です。");
                    continue;
                }
                selectedRail = rail;
                continue;
            }

            if (string.Equals(command.CommandName, "Structure",
                StringComparison.OrdinalIgnoreCase))
            {
                int index;
                if (command.Arguments == null || command.Arguments.Count != 1 ||
                    !int.TryParse(command.Arguments[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out index) ||
                    index < 0 || index > 1000000)
                {
                    selectedStructure = null;
                    result.Diagnostics.Add(Source(command) +
                        " Structure の index が不正です。");
                    continue;
                }
                selectedStructure = index;
                continue;
            }

            if (string.Equals(command.CommandName, "FreeObj",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command.CommandName, "Structure.FreeObj",
                    StringComparison.OrdinalIgnoreCase))
            {
                selectedStructure = null;
                continue;
            }

            string repeaterKey;
            string repeaterMethod;
            if (TryGetKeyedMethod(command.CommandName, "Repeater",
                out repeaterKey, out repeaterMethod))
            {
                if (string.Equals(repeaterMethod, "Begin",
                    StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(repeaterMethod, "Begin0",
                    StringComparison.OrdinalIgnoreCase))
                {
                    BveRepeaterPlacementState state;
                    string repeaterDiagnostic;
                    if (!TryParseRepeaterBegin(command, repeaterKey,
                        repeaterMethod, out state, out repeaterDiagnostic))
                    {
                        result.Diagnostics.Add(Source(command) + " " + repeaterDiagnostic);
                        continue;
                    }
                    BveRepeaterPlacementState previous;
                    if (activeRepeaters.TryGetValue(repeaterKey, out previous))
                    {
                        // BVE semantics: Begin on an already-active repeater
                        // replaces it from this distance. Real routes rely
                        // on this to swap ballast/pole/wall types and to
                        // insert 'null' gaps (Hankyu 1130 re-Begins the same
                        // key 1,077 times). The previous segment ends just
                        // before this distance so a placement exactly at the
                        // re-Begin point uses the new structure, not both.
                        if (command.TrackPosition < previous.StartDistance)
                        {
                            result.Diagnostics.Add(Source(command) +
                                " Repeater['" + repeaterKey +
                                "'] の再 Begin が開始距離より前です。最初の Begin を保持します。");
                            continue;
                        }
                        ExpandRepeater(previous, command.TrackPosition,
                            result, false);
                    }
                    activeRepeaters[repeaterKey] = state;
                }
                else if (string.Equals(repeaterMethod, "End",
                    StringComparison.OrdinalIgnoreCase))
                {
                    BveRepeaterPlacementState state;
                    if (command.Arguments != null && command.Arguments.Count != 0)
                    {
                        result.Diagnostics.Add(Source(command) +
                            " Repeater.End に引数は指定できません。");
                    }
                    else if (!activeRepeaters.TryGetValue(repeaterKey, out state))
                    {
                        result.Diagnostics.Add(Source(command) +
                            " 対応する Repeater.Begin がありません: " + repeaterKey);
                    }
                    else
                    {
                        ExpandRepeater(state, command.TrackPosition, result);
                        activeRepeaters.Remove(repeaterKey);
                    }
                }
                else
                {
                    result.Diagnostics.Add(Source(command) +
                        " 未対応の Repeater メソッドです: " + repeaterMethod);
                }
                continue;
            }

            string modernKey;
            string modernMethod;
            if (TryGetModernStructureMethod(
                command.CommandName, out modernKey, out modernMethod))
            {
                // A keyed BVE 5.8 Structure placement is self-contained and
                // supersedes the legacy Structure(index) selector. Prevent a
                // later generic Put from reusing that stale legacy index.
                selectedStructure = null;
                BveStructurePlacement modernPlacement;
                string diagnostic;
                if (!TryParseModernPlacement(
                    command, modernKey, modernMethod, out modernPlacement, out diagnostic))
                {
                    result.Diagnostics.Add(Source(command) + " " + diagnostic);
                    continue;
                }
                if (string.IsNullOrEmpty(modernPlacement.SourcePath) && document != null)
                    modernPlacement.SourcePath = document.SourcePath ?? string.Empty;
                result.Placements.Add(modernPlacement);
                continue;
            }

            if (!string.Equals(command.CommandName, "Put",
                StringComparison.OrdinalIgnoreCase))
                continue;

            if (!selectedStructure.HasValue)
            {
                result.Diagnostics.Add(Source(command) +
                    " Put の前に有効な Structure(index) がありません。");
                continue;
            }
            if (command.Arguments == null || command.Arguments.Count != 3)
            {
                result.Diagnostics.Add(Source(command) +
                    " Put は x, y, z の3引数が必要です。");
                continue;
            }

            double x, y, z;
            if (!TryCoordinate(command.Arguments[0], out x) ||
                !TryCoordinate(command.Arguments[1], out y) ||
                !TryCoordinate(command.Arguments[2], out z))
            {
                result.Diagnostics.Add(Source(command) +
                    " Put の座標が数値でないか、有限範囲外です。");
                continue;
            }
            if (!IsFinite(command.TrackPosition) || command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) + " Put の路線距離が不正です。");
                continue;
            }

            result.Placements.Add(new BveStructurePlacement
            {
                StructureIndex = selectedStructure.Value,
                RailIndex = selectedRail,
                X = x, Y = y, Z = z,
                TrackPosition = command.TrackPosition,
                SourcePath = SourcePath(command, document),
                LineNumber = command.LineNumber
            });
        }
        if (activeRepeaters.Count > 0)
        {
            // A repeater with no End() stays active to the end of the
            // route in BVE (Hankyu 1130 leaves Ground/Rail0 etc. open).
            // Expand instead of dropping the whole segment, but cap the
            // expansion near the farthest authored placement: real maps
            // carry dummy end-marker distances far beyond the terminus
            // (Hankyu 821 has commands at 100,325 m for a 44,675 m route,
            // the Osaka Monorail at 100,000 m), and expanding open
            // repeaters to those distances generated tens of thousands of
            // placements with no rail geometry under them. The allowance
            // past the last placement covers ballast/rail repeaters that
            // legitimately run a little beyond the final structure.
            double routeEnd = 0.0;
            for (int i = 0; i < document.Commands.Count; i++)
            {
                BveRouteCommand command = document.Commands[i];
                if (command != null && IsFinite(command.TrackPosition) &&
                    command.TrackPosition > routeEnd)
                    routeEnd = command.TrackPosition;
            }
            double farthestPlacement = 0.0;
            for (int i = 0; i < result.Placements.Count; i++)
            {
                BveStructurePlacement placement = result.Placements[i];
                if (placement != null && IsFinite(placement.TrackPosition) &&
                    placement.TrackPosition > farthestPlacement)
                    farthestPlacement = placement.TrackPosition;
            }
            const double openRepeaterAllowanceMeters = 500.0;
            if (farthestPlacement > 0.0 &&
                routeEnd > farthestPlacement + openRepeaterAllowanceMeters)
            {
                result.Diagnostics.Add(
                    "End のない Repeater の展開を最終配置距離 " +
                    farthestPlacement.ToString("0") + "m の先 " +
                    openRepeaterAllowanceMeters.ToString("0") +
                    "m までに制限しました（路線コマンド最大距離 " +
                    routeEnd.ToString("0") + "m）。");
                routeEnd = farthestPlacement + openRepeaterAllowanceMeters;
            }
            foreach (KeyValuePair<string, BveRepeaterPlacementState> active
                in activeRepeaters)
            {
                if (active.Value != null)
                    ExpandRepeater(active.Value, routeEnd, result, true);
            }
        }
        return result;
    }

    private static bool TryParseModernPlacement(
        BveRouteCommand command,
        string structureKey,
        string method,
        out BveStructurePlacement placement,
        out string diagnostic)
    {
        placement = null;
        diagnostic = string.Empty;
        if (command.Arguments == null)
        {
            diagnostic = "引数がありません。";
            return false;
        }

        if (string.Equals(method, "PutBetween", StringComparison.OrdinalIgnoreCase))
        {
            if (command.Arguments.Count != 2 && command.Arguments.Count != 3)
            {
                diagnostic = "Structure[key].PutBetween は trackKey1, trackKey2[, flag] の2～3引数が必要です。";
                return false;
            }
            string key1, key2;
            if (!TryReadTrackKey(command.Arguments[0], out key1) ||
                !TryReadTrackKey(command.Arguments[1], out key2))
            {
                diagnostic = "PutBetween の軌道キーが不正です。";
                return false;
            }
            int flag = 0;
            if (command.Arguments.Count == 3 &&
                (!int.TryParse(command.Arguments[2], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out flag) || (flag != 0 && flag != 1)))
            {
                diagnostic = "PutBetween の flag は 0 または 1 が必要です。";
                return false;
            }
            if (!ValidateDistance(command, out diagnostic)) return false;
            placement = new BveStructurePlacement
            {
                StructureKey = structureKey,
                IsBetween = true,
                RailKey = key1,
                RailKey2 = key2,
                BetweenFlag = flag,
                TrackPosition = command.TrackPosition,
                SourcePath = SourcePath(command, null),
                LineNumber = command.LineNumber
            };
            return true;
        }

        bool isPut0 = string.Equals(method, "Put0", StringComparison.OrdinalIgnoreCase);
        int expected = isPut0 ? 3 : 9;
        if (!string.Equals(method, "Put", StringComparison.OrdinalIgnoreCase) && !isPut0)
        {
            diagnostic = "未対応の Structure メソッドです: " + method;
            return false;
        }
        if (command.Arguments.Count != expected)
        {
            diagnostic = isPut0
                ? "Structure[key].Put0 は trackKey, tilt, span の3引数が必要です。"
                : "Structure[key].Put は trackKey,x,y,z,rx,ry,rz,tilt,span の9引数が必要です。";
            return false;
        }

        string railKey;
        if (!TryReadTrackKey(command.Arguments[0], out railKey))
        {
            diagnostic = "配置先の trackKey が不正です。";
            return false;
        }
        int offset = isPut0 ? 1 : 7;
        double x = 0, y = 0, z = 0, rx = 0, ry = 0, rz = 0, span;
        if ((!isPut0 &&
                (!TryCoordinate(command.Arguments[1], out x) ||
                 !TryCoordinate(command.Arguments[2], out y) ||
                 !TryCoordinate(command.Arguments[3], out z) ||
                 !TryCoordinate(command.Arguments[4], out rx) ||
                 !TryCoordinate(command.Arguments[5], out ry) ||
                 !TryCoordinate(command.Arguments[6], out rz))) ||
            !TryTilt(command.Arguments[offset], out int tilt) ||
            !TryCoordinate(command.Arguments[offset + 1], out span) || span < 0)
        {
            diagnostic = "Put/Put0 の座標、回転角、tilt または span が不正です。";
            return false;
        }
        if (!ValidateDistance(command, out diagnostic)) return false;

        placement = new BveStructurePlacement
        {
            StructureKey = structureKey,
            RailKey = railKey,
            X = x, Y = y, Z = z,
            RotationX = rx, RotationY = ry, RotationZ = rz,
            Tilt = tilt,
            HasBveOrientation = true,
            Span = span,
            TrackPosition = command.TrackPosition,
            SourcePath = SourcePath(command, null),
            LineNumber = command.LineNumber
        };
        return true;
    }

    private static bool ValidateDistance(BveRouteCommand command, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (IsFinite(command.TrackPosition) && command.TrackPosition >= 0.0) return true;
        diagnostic = "路線距離が不正です。";
        return false;
    }

    private const int MaxExpandedRepeaterPlacements = 250000;

    private sealed class BveRepeaterPlacementState
    {
        public string Key;
        public string RailKey;
        public double X, Y, Z, RotationX, RotationY, RotationZ;
        public int Tilt;
        public double Span, Interval, StartDistance;
        public string SourcePath;
        public int LineNumber;
        public readonly List<string> StructureKeys = new List<string>();
    }

    private static bool TryParseRepeaterBegin(
        BveRouteCommand command,
        string repeaterKey,
        string method,
        out BveRepeaterPlacementState state,
        out string diagnostic)
    {
        state = null;
        diagnostic = string.Empty;
        IList<string> args = command.Arguments;
        bool begin0 = string.Equals(method, "Begin0",
            StringComparison.OrdinalIgnoreCase);
        int fixedCount = begin0 ? 4 : 10;
        if (args == null || args.Count < fixedCount + 1)
        {
            diagnostic = begin0
                ? "Repeater.Begin0 は trackKey,tilt,span,interval,structureKey... が必要です。"
                : "Repeater.Begin は trackKey,x,y,z,rx,ry,rz,tilt,span,interval,structureKey... が必要です。";
            return false;
        }

        string railKey;
        if (!TryReadTrackKey(args[0], out railKey))
        {
            diagnostic = "Repeater の trackKey が不正です。";
            return false;
        }

        double x = 0, y = 0, z = 0, rx = 0, ry = 0, rz = 0;
        int tilt;
        double span, interval;
        int tiltIndex = begin0 ? 1 : 7;
        int spanIndex = begin0 ? 2 : 8;
        int intervalIndex = begin0 ? 3 : 9;
        if ((!begin0 &&
                (!TryCoordinate(args[1], out x) ||
                 !TryCoordinate(args[2], out y) ||
                 !TryCoordinate(args[3], out z) ||
                 !TryCoordinate(args[4], out rx) ||
                 !TryCoordinate(args[5], out ry) ||
                 !TryCoordinate(args[6], out rz))) ||
            !TryTilt(args[tiltIndex], out tilt) ||
            !TryCoordinate(args[spanIndex], out span) || span < 0 ||
            !TryCoordinate(args[intervalIndex], out interval) || interval <= 0)
        {
            diagnostic = "Repeater の座標、回転、tilt、span または interval が不正です。";
            return false;
        }

        var keys = new List<string>();
        for (int i = fixedCount; i < args.Count; i++)
        {
            string key;
            if (!TryReadKey(args[i], out key))
            {
                // An empty structureKey ('') is an intentional gap, like
                // the 'null' structure routes use; keep the segment active
                // (so it still replaces the previous one) but emit no
                // placement for that slot.
                string trimmed = args[i] == null ? string.Empty : args[i].Trim();
                if (trimmed.Length != 0 && trimmed != "''" && trimmed != "\"\"")
                {
                    diagnostic = "Repeater の structureKey が不正です。";
                    return false;
                }
                key = string.Empty;
            }
            keys.Add(key);
        }

        if (!IsFinite(command.TrackPosition) || command.TrackPosition < 0)
        {
            diagnostic = "Repeater.Begin の路線距離が不正です。";
            return false;
        }

        state = new BveRepeaterPlacementState
        {
            Key = repeaterKey,
            RailKey = railKey,
            X = x, Y = y, Z = z,
            RotationX = rx, RotationY = ry, RotationZ = rz,
            Tilt = tilt,
            Span = span,
            Interval = interval,
            StartDistance = command.TrackPosition,
            SourcePath = command.SourcePath ?? string.Empty,
            LineNumber = command.LineNumber
        };
        state.StructureKeys.AddRange(keys);
        return true;
    }

    private static void ExpandRepeater(
        BveRepeaterPlacementState state,
        double endDistance,
        BveStructurePlacementCatalog result)
    {
        ExpandRepeater(state, endDistance, result, true);
    }

    private static void ExpandRepeater(
        BveRepeaterPlacementState state,
        double endDistance,
        BveStructurePlacementCatalog result,
        bool inclusiveEnd)
    {
        if (state == null) return;
        if (!IsFinite(endDistance) || endDistance < state.StartDistance)
        {
            result.Diagnostics.Add("[line " + state.LineNumber +
                "] Repeater.End の距離が Begin より前か不正です。");
            return;
        }

        // BVE places structures only at route distances that are integer
        // multiples of interval. Begin/End delimit the active range; they do
        // not reset the interval grid to the Begin distance.
        double firstIntervalIndex = Math.Ceiling(
            state.StartDistance / state.Interval - 1e-9);
        // End() includes a placement exactly at its distance; a re-Begin
        // replacement excludes it so the new segment owns that point.
        double lastIntervalIndex = inclusiveEnd
            ? Math.Floor(endDistance / state.Interval + 1e-9)
            : Math.Ceiling(endDistance / state.Interval - 1e-9) - 1.0;
        if (!IsFinite(firstIntervalIndex) || !IsFinite(lastIntervalIndex))
        {
            result.Diagnostics.Add("[line " + state.LineNumber +
                "] Repeater の距離と interval の比が数値範囲外です。");
            return;
        }
        if (lastIntervalIndex < firstIntervalIndex)
            return;

        double countValue = lastIntervalIndex - firstIntervalIndex + 1.0;
        if (!IsFinite(countValue) || countValue < 1 ||
            countValue > MaxExpandedRepeaterPlacements ||
            result.Placements.Count + countValue > MaxExpandedRepeaterPlacements)
        {
            result.Diagnostics.Add("[line " + state.LineNumber +
                "] Repeater の展開数が上限 " +
                MaxExpandedRepeaterPlacements + " 件を超えるためスキップしました。");
            return;
        }

        int count = (int)countValue;
        for (int i = 0; i < count; i++)
        {
            double intervalIndex = firstIntervalIndex + i;
            double distance = intervalIndex * state.Interval;
            if (!IsFinite(distance) || distance > endDistance + 1e-7)
                break;
            if (distance < state.StartDistance - 1e-7)
                continue;

            // Structure selection is based on the absolute interval number:
            // (distance / interval) mod N + 1.
            double keyRemainder = intervalIndex % state.StructureKeys.Count;
            if (keyRemainder < 0.0)
                keyRemainder += state.StructureKeys.Count;
            int keyIndex = (int)keyRemainder;
            if (state.StructureKeys[keyIndex].Length == 0)
                continue;
            result.Placements.Add(new BveStructurePlacement
            {
                StructureKey = state.StructureKeys[keyIndex],
                RailKey = state.RailKey,
                X = state.X, Y = state.Y, Z = state.Z,
                RotationX = state.RotationX,
                RotationY = state.RotationY,
                RotationZ = state.RotationZ,
                Tilt = state.Tilt,
                HasBveOrientation = true,
                Span = state.Span,
                TrackPosition = distance,
                SourcePath = state.SourcePath,
                LineNumber = state.LineNumber
            });
        }
    }

    private static bool TryGetKeyedMethod(
        string commandName, string prefix, out string key, out string method)
    {
        key = null;
        method = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        string token = prefix + "[";
        if (!value.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            return false;
        int close = value.IndexOf(']', token.Length);
        if (close <= token.Length || close + 2 >= value.Length ||
            value[close + 1] != '.')
            return false;
        key = value.Substring(token.Length, close - token.Length).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
        {
            key = key.Substring(1, key.Length - 2);
        }
        method = value.Substring(close + 2).Trim();
        return key.Length > 0 && key.Length <= 256 && method.Length > 0;
    }

    private static bool TryGetModernStructureMethod(
        string commandName, out string key, out string method)
    {
        key = null;
        method = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        if (!value.StartsWith("Structure[", StringComparison.OrdinalIgnoreCase))
            return false;
        int open = value.IndexOf('[');
        int close = value.IndexOf(']');
        if (open < 0 || close <= open + 1 || close + 2 >= value.Length ||
            value[close + 1] != '.')
            return false;
        key = value.Substring(open + 1, close - open - 1).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2);
        method = value.Substring(close + 2).Trim();
        return key.Length > 0 && method.Length > 0;
    }

    /// <summary>
    /// Reads a track key. An empty key ('') means the player's own track
    /// in BVE, the same convention Repeater.Begin already used here;
    /// Hankyu 1130 places 2,667 structures with Put/Put0/PutBetween('').
    /// </summary>
    private static bool TryReadTrackKey(string value, out string key)
    {
        if (TryReadKey(value, out key)) return true;
        string trimmed = value == null ? string.Empty : value.Trim();
        if (trimmed.Length == 0 || trimmed == "''" || trimmed == "\"\"")
        {
            key = "0";
            return true;
        }
        key = string.Empty;
        return false;
    }

    private static bool TryReadKey(string value, out string key)
    {
        key = value == null ? string.Empty : value.Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2);
        return key.Length > 0 && key.Length <= 256;
    }

    private static string SourcePath(BveRouteCommand command, BveRouteDocument document)
    {
        if (!string.IsNullOrWhiteSpace(command.SourcePath)) return command.SourcePath;
        return document != null ? document.SourcePath ?? string.Empty : string.Empty;
    }

    private static bool TryCoordinate(string value, out double coordinate)
    {
        // BVE treats an omitted numeric argument (,,) as 0; Hankyu 1130
        // writes e.g. Put('1', 3, 0, 15, 0, , 0, 1, 24.99).
        if (string.IsNullOrWhiteSpace(value))
        {
            coordinate = 0.0;
            return true;
        }
        return double.TryParse(value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out coordinate) && IsFinite(coordinate);
    }

    private static bool TryTilt(string value, out int tilt)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            tilt = 0;
            return true;
        }
        return int.TryParse(value, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out tilt) && tilt >= 0 && tilt <= 3;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static string Source(BveRouteCommand command)
    {
        return "[line " + command.LineNumber.ToString(CultureInfo.InvariantCulture) +
            " @ " + command.TrackPosition.ToString("0.###",
                CultureInfo.InvariantCulture) + "m]";
    }
}
