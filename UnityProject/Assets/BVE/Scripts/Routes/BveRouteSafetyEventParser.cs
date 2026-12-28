using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// A route-side event that is evaluated when the train reaches its track position.
/// </summary>
[Serializable]
public sealed class BveRouteSafetyEvent
{
    public double TrackPosition;
    public int LineNumber;
    public string SourcePath;
    public string CommandName;
    public int Type;
    public int Section;
    public int SendData;
    public List<int> SignalAspectIndexes = new List<int>();
    public List<double?> SignalSpeedLimitsKph = new List<double?>();
    public double SpeedLimitKph;
}

/// <summary>
/// Parsed route events used by the safety/signal runtime. This class preserves
/// the values from the map file and intentionally does not guess beacon type
/// meanings or signal aspect names.
/// </summary>
[Serializable]
public sealed class BveRouteSafetyEventCatalog
{
    public string SourcePath;
    public List<BveRouteSafetyEvent> Events = new List<BveRouteSafetyEvent>();
    public List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Extracts Beacon.Put, Section.Begin and Section.SetSpeedLimit commands from
/// a syntax timeline. Events remain in distance/source order.
/// </summary>
public static class BveRouteSafetyEventParser
{
    public static BveRouteSafetyEventCatalog Parse(BveRouteTimeline timeline)
    {
        var result = new BveRouteSafetyEventCatalog
        {
            SourcePath = timeline == null ? string.Empty : timeline.SourcePath
        };
        if (timeline == null || timeline.Positions == null)
        {
            result.Diagnostics.Add("路線タイムラインがありません。");
            return result;
        }

        for (int p = 0; p < timeline.Positions.Count; p++)
        {
            BveRoutePositionGroup group = timeline.Positions[p];
            if (group == null || group.Commands == null) continue;
            for (int c = 0; c < group.Commands.Count; c++)
            {
                BveRouteCommand command = group.Commands[c];
                if (command == null) continue;
                string name = command.CommandName ?? string.Empty;
                if (EqualsName(name, "Beacon.Put"))
                {
                    BveRouteSafetyEvent beacon = ParseBeacon(command, result.Diagnostics);
                    if (beacon != null) result.Events.Add(beacon);
                }
                else if (EqualsName(name, "Section.Begin") ||
                    EqualsName(name, "Section.BeginNew"))
                {
                    BveRouteSafetyEvent section = ParseSectionBegin(command, result.Diagnostics);
                    if (section != null) result.Events.Add(section);
                }
                else if (EqualsName(name, "Section.SetSpeedLimit") ||
                    EqualsName(name, "Signal.SpeedLimit"))
                {
                    BveRouteSafetyEvent limits = ParseSpeedLimits(command, result.Diagnostics);
                    if (limits != null) result.Events.Add(limits);
                }
                else if (EqualsName(name, "SpeedLimit.Begin") ||
                    EqualsName(name, "SpeedLimit.End"))
                {
                    BveRouteSafetyEvent limit = ParseSpeedLimitBeginEnd(
                        command, name, result.Diagnostics);
                    if (limit != null) result.Events.Add(limit);
                }
            }
        }
        return result;
    }

    private static BveRouteSafetyEvent ParseBeacon(
        BveRouteCommand command, List<string> diagnostics)
    {
        int type, section, data;
        if (!HasArguments(command, 3) ||
            !TryReadInt(command.Arguments[0], out type) ||
            !TryReadInt(command.Arguments[1], out section) ||
            !TryReadInt(command.Arguments[2], out data) || type < 0)
        {
            AddDiagnostic(command, diagnostics,
                "Beacon.Put は type, section, sendData の整数3個が必要です。");
            return null;
        }
        return NewEvent(command, "Beacon.Put", type, section, data);
    }

