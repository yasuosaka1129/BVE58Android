using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>FreeObj model declaration from Structure.FreeObj(index, filename).</summary>
public sealed class BveFreeObjDeclaration
{
    public int Index;
    public string ModelPath;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>FreeObj placement retained independently from Structure.Put.</summary>
public sealed class BveFreeObjPlacement
{
    public int Index;
    public int RailIndex;
    public double X;
    public double Y;
    public double Z;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
}

public sealed class BveFreeObjCatalog
{
    public readonly Dictionary<int, BveFreeObjDeclaration> Declarations =
        new Dictionary<int, BveFreeObjDeclaration>();
    public readonly List<BveFreeObjPlacement> Placements =
        new List<BveFreeObjPlacement>();
    public readonly List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Parses the FreeObj declaration/placement subset from the already-tokenized
/// BVE route stream. FreeObj indexes are kept separate from Structure indexes.
/// </summary>
public static class BveFreeObjParser
{
    private const int MaximumIndex = 1000000;
    private const int MaximumPathLength = 4096;

    public static BveFreeObjCatalog ParseDocument(BveRouteDocument document)
    {
        var result = new BveFreeObjCatalog();
        if (document == null || document.Commands == null)
        {
            result.Diagnostics.Add("FreeObj の路線コマンドがありません。");
            return result;
        }

        int? selectedIndex = null;
        int selectedRail = 0;
        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null) continue;
            string name = command.CommandName ?? string.Empty;

            if (string.Equals(name, "Structure.FreeObj",
                StringComparison.OrdinalIgnoreCase))
            {
                // A Structure.FreeObj declaration ends the active legacy
                // FreeObj selection. The following generic Put must not be
                // attributed to an earlier FreeObj index.
                selectedIndex = null;
                ParseDeclaration(command, document.SourcePath, result);
                continue;
            }
            if (string.Equals(name, "Structure",
                StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Structure[", StringComparison.OrdinalIgnoreCase))
            {
                // Both legacy and BVE 5.8 keyed Structure commands own their
                // placement statements. Clear the FreeObj selector so a later
                // legacy Put cannot inherit a stale FreeObj index.
                selectedIndex = null;
                continue;
            }
            if (string.Equals(name, "Rail", StringComparison.OrdinalIgnoreCase))
            {
                int rail;
                if (command.Arguments == null || command.Arguments.Count != 1 ||
                    !int.TryParse(command.Arguments[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out rail) || rail < 0)
                {
                    result.Diagnostics.Add(Source(command) + " Rail 番号が不正です。");
                    continue;
                }
                selectedRail = rail;
                continue;
            }
            if (string.Equals(name, "FreeObj", StringComparison.OrdinalIgnoreCase))
            {
                int index;
                if (command.Arguments == null || command.Arguments.Count != 1 ||
                    !int.TryParse(command.Arguments[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out index) ||
                    index < 0 || index > MaximumIndex)
                {
                    selectedIndex = null;
                    result.Diagnostics.Add(Source(command) + " FreeObj index が不正です。");
                    continue;
                }
                selectedIndex = index;
                continue;
            }
            if (!string.Equals(name, "Put", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!selectedIndex.HasValue)
            {
                result.Diagnostics.Add(Source(command) +
                    " Put の前に有効な FreeObj(index) がありません。");
                continue;
            }
            if (command.Arguments == null || command.Arguments.Count != 3)
            {
                result.Diagnostics.Add(Source(command) +
                    " FreeObj.Put は x, y, z の3引数が必要です。");
                continue;
            }

            double x, y, z;
            if (!TryCoordinate(command.Arguments[0], out x) ||
                !TryCoordinate(command.Arguments[1], out y) ||
                !TryCoordinate(command.Arguments[2], out z) ||
                !IsFinite(command.TrackPosition) || command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) +
                    " FreeObj.Put の座標または路線距離が不正です。");
                continue;
            }

            result.Placements.Add(new BveFreeObjPlacement
            {
                Index = selectedIndex.Value,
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

    private static void ParseDeclaration(
        BveRouteCommand command, string sourcePath, BveFreeObjCatalog result)
    {
        if (command.Arguments == null || command.Arguments.Count != 2)
        {
            result.Diagnostics.Add(Source(command) +
                " Structure.FreeObj は index と filename の2引数が必要です。");
            return;
        }
        int index;
        string path = command.Arguments[1] == null
            ? string.Empty : command.Arguments[1].Trim();
        if (!int.TryParse(command.Arguments[0], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out index) ||
            index < 0 || index > MaximumIndex)
        {
            result.Diagnostics.Add(Source(command) + " FreeObj index が不正です。");
            return;
        }
        if (string.IsNullOrWhiteSpace(path) || path.Length > MaximumPathLength ||
            path.IndexOf('\0') >= 0)
        {
            result.Diagnostics.Add(Source(command) + " FreeObj のモデルパスが不正です。");
            return;
        }
        if (result.Declarations.ContainsKey(index))
        {
            result.Diagnostics.Add(Source(command) + " Structure.FreeObj(" +
                index + ") が重複しています。先に定義された宣言を維持します。");
            return;
        }
        result.Declarations.Add(index, new BveFreeObjDeclaration
        {
            Index = index,
            ModelPath = path,
            SourcePath = sourcePath ?? string.Empty,
            LineNumber = command.LineNumber
        });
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
