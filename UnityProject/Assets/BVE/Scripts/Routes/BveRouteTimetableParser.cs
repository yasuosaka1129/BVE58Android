using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>One station's scheduled arrival and departure information.</summary>
public sealed class BveRouteTimetableStop
{
    public int StationIndex { get; set; }
    public string StationName { get; set; }
    public double TrackPosition { get; set; }
    public bool HasArrivalTime { get; set; }
    public float ArrivalTimeHours { get; set; }
    public bool HasPreciseArrivalTime { get; set; }
    public int ArrivalTimeSecondsOfDay { get; set; }
    public bool HasDepartureTime { get; set; }
    public float DepartureTimeHours { get; set; }
    public bool HasPreciseDepartureTime { get; set; }
    public int DepartureTimeSecondsOfDay { get; set; }
    public string StationKey { get; set; }
    public int DoorDirection { get; set; }
    public double RearStopMarginM { get; set; }
    public double ForwardStopMarginM { get; set; }
    public bool IsStationListStop { get; set; }
    public bool IsPassThrough { get; set; }
    public bool IsTerminal { get; set; }
    public bool HasStoppageTime { get; set; }
    public double StoppageTimeSeconds { get; set; }
    public bool HasDefaultTime { get; set; }
    public float DefaultTimeHours { get; set; }
    public bool HasSignalFlag { get; set; }
    public int SignalFlag { get; set; }
    public bool HasAlightingTime { get; set; }
    public double AlightingTimeSeconds { get; set; }
    public bool HasPassengers { get; set; }
    public double Passengers { get; set; }
    public string ArrivalSoundKey { get; set; }
    public string DepartureSoundKey { get; set; }
    public bool HasDoorReopen { get; set; }
    public double DoorReopen { get; set; }
    public bool HasStuckInDoor { get; set; }
    public double StuckInDoorSeconds { get; set; }

    /// <summary>Scheduled dwell duration, including a midnight rollover.</summary>
    public double DwellSeconds
    {
        get
        {
            if (HasPreciseArrivalTime && HasPreciseDepartureTime)
            {
                long seconds = (long)DepartureTimeSecondsOfDay -
                    ArrivalTimeSecondsOfDay;
                if (seconds < 0)
                {
                    long daysToAdd =
                        ((-seconds) + 24L * 60L * 60L - 1L) /
                        (24L * 60L * 60L);
                    seconds += daysToAdd * 24L * 60L * 60L;
                }
                return seconds;
            }
            if (HasArrivalTime && HasDepartureTime)
            {
                double seconds = (DepartureTimeHours - ArrivalTimeHours) * 3600.0;
                if (seconds < 0.0)
                {
                    double daysToAdd = Math.Ceiling(
                        -seconds / (24.0 * 60.0 * 60.0));
                    seconds += daysToAdd * 24.0 * 60.0 * 60.0;
                }
                return seconds;
            }
            return HasStoppageTime ? StoppageTimeSeconds : 0.0;
        }
    }
}

/// <summary>
/// Chooses where the player train starts. BVE scenarios begin at the first
/// scheduled station stop, which is often many kilometres into the map's
/// distance scale (the Osaka Monorail pack starts at 9981 m with no scenery
/// before 9506 m). Starting at the first sampled rail position instead
/// leaves the player driving through empty space with no track or scenery,
/// even though every structure was placed correctly.
/// </summary>
public static class BveTrainStartPositionSelector
{
    public static double Select(
        double routeStartTrackPosition,
        double routeEndTrackPosition,
        BveRouteTimetable timetable,
        System.Collections.Generic.IList<BveRouteTimetableStop> stationStops,
        out string reason)
    {
        reason = string.Empty;
        if (double.IsNaN(routeStartTrackPosition) ||
            double.IsInfinity(routeStartTrackPosition))
            return 0.0;
        if (double.IsNaN(routeEndTrackPosition) ||
            double.IsInfinity(routeEndTrackPosition) ||
            routeEndTrackPosition < routeStartTrackPosition)
            routeEndTrackPosition = routeStartTrackPosition;

        double best = double.PositiveInfinity;
        string bestReason = string.Empty;

        if (timetable != null && timetable.HasFirstDepartureTime &&
            IsUsable(timetable.FirstDepartureTrackPosition,
                routeStartTrackPosition, routeEndTrackPosition))
        {
            best = timetable.FirstDepartureTrackPosition;
            bestReason = "最初の発車駅";
        }

        best = ConsiderStops(stationStops, routeStartTrackPosition,
            routeEndTrackPosition, best, ref bestReason);
        if (timetable != null)
            best = ConsiderStops(timetable.Stops, routeStartTrackPosition,
                routeEndTrackPosition, best, ref bestReason);

        if (double.IsPositiveInfinity(best))
        {
            reason = "停車駅情報がないため路線開始位置";
            return routeStartTrackPosition;
        }

        reason = bestReason;
        return best;
    }

