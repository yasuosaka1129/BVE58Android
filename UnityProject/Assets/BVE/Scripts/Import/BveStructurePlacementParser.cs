using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// One Structure(index).Put(x,y,z) placement retained in route order.
/// Coordinates are source BVE values; axis conversion and rotation are later stages.
/// </summary>
public sealed class BveStructurePlacement
{
    public int StructureIndex;
    public string StructureKey;
    public int RailIndex;
    public double X;
    public double Y;
    public double Z;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>
/// Parsed placement stream. It does not load model files or create Unity objects.
/// </summary>
public sealed class BveStructurePlacementCatalog
{
    public readonly List<BveStructurePlacement> Placements =
        new List<BveStructurePlacement>();
    public readonly List<string> Diagnostics = new List<string>();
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

            // FreeObj has its own index space and its following Put must
            // never be interpreted as a Structure.Put using a stale selection.
            if (string.Equals(command.CommandName, "FreeObj",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command.CommandName, "Structure.FreeObj",
                    StringComparison.OrdinalIgnoreCase))
            {
                selectedStructure = null;
                continue;
            }

            // Modern BVE 5.8 syntax: Structure['key'].Put(
            // trackKey, x, y, z, rx, ry, rz, tilt, span).
            string modernKey;
            if (TryGetModernStructurePut(command.CommandName, out modernKey))
            {
                if (command.Arguments == null || command.Arguments.Count != 9)
                {
                    result.Diagnostics.Add(Source(command) +
                        " Structure[key].Put は trackKey,x,y,z,rx,ry,rz,tilt,span の9引数が必要です。");
                    continue;
                }
                int modernRail;
                double modernX, modernY, modernZ;
                if (!int.TryParse(command.Arguments[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out modernRail) || modernRail < 0 ||
                    !TryCoordinate(command.Arguments[1], out modernX) ||
                    !TryCoordinate(command.Arguments[2], out modernY) ||
                    !TryCoordinate(command.Arguments[3], out modernZ))
                {
                    result.Diagnostics.Add(Source(command) +
                        " Structure[key].Put の trackKey または x,y,z が不正です。");
                    continue;
                }
                if (!IsFinite(command.TrackPosition) || command.TrackPosition < 0.0)
                {
                    result.Diagnostics.Add(Source(command) +
                        " Structure[key].Put の路線距離が不正です。");
                    continue;
                }
                result.Placements.Add(new BveStructurePlacement
                {
                    StructureKey = modernKey,
                    RailIndex = modernRail,
                    X = modernX, Y = modernY, Z = modernZ,
                    TrackPosition = command.TrackPosition,
                    SourcePath = document.SourcePath ?? string.Empty,
                    LineNumber = command.LineNumber
                });
                result.Diagnostics.Add(Source(command) +
                    " 回転(rx,ry,rz)、tilt、span はまだ3D配置に反映されません。");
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
                result.Diagnostics.Add(Source(command) +
                    " Put の路線距離が不正です。");
                continue;
            }

            result.Placements.Add(new BveStructurePlacement
            {
                StructureIndex = selectedStructure.Value,
                RailIndex = selectedRail,
                X = x,
                Y = y,
                Z = z,
                TrackPosition = command.TrackPosition,
                SourcePath = document.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber
            });
        }
        return result;
    }

    private static bool TryGetModernStructurePut(string commandName, out string key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        if (!value.StartsWith("Structure[", StringComparison.OrdinalIgnoreCase) ||
            !value.EndsWith("].Put", StringComparison.OrdinalIgnoreCase))
            return false;
        int open = value.IndexOf('[');
        int close = value.LastIndexOf(']');
        if (open < 0 || close <= open + 1) return false;
        key = value.Substring(open + 1, close - open - 1).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2);
        return key.Length > 0;
    }

    private static bool TryCoordinate(string value, out double coordinate)
    {
        return double.TryParse(value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out coordinate) &&
            IsFinite(coordinate);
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