    private static BveRouteSafetyEvent ParseSectionBegin(
        BveRouteCommand command, List<string> diagnostics)
    {
        if (!command.HasParentheses || command.Arguments == null ||
            command.Arguments.Count == 0)
        {
            AddDiagnostic(command, diagnostics,
                "Section.Begin は信号現示インデックスを1個以上指定してください。");
            return null;
        }

        var result = NewEvent(command, command.CommandName, 0, 0, 0);
        for (int i = 0; i < command.Arguments.Count; i++)
        {
            int aspect;
            if (!TryReadInt(command.Arguments[i], out aspect) || aspect < 0)
            {
                AddDiagnostic(command, diagnostics,
                    "Section.Begin の信号現示インデックスが不正です。");
                return null;
            }
            result.SignalAspectIndexes.Add(aspect);
        }
        return result;
    }

    private static BveRouteSafetyEvent ParseSpeedLimits(
        BveRouteCommand command, List<string> diagnostics)
    {
        if (!command.HasParentheses || command.Arguments == null ||
            command.Arguments.Count == 0)
        {
            AddDiagnostic(command, diagnostics,
                "Section.SetSpeedLimit は速度を1個以上指定してください。");
            return null;
        }

        var result = NewEvent(command, "Section.SetSpeedLimit", 0, 0, 0);
        for (int i = 0; i < command.Arguments.Count; i++)
        {
            string value = (command.Arguments[i] ?? string.Empty).Trim();
            if (value.Length == 0 || string.Equals(value, "null",
                StringComparison.OrdinalIgnoreCase))
            {
                result.SignalSpeedLimitsKph.Add(null);
                continue;
            }
            double speed;
            if (!double.TryParse(value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out speed) ||
                double.IsNaN(speed) || double.IsInfinity(speed) || speed < 0.0)
            {
                AddDiagnostic(command, diagnostics,
                    "Section.SetSpeedLimit の速度は0以上の数値または null が必要です。");
                return null;
            }
            result.SignalSpeedLimitsKph.Add(speed);
        }
        return result;
    }

    private static BveRouteSafetyEvent ParseSpeedLimitBeginEnd(
        BveRouteCommand command, string name, List<string> diagnostics)
    {
        bool isBegin = EqualsName(name, "SpeedLimit.Begin");
        double speed = 0.0;
        if (isBegin && (!HasArguments(command, 1) ||
            !double.TryParse((command.Arguments[0] ?? string.Empty).Trim(),
                NumberStyles.Float, CultureInfo.InvariantCulture, out speed) ||
            double.IsNaN(speed) || double.IsInfinity(speed) || speed < 0.0))
        {
            AddDiagnostic(command, diagnostics,
                "SpeedLimit.Begin は0以上の速度が必要です。");
            return null;
        }
        BveRouteSafetyEvent result = NewEvent(command,
            isBegin ? "SpeedLimit.Begin" : "SpeedLimit.End", 0, 0, 0);
        result.SpeedLimitKph = speed;
        return result;
    }

    private static BveRouteSafetyEvent NewEvent(
        BveRouteCommand command, string name, int type, int section, int data)
    {
        return new BveRouteSafetyEvent
        {
            TrackPosition = command.TrackPosition,
            LineNumber = command.LineNumber,
            SourcePath = command.SourcePath,
            CommandName = name,
            Type = type,
            Section = section,
            SendData = data
        };
    }

    private static bool HasArguments(BveRouteCommand command, int count)
    {
        return command != null && command.HasParentheses &&
            command.Arguments != null && command.Arguments.Count == count;
    }

