using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Extracts the earliest explicit Station(...).DepartureTime(...) from a
/// parsed BVE route command stream. Unsupported or absent time syntax is
/// reported as unavailable rather than guessed.
/// </summary>
public sealed class BveRouteTimetable
{
    public bool HasFirstDepartureTime { get; set; }
    public float FirstDepartureTimeHours { get; set; }
    public double FirstDepartureTrackPosition { get; set; }
    public int FirstDepartureStationIndex { get; set; }
    public List<string> Diagnostics { get; private set; }

    public BveRouteTimetable()
    {
        Diagnostics = new List<string>();
    }
}

public static class BveRouteTimetableParser
{
    public static BveRouteTimetable Parse(BveRouteDocument document)
    {
        var result = new BveRouteTimetable();
        if (document == null)
        {
            result.Diagnostics.Add("時刻表解析の対象となる路線データがありません。");
            return result;
        }

        int currentStationIndex = -1;
        int currentStationLine = -1;
        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null || string.IsNullOrEmpty(command.RawStatement))
                continue;

            int declaredStationIndex;
            if (TryReadStationIndex(command.RawStatement, out declaredStationIndex))
            {
                currentStationIndex = declaredStationIndex;
                currentStationLine = command.LineNumber;
                continue;
            }

            int stationIndex;
            string timeArguments;
            if (!TryReadDepartureCommand(command.RawStatement,
                out stationIndex, out timeArguments))
            {
                if (!TryReadDepartureArguments(command.RawStatement, out timeArguments) ||
                    currentStationLine != command.LineNumber ||
                    currentStationIndex < 0)
                    continue;
                stationIndex = currentStationIndex;
            }

            float departureHours;
            if (!TryParseTime(timeArguments, out departureHours))
            {
                result.Diagnostics.Add("発車時刻を解析できません: " +
                    command.SourcePath + ":" + command.LineNumber);
                continue;
            }

            if (!result.HasFirstDepartureTime ||
                command.TrackPosition < result.FirstDepartureTrackPosition)
            {
                result.HasFirstDepartureTime = true;
                result.FirstDepartureTimeHours = departureHours;
                result.FirstDepartureTrackPosition = command.TrackPosition;
                result.FirstDepartureStationIndex = stationIndex;
            }
        }

        if (!result.HasFirstDepartureTime)
            result.Diagnostics.Add("路線内に対応形式の Station(...).DepartureTime(...) がありません。手動設定時刻を使用します。");
        return result;
    }

    private static bool TryReadStationIndex(string raw, out int stationIndex)
    {
        stationIndex = -1;
        string value = (raw ?? string.Empty).Trim();
        int station = value.IndexOf("Station(", StringComparison.OrdinalIgnoreCase);
        if (station < 0) return false;
        int open = value.IndexOf('(', station);
        int close = value.IndexOf(')', open + 1);
        if (open < 0 || close < 0) return false;
        return int.TryParse(value.Substring(open + 1, close - open - 1).Trim(),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out stationIndex);
    }

    private static bool TryReadDepartureArguments(string raw, out string timeArguments)
    {
        timeArguments = string.Empty;
        string value = (raw ?? string.Empty).Trim();
        int departure = value.IndexOf("DepartureTime(",
            StringComparison.OrdinalIgnoreCase);
        if (departure < 0) return false;
        int open = value.IndexOf('(', departure);
        int close = value.IndexOf(')', open + 1);
        if (open < 0 || close < 0) return false;
        timeArguments = value.Substring(open + 1, close - open - 1).Trim();
        return timeArguments.Length > 0;
    }

    private static bool TryReadDepartureCommand(string raw,
        out int stationIndex, out string timeArguments)
    {
        stationIndex = -1;
        timeArguments = string.Empty;
        string value = raw.Trim();
        int station = value.IndexOf("Station(", StringComparison.OrdinalIgnoreCase);
        if (station < 0) return false;
        int stationOpen = value.IndexOf('(', station);
        int stationClose = value.IndexOf(')', stationOpen + 1);
        if (stationOpen < 0 || stationClose < 0) return false;
        if (!int.TryParse(value.Substring(stationOpen + 1,
            stationClose - stationOpen - 1).Trim(),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out stationIndex))
            return false;

        int departure = value.IndexOf(".DepartureTime(",
            stationClose, StringComparison.OrdinalIgnoreCase);
        if (departure < 0) return false;
        int open = value.IndexOf('(', departure);
        int close = value.IndexOf(')', open + 1);
        if (open < 0 || close < 0) return false;
        timeArguments = value.Substring(open + 1, close - open - 1).Trim();
        return timeArguments.Length > 0;
    }

    private static bool TryParseTime(string source, out float hours)
    {
        hours = 0f;
        string value = (source ?? string.Empty).Trim().Trim('"');
        string[] colon = value.Split(':');
        if (colon.Length == 2 || colon.Length == 3)
        {
            int hour, minute, second = 0;
            if (!int.TryParse(colon[0].Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out hour) ||
                !int.TryParse(colon[1].Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out minute) ||
                (colon.Length == 3 && !int.TryParse(colon[2].Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out second)))
                return false;
            return SetTime(hour, minute, second, out hours);
        }

        string[] parts = value.Split(new char[] { ',', ';' },
            StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
        {
            double decimalHours;
            if (!double.TryParse(parts[0].Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out decimalHours) ||
                double.IsNaN(decimalHours) || double.IsInfinity(decimalHours) ||
                decimalHours < 0.0 || decimalHours >= 24.0)
                return false;
            hours = (float)decimalHours;
            return true;
        }
        if (parts.Length != 2 && parts.Length != 3) return false;
        int h, m, sec = 0;
        if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out h) ||
            !int.TryParse(parts[1].Trim(), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out m) ||
            (parts.Length == 3 && !int.TryParse(parts[2].Trim(),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out sec)))
            return false;
        return SetTime(h, m, sec, out hours);
    }

    private static bool SetTime(int hour, int minute, int second, out float hours)
    {
        hours = 0f;
        if (hour < 0 || hour > 23 || minute < 0 || minute > 59 ||
            second < 0 || second > 59)
            return false;
        hours = hour + minute / 60f + second / 3600f;
        return true;
    }
}
