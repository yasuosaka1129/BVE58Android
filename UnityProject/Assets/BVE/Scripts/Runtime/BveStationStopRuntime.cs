using System;
using System.Collections.Generic;

/// <summary>
/// Runtime telemetry for the next operational station stop.
/// This component does not apply automatic braking or operate doors; it
/// reports the next stop, its tolerance interval and elapsed dwell time.
/// </summary>
public sealed class BveStationStopRuntime
{
    private const double PositionToleranceMeters = 1e-6;
    // Standstill state threshold (operational, not performance).
    private const double StoppedSpeedMetersPerSecond = 0.05;
    private const double DwellTimeToleranceSeconds = 1e-6;

    private readonly List<BveRouteTimetableStop> stops =
        new List<BveRouteTimetableStop>();

    private BveRouteTimetableStop dwellStop;

    public BveRouteTimetableStop NextStop { get; private set; }
    public bool HasNextStop { get { return NextStop != null; } }
    public double DistanceToNextStopMeters { get; private set; }
    public bool IsWithinStopTolerance { get; private set; }
    public bool IsStoppedAtStop { get; private set; }
    public double DwellElapsedSeconds { get; private set; }
    public double RemainingDwellSeconds { get; private set; }
    public bool CanDepart
    {
        get
        {
            return NextStop != null && IsStoppedAtStop &&
                !NextStop.IsTerminal &&
                RemainingDwellSeconds <= DwellTimeToleranceSeconds;
        }
    }

    public void Configure(IList<BveRouteTimetableStop> stationStops)
    {
        stops.Clear();
        if (stationStops != null)
        {
            for (int i = 0; i < stationStops.Count; i++)
            {
                BveRouteTimetableStop stop = stationStops[i];
                if (stop == null || stop.IsPassThrough ||
                    double.IsNaN(stop.TrackPosition) ||
                    double.IsInfinity(stop.TrackPosition) ||
                    double.IsNaN(stop.RearStopMarginM) ||
                    double.IsInfinity(stop.RearStopMarginM) ||
                    double.IsNaN(stop.ForwardStopMarginM) ||
                    double.IsInfinity(stop.ForwardStopMarginM) ||
                    stop.RearStopMarginM > 0.0 ||
                    stop.ForwardStopMarginM < 0.0)
                    continue;
                stops.Add(stop);
            }
        }
        ResetState();
    }

    /// <summary>
    /// Updates the next stop and dwell telemetry using the train's absolute
    /// route position. The stop tolerance is the Station.Put target plus its
    /// rear/forward margins; dwell advances only while stopped in that range.
    /// </summary>
    public void Update(
        double trackPosition,
        int travelDirection,
        double speedMetersPerSecond,
        double deltaTimeSeconds)
    {
        Update(trackPosition, travelDirection, speedMetersPerSecond,
            deltaTimeSeconds, -1.0);
    }

    /// <summary>
    /// As above, with the schedule clock [seconds of day; negative =
    /// unknown]. Remaining dwell is then measured to the authored
    /// departure time instead of elapsed stopped time, so an early
    /// arrival waits until departure and a late arrival can depart
    /// once the doors close.
    /// </summary>
    public void Update(
        double trackPosition,
        int travelDirection,
        double speedMetersPerSecond,
        double deltaTimeSeconds,
        double currentTimeSecondsOfDay)
    {
        if (double.IsNaN(trackPosition) || double.IsInfinity(trackPosition) ||
            (travelDirection != -1 && travelDirection != 1) ||
            double.IsNaN(speedMetersPerSecond) ||
            double.IsInfinity(speedMetersPerSecond) ||
            double.IsNaN(deltaTimeSeconds) ||
            double.IsInfinity(deltaTimeSeconds) ||
            deltaTimeSeconds < 0.0 || deltaTimeSeconds > 1.0)
        {
            ResetState();
            return;
        }

        BveRouteTimetableStop selected = null;
        double selectedDistance = double.PositiveInfinity;
        bool selectedInsideTolerance = false;
        for (int i = 0; i < stops.Count; i++)
        {
            BveRouteTimetableStop candidate = stops[i];
            if (candidate == null) continue;

            double lowerBound = candidate.TrackPosition +
                candidate.RearStopMarginM;
            double upperBound = candidate.TrackPosition +
                candidate.ForwardStopMarginM;
            bool insideTolerance =
                trackPosition >= lowerBound - PositionToleranceMeters &&
                trackPosition <= upperBound + PositionToleranceMeters;

            double distance = (candidate.TrackPosition - trackPosition) *
                travelDirection;
            if (distance < -PositionToleranceMeters && !insideTolerance)
                continue;
            if (insideTolerance || distance < 0.0)
                distance = 0.0;

            if (selected == null || distance < selectedDistance)
            {
                selected = candidate;
                selectedDistance = distance;
                selectedInsideTolerance = insideTolerance;
            }
        }

        NextStop = selected;
        DistanceToNextStopMeters = selected == null ? 0.0 : selectedDistance;
        IsWithinStopTolerance = selected != null && selectedInsideTolerance;
        IsStoppedAtStop = IsWithinStopTolerance &&
            Math.Abs(speedMetersPerSecond) <= StoppedSpeedMetersPerSecond;

        if (!object.ReferenceEquals(dwellStop, selected))
        {
            dwellStop = selected;
            DwellElapsedSeconds = 0.0;
        }

        if (IsStoppedAtStop)
            DwellElapsedSeconds += deltaTimeSeconds;
        else
            DwellElapsedSeconds = 0.0;

        double requiredDwell = selected == null ? 0.0 : selected.DwellSeconds;
        if (double.IsNaN(requiredDwell) || double.IsInfinity(requiredDwell) ||
            requiredDwell < 0.0)
            requiredDwell = 0.0;
        if (selected != null && IsStoppedAtStop &&
            selected.HasDepartureTime && currentTimeSecondsOfDay >= 0.0 &&
            !double.IsNaN(currentTimeSecondsOfDay) &&
            !double.IsInfinity(currentTimeSecondsOfDay))
        {
            double departure = selected.HasPreciseDepartureTime
                ? selected.DepartureTimeSecondsOfDay
                : selected.DepartureTimeHours * 3600.0;
            double remaining = departure - currentTimeSecondsOfDay;
            // Midnight rollover: keep the difference within +/-12 h.
            while (remaining < -43200.0) remaining += 86400.0;
            while (remaining >= 43200.0) remaining -= 86400.0;
            RemainingDwellSeconds = Math.Max(0.0, remaining);
        }
        else
        {
            RemainingDwellSeconds = selected == null
                ? 0.0 : Math.Max(0.0, requiredDwell - DwellElapsedSeconds);
        }
    }

    private void ResetState()
    {
        NextStop = null;
        dwellStop = null;
        DistanceToNextStopMeters = 0.0;
        IsWithinStopTolerance = false;
        IsStoppedAtStop = false;
        DwellElapsedSeconds = 0.0;
        RemainingDwellSeconds = 0.0;
    }
}