    private static bool TryReadInt(string text, out int value)
    {
        return int.TryParse((text ?? string.Empty).Trim(),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool EqualsName(string left, string right)
    {
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static void AddDiagnostic(
        BveRouteCommand command, List<string> diagnostics, string message)
    {
        diagnostics.Add((command.SourcePath ?? string.Empty) + " 行 " +
            command.LineNumber.ToString(CultureInfo.InvariantCulture) + ": " + message);
    }
}

/// <summary>
/// Delivers route beacon events once as the train advances. It does not assign
/// meaning to beacon type numbers; the ATS implementation receives the exact
/// type, section and sendData values from the route.
/// </summary>
public sealed class BveRouteSafetyEventDispatcher
{
    private const double PositionTolerance = 1e-7;
    private readonly BveRouteSafetyEventCatalog catalog;
    private double lastTrackPosition;
    private bool hasLastTrackPosition;

    public BveRouteSafetyEventDispatcher(BveRouteSafetyEventCatalog catalog)
    {
        this.catalog = catalog;
        Reset();
    }

    public void Reset()
    {
        lastTrackPosition = 0.0;
        hasLastTrackPosition = false;
    }

    public int AdvanceTo(double trackPosition, BveAtsRuntime atsRuntime)
    {
        if (catalog == null || catalog.Events == null ||
            double.IsNaN(trackPosition) || double.IsInfinity(trackPosition) ||
            trackPosition < 0.0)
            return 0;

        int dispatched = 0;
        if (!hasLastTrackPosition)
        {
            // On initial attachment, only events at the train's exact
            // starting position are considered passed.
            int index = LowerBound(trackPosition - PositionTolerance);
            while (index < catalog.Events.Count)
            {
                BveRouteSafetyEvent routeEvent = catalog.Events[index];
                if (routeEvent == null)
                {
                    index++;
                    continue;
                }
                if (routeEvent.TrackPosition > trackPosition + PositionTolerance)
                    break;
                if (Math.Abs(routeEvent.TrackPosition - trackPosition) <= PositionTolerance)
                    dispatched += Dispatch(routeEvent, atsRuntime);
                index++;
            }
        }
        else if (trackPosition > lastTrackPosition + PositionTolerance)
        {
            // Forward travel: cross (previous, current].
            int index = UpperBound(lastTrackPosition + PositionTolerance);
            while (index < catalog.Events.Count)
            {
                BveRouteSafetyEvent routeEvent = catalog.Events[index];
                if (routeEvent == null)
                {
                    index++;
                    continue;
                }
                if (routeEvent.TrackPosition > trackPosition + PositionTolerance)
                    break;
                dispatched += Dispatch(routeEvent, atsRuntime);
                index++;
            }
        }
        else if (trackPosition < lastTrackPosition - PositionTolerance)
        {
            // Reverse travel: cross [current, previous) in reverse order.
            int index = LowerBound(lastTrackPosition - PositionTolerance) - 1;
            while (index >= 0)
            {
                BveRouteSafetyEvent routeEvent = catalog.Events[index];
                if (routeEvent == null)
                {
                    index--;
                    continue;
                }
                if (routeEvent.TrackPosition < trackPosition - PositionTolerance)
                    break;
                dispatched += Dispatch(routeEvent, atsRuntime);
                index--;
            }
        }

        lastTrackPosition = trackPosition;
        hasLastTrackPosition = true;
        return dispatched;
    }

    private int Dispatch(BveRouteSafetyEvent routeEvent, BveAtsRuntime atsRuntime)
    {
        if (routeEvent == null || atsRuntime == null)
            return 0;
        if (routeEvent.CommandName == "SpeedLimit.Begin")
            return atsRuntime.SetRouteSpeedLimit(routeEvent.SpeedLimitKph) ? 1 : 0;
        if (routeEvent.CommandName == "SpeedLimit.End")
            return atsRuntime.ClearRouteSpeedLimit() ? 1 : 0;
        if (routeEvent.CommandName != "Beacon.Put")
            return 0;
        return atsRuntime.NotifyRouteBeacon(
            routeEvent.Type, routeEvent.Section, routeEvent.SendData) ? 1 : 0;
    }

    private int LowerBound(double position)
    {
        int low = 0;
        int high = catalog.Events.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            BveRouteSafetyEvent routeEvent = catalog.Events[middle];
            double value = routeEvent == null
                ? double.NegativeInfinity : routeEvent.TrackPosition;
            if (value < position) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private int UpperBound(double position)
    {
        int low = 0;
        int high = catalog.Events.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            BveRouteSafetyEvent routeEvent = catalog.Events[middle];
            double value = routeEvent == null
                ? double.NegativeInfinity : routeEvent.TrackPosition;
            if (value <= position) low = middle + 1;
            else high = middle;
        }
        return low;
    }
}