    private static double ConsiderStops(
        System.Collections.Generic.IList<BveRouteTimetableStop> stops,
        double routeStartTrackPosition,
        double routeEndTrackPosition,
        double best,
        ref string bestReason)
    {
        if (stops == null) return best;
        for (int i = 0; i < stops.Count; i++)
        {
            BveRouteTimetableStop stop = stops[i];
            if (stop == null || stop.IsPassThrough) continue;
            if (!IsUsable(stop.TrackPosition,
                routeStartTrackPosition, routeEndTrackPosition))
                continue;
            if (stop.TrackPosition < best)
            {
                best = stop.TrackPosition;
                bestReason = string.IsNullOrEmpty(stop.StationName)
                    ? "最初の停車駅"
                    : "最初の停車駅（" + stop.StationName + "）";
            }
        }
        return best;
    }

    private static bool IsUsable(
        double position, double routeStart, double routeEnd)
    {
        return !double.IsNaN(position) && !double.IsInfinity(position) &&
            position >= routeStart && position <= routeEnd;
    }
}

/// <summary>
/// Timetable information extracted from Station, ArrivalTime and
/// DepartureTime route commands. Missing fields remain explicitly unavailable.
/// </summary>
public sealed class BveRouteTimetable
{
    public bool HasFirstDepartureTime { get; set; }
    public float FirstDepartureTimeHours { get; set; }
    public double FirstDepartureTrackPosition { get; set; }
    public int FirstDepartureStationIndex { get; set; }
    public List<BveRouteTimetableStop> Stops { get; private set; }
    public List<string> Diagnostics { get; private set; }

    public BveRouteTimetable()
    {
        Stops = new List<BveRouteTimetableStop>();
        Diagnostics = new List<string>();
    }

    /// <summary>Returns the closest scheduled stop in the direction of travel.</summary>
    /// <summary>
    /// Adds modern Station.Load / Station[key].Put data to the route timetable.
    /// The list supplies service information while Put supplies the exact
    /// route stop position, door side and stopping tolerance.
    /// </summary>
    public List<BveRouteTimetableStop> MergeStationListStops(
        BveStationListLoadResult stationLists,
        BveStationPlacementCatalog placements,
        List<string> diagnostics)
    {
        var added = new List<BveRouteTimetableStop>();
        if (placements == null || placements.Placements == null)
            return added;

        for (int i = 0; i < placements.Placements.Count; i++)
        {
            BveStationPlacement placement = placements.Placements[i];
            if (placement == null) continue;
            BveStationListEntry definition;
            if (stationLists == null ||
                !stationLists.TryFindUnique(placement.StationKey, out definition))
            {
                if (diagnostics != null)
                    diagnostics.Add("[" + (placement.SourcePath ?? string.Empty) +
                        ":" + placement.LineNumber + " @" + placement.TrackPosition +
                        "m] 停車場リストから stationKey を一意に解決できません: " +
                        placement.StationKey);
                continue;
            }

            var stop = new BveRouteTimetableStop
            {
                StationIndex = Stops.Count,
                StationName = definition.Name,
                StationKey = definition.Key,
                TrackPosition = placement.TrackPosition,
                DoorDirection = placement.DoorDirection,
                RearStopMarginM = placement.RearStopMarginM,
                ForwardStopMarginM = placement.ForwardStopMarginM,
                IsStationListStop = true,
                IsPassThrough = definition.IsPassThrough,
                IsTerminal = definition.IsTerminal,
                HasArrivalTime = definition.HasArrivalTime,
                ArrivalTimeHours = definition.ArrivalTimeHours,
                HasPreciseArrivalTime = definition.HasArrivalTime,
                ArrivalTimeSecondsOfDay = definition.ArrivalTimeSecondsOfDay,
                HasDepartureTime = definition.HasDepartureTime,
                DepartureTimeHours = definition.DepartureTimeHours,
                HasPreciseDepartureTime = definition.HasDepartureTime,
                DepartureTimeSecondsOfDay = definition.DepartureTimeSecondsOfDay,
                HasStoppageTime = definition.HasStoppageTime,
                StoppageTimeSeconds = definition.StoppageTimeSeconds,
                HasDefaultTime = definition.HasDefaultTime,
                DefaultTimeHours = definition.DefaultTimeHours,
                HasSignalFlag = definition.HasSignalFlag,
                SignalFlag = definition.SignalFlag,
                HasAlightingTime = definition.HasAlightingTime,
                AlightingTimeSeconds = definition.AlightingTimeSeconds,
                HasPassengers = definition.HasPassengers,
                Passengers = definition.Passengers,
                ArrivalSoundKey = definition.ArrivalSoundKey,
                DepartureSoundKey = definition.DepartureSoundKey,
                HasDoorReopen = definition.HasDoorReopen,
                DoorReopen = definition.DoorReopen,
                HasStuckInDoor = definition.HasStuckInDoor,
                StuckInDoorSeconds = definition.StuckInDoorSeconds
            };
            Stops.Add(stop);
            added.Add(stop);

            if (stop.HasDepartureTime &&
                (!HasFirstDepartureTime ||
                 stop.TrackPosition < FirstDepartureTrackPosition))
            {
                HasFirstDepartureTime = true;
                FirstDepartureTimeHours = stop.DepartureTimeHours;
                FirstDepartureTrackPosition = stop.TrackPosition;
                FirstDepartureStationIndex = stop.StationIndex;
            }
        }

        if (HasFirstDepartureTime && Diagnostics != null)
            Diagnostics.RemoveAll(delegate(string message)
            {
                return message != null &&
                    message.Contains("対応形式の DepartureTime(...) がありません");
            });
        return added;
    }

