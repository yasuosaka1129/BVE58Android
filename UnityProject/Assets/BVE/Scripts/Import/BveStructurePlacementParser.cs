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

            string modernKey;
            string modernMethod;
            if (TryGetModernStructureMethod(
                command.CommandName, out modernKey, out modernMethod))
            {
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
            if (!TryReadKey(command.Arguments[0], out key1) ||
                !TryReadKey(command.Arguments[1], out key2))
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
        if (!TryReadKey(command.Arguments[0], out railKey))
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
            !int.TryParse(command.Arguments[offset], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int tilt) ||
            tilt < 0 || tilt > 3 ||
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
        return double.TryParse(value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out coordinate) && IsFinite(coordinate);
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
