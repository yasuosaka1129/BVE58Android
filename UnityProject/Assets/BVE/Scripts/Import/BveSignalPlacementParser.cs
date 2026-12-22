using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// A BVE 5.8 named ground-signal placement. The associated section is kept
/// as a relative index; resolving live signal states is a separate runtime stage.
/// </summary>
[Serializable]
public sealed class BveSignalPlacement
{
    public string SignalAspectKey;
    public int SectionIndex;
    public string TrackKey;
    public double X;
    public double Y;
    public double Z;
    public double RotationX;
    public double RotationY;
    public double RotationZ;
    public int Tilt;
    public double Span;
    public bool HasBveOrientation;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>Signal.Put placements extracted from a route map.</summary>
[Serializable]
public sealed class BveSignalPlacementCatalog
{
    public List<BveSignalPlacement> Placements = new List<BveSignalPlacement>();
    public List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Parses named Signal[aspectKey].Put commands in BVE 5.8 maps.
/// </summary>
public static class BveSignalPlacementParser
{
    public static BveSignalPlacementCatalog ParseDocument(BveRouteDocument document)
    {
        var result = new BveSignalPlacementCatalog();
        if (document == null || document.Commands == null)
        {
            result.Diagnostics.Add("Signal.Put の路線コマンドがありません。");
            return result;
        }

        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null) continue;

            string aspectKey, method;
            if (!TryGetSignalMethod(command.CommandName, out aspectKey, out method))
                continue;
            if (!string.Equals(method, "Put", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add(Source(command) +
                    " 未対応の Signal メソッドです: " + method);
                continue;
            }

            BveSignalPlacement placement;
            string diagnostic;
            if (!TryParsePut(command, aspectKey, out placement, out diagnostic))
            {
                result.Diagnostics.Add(Source(command) + " " + diagnostic);
                continue;
            }
            if (string.IsNullOrEmpty(placement.SourcePath) && document != null)
                placement.SourcePath = document.SourcePath ?? string.Empty;
            result.Placements.Add(placement);
        }
        return result;
    }

    private static bool TryParsePut(
        BveRouteCommand command, string aspectKey,
        out BveSignalPlacement placement, out string diagnostic)
    {
        placement = null;
        diagnostic = string.Empty;
        if (command.Arguments == null ||
            (command.Arguments.Count != 4 && command.Arguments.Count != 10))
        {
            diagnostic = "Signal[key].Put は section, trackKey, x, y の4引数、または追加姿勢を含む10引数が必要です。";
            return false;
        }

        int section;
        if (!int.TryParse(command.Arguments[0], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out section) ||
            section < -1000000 || section > 1000000)
        {
            diagnostic = "Signal.Put の section 相対インデックスが不正です。";
            return false;
        }

        // An empty trackKey ('') is the player's own track, exactly as in
        // Structure[key].Put; the Hankyu pack writes Signal.Put(99, '', ...)
        // for 67 of its 70 signals on the 1130 route. Rejecting it dropped
        // nearly every ground signal.
        string trackKey = ReadKey(command.Arguments[1]);
        if (trackKey.Length > 256)
        {
            diagnostic = "Signal.Put の trackKey が不正です。";
            return false;
        }

        double x, y;
        if (!TryNumber(command.Arguments[2], out x) ||
            !TryNumber(command.Arguments[3], out y))
        {
            diagnostic = "Signal.Put の x / y 座標が数値でないか有限範囲外です。";
            return false;
        }

        double z = 0, rx = 0, ry = 0, rz = 0, span = 0;
        int tilt = 0;
        bool hasOrientation = command.Arguments.Count == 10;
        if (hasOrientation)
        {
            if (!TryNumber(command.Arguments[4], out z) ||
                !TryNumber(command.Arguments[5], out rx) ||
                !TryNumber(command.Arguments[6], out ry) ||
                !TryNumber(command.Arguments[7], out rz) ||
                !int.TryParse(command.Arguments[8], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out tilt) ||
                tilt < 0 || tilt > 3 ||
                !TryNumber(command.Arguments[9], out span) || span < 0)
            {
                diagnostic = "Signal.Put の z / 回転 / tilt / span が不正です。";
                return false;
            }
        }

        if (!IsFinite(command.TrackPosition) || command.TrackPosition < 0)
        {
            diagnostic = "Signal.Put の路線距離が不正です。";
            return false;
        }

        placement = new BveSignalPlacement
        {
            SignalAspectKey = aspectKey,
            SectionIndex = section,
            TrackKey = trackKey,
            X = x,
            Y = y,
            Z = z,
            RotationX = rx,
            RotationY = ry,
            RotationZ = rz,
            Tilt = tilt,
            Span = span,
            HasBveOrientation = hasOrientation,
            TrackPosition = command.TrackPosition,
            SourcePath = command.SourcePath ?? string.Empty,
            LineNumber = command.LineNumber
        };
        return true;
    }

    private static bool TryGetSignalMethod(
        string commandName, out string key, out string method)
    {
        key = null;
        method = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        if (!value.StartsWith("Signal[", StringComparison.OrdinalIgnoreCase))
            return false;
        int close = value.IndexOf(']');
        if (close <= 7 || close + 2 >= value.Length || value[close + 1] != '.')
            return false;
        key = ReadKey(value.Substring(7, close - 7));
        method = value.Substring(close + 2).Trim();
        return key.Length > 0 && method.Length > 0;
    }

    private static string ReadKey(string value)
    {
        string key = value == null ? string.Empty : value.Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2);
        return key;
    }

    private static bool TryNumber(string value, out double number)
    {
        return double.TryParse(value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out number) && IsFinite(number);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" +
            command.TrackPosition.ToString("0.###", CultureInfo.InvariantCulture) + "m]";
    }
}

/// <summary>
/// Checks that named Signal.Put placements refer to keys from Signal.Load.
/// </summary>
public static class BveSignalPlacementValidator
{
    public static List<string> Validate(
        BveSignalPlacementCatalog placements,
        BveSignalAspectLoadResult signalAspects)
    {
        var diagnostics = new List<string>();
        if (placements == null || placements.Placements == null ||
            placements.Placements.Count == 0)
            return diagnostics;

        if (signalAspects == null || signalAspects.Lists == null ||
            signalAspects.Lists.Count == 0)
        {
            diagnostics.Add("Signal.Put がありますが Signal.Load の信号現示リストが読み込まれていません。");
            return diagnostics;
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < signalAspects.Lists.Count; i++)
        {
            BveSignalAspectListDocument list = signalAspects.Lists[i];
            if (list == null || list.Aspects == null) continue;
            for (int j = 0; j < list.Aspects.Count; j++)
                if (list.Aspects[j] != null)
                    keys.Add(list.Aspects[j].Key);
        }

        for (int i = 0; i < placements.Placements.Count; i++)
        {
            BveSignalPlacement placement = placements.Placements[i];
            if (placement == null || keys.Contains(placement.SignalAspectKey))
                continue;
            diagnostics.Add("[" + (placement.SourcePath ?? string.Empty) + ":" +
                placement.LineNumber + " @" + placement.TrackPosition +
                "m] Signal.Put の信号現示名が Signal.Load にありません: " +
                placement.SignalAspectKey);
        }
        return diagnostics;
    }
}