    public BveRouteTimetableStop FindNextStop(
        double trackPosition, int travelDirection)
    {
        BveRouteTimetableStop selected = null;
        for (int i = 0; i < Stops.Count; i++)
        {
            BveRouteTimetableStop candidate = Stops[i];
            // A Station(...) command or Station[key].Put entry is a
            // route station even when its timetable times are intentionally
            // omitted. Do not hide such stations from the next-station HUD.
            // Pass-through stations are also useful timetable entries; the
            // stop-control runtime independently excludes them from stopping.
            if (candidate == null)
                continue;

            if (travelDirection >= 0)
            {
                if (candidate.TrackPosition < trackPosition) continue;
                if (selected == null ||
                    candidate.TrackPosition < selected.TrackPosition)
                    selected = candidate;
            }
            else
            {
                if (candidate.TrackPosition > trackPosition) continue;
                if (selected == null ||
                    candidate.TrackPosition > selected.TrackPosition)
                    selected = candidate;
            }
        }
        return selected;
    }
}

public static class BveRouteTimetableParser
{
    /// <summary>
    /// Returns actual-minus-scheduled time in seconds, using the nearest
    /// 24-hour interpretation so a midnight crossing is handled correctly.
    /// Positive values mean late; negative values mean early.
    /// </summary>
    public static double GetScheduleDeviationSeconds(
        float actualTimeHours, float scheduledTimeHours)
    {
        if (float.IsNaN(actualTimeHours) || float.IsInfinity(actualTimeHours) ||
            float.IsNaN(scheduledTimeHours) || float.IsInfinity(scheduledTimeHours))
            return 0.0;

        double difference = (actualTimeHours - scheduledTimeHours) * 3600.0;
        while (difference > 12.0 * 3600.0) difference -= 24.0 * 3600.0;
        while (difference < -12.0 * 3600.0) difference += 24.0 * 3600.0;
        return difference;
    }

    public static BveRouteTimetable Parse(BveRouteDocument document)
    {
        var result = new BveRouteTimetable();
        if (document == null)
        {
            result.Diagnostics.Add("時刻表解析の対象となる路線データがありません。");
            return result;
        }

        BveRouteTimetableStop currentStop = null;
        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null || string.IsNullOrEmpty(command.RawStatement))
                continue;

            int stationIndex;
            if (TryReadStationIndex(command.RawStatement, out stationIndex))
                currentStop = FindOrCreateStop(result, stationIndex,
                    command.TrackPosition);

            if (currentStop == null)
                continue;

            string stationName;
            if (TryReadStringArgument(command.RawStatement, "Name",
                out stationName))
                currentStop.StationName = stationName;

            string timeArguments;
            if (TryReadTimeArguments(command.RawStatement, "ArrivalTime",
                out timeArguments))
            {
                float arrivalHours;
                if (TryParseTime(timeArguments, out arrivalHours))
                {
                    currentStop.HasArrivalTime = true;
                    currentStop.ArrivalTimeHours = arrivalHours;
                }
                else
                    AddInvalidTimeDiagnostic(result, command, "到着");
            }

            if (TryReadTimeArguments(command.RawStatement, "DepartureTime",
                out timeArguments))
            {
                float departureHours;
                if (TryParseTime(timeArguments, out departureHours))
                {
                    currentStop.HasDepartureTime = true;
                    currentStop.DepartureTimeHours = departureHours;
                }
                else
                    AddInvalidTimeDiagnostic(result, command, "発車");
            }
        }

        for (int i = 0; i < result.Stops.Count; i++)
        {
            BveRouteTimetableStop stop = result.Stops[i];
            if (!stop.HasDepartureTime) continue;
            if (!result.HasFirstDepartureTime ||
                stop.TrackPosition < result.FirstDepartureTrackPosition)
            {
                result.HasFirstDepartureTime = true;
                result.FirstDepartureTimeHours = stop.DepartureTimeHours;
                result.FirstDepartureTrackPosition = stop.TrackPosition;
                result.FirstDepartureStationIndex = stop.StationIndex;
            }
        }

        if (!result.HasFirstDepartureTime)
            result.Diagnostics.Add("路線内に対応形式の DepartureTime(...) がありません。手動設定時刻を使用します。");
        return result;
    }

    private static BveRouteTimetableStop FindOrCreateStop(
        BveRouteTimetable timetable, int stationIndex, double trackPosition)
    {
        for (int i = 0; i < timetable.Stops.Count; i++)
        {
            if (timetable.Stops[i].StationIndex == stationIndex)
            {
                timetable.Stops[i].TrackPosition = trackPosition;
                return timetable.Stops[i];
            }
        }

        var stop = new BveRouteTimetableStop();
        stop.StationIndex = stationIndex;
        stop.TrackPosition = trackPosition;
        timetable.Stops.Add(stop);
        return stop;
    }

    private static void AddInvalidTimeDiagnostic(
        BveRouteTimetable timetable, BveRouteCommand command, string kind)
    {
        timetable.Diagnostics.Add(kind + "時刻を解析できません: " +
            command.SourcePath + ":" + command.LineNumber);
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

    private static bool TryReadStringArgument(
        string raw, string commandName, out string argument)
    {
        argument = string.Empty;
        string value = (raw ?? string.Empty).Trim();
        int command = value.IndexOf(commandName + "(",
            StringComparison.OrdinalIgnoreCase);
        if (command < 0) return false;
        int open = value.IndexOf('(', command);
        int close = value.IndexOf(')', open + 1);
        if (open < 0 || close < 0) return false;
        argument = value.Substring(open + 1, close - open - 1).Trim();
        if (argument.Length >= 2 &&
            ((argument[0] == '"' && argument[argument.Length - 1] == '"') ||
             (argument[0] == '\'' && argument[argument.Length - 1] == '\'')))
            argument = argument.Substring(1, argument.Length - 2);
        argument = argument.Replace("\"\"", "\"");
        return argument.Length > 0;
    }

    private static bool TryReadTimeArguments(
        string raw, string commandName, out string timeArguments)
    {
        timeArguments = string.Empty;
        string value = (raw ?? string.Empty).Trim();
        int command = value.IndexOf(commandName + "(",
            StringComparison.OrdinalIgnoreCase);
        if (command < 0) return false;
        int open = value.IndexOf('(', command);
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
                decimalHours < 0.0 || decimalHours > float.MaxValue)
                return false;
            hours = (float)decimalHours;
            return !float.IsNaN(hours) && !float.IsInfinity(hours);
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
        if (hour < 0 || minute < 0 || minute > 59 ||
            second < 0 || second > 59)
            return false;
        // BVE service-day times may use 24:xx and later to indicate the
        // chronological day after midnight; do not fold them into 0:xx.
        hours = hour + minute / 60f + second / 3600f;
        return !float.IsNaN(hours) && !float.IsInfinity(hours);
    }
}
