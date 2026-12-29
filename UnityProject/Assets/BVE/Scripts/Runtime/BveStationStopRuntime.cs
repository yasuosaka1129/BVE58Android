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
    /// <summary>
    /// Signed distance to the next stop target in the direction of
    /// travel: s = (target - current) * direction. Positive means the
    /// target is still ahead, negative means it has been passed.
    /// Unlike DistanceToNextStopMeters this is not clamped to zero
    /// inside the tolerance or after an overshoot, so the stop
    /// position bar can show where in (or past) the range the train
    /// is. Zero when there is no next stop.
    /// </summary>
    public double SignedDistanceToNextStopMeters { get; private set; }
    /// <summary>
    /// Stop tolerance interval expressed in the same signed s
    /// coordinate as SignedDistanceToNextStopMeters, so
    /// Min &lt;= s &lt;= Max is exactly IsWithinStopTolerance. The
    /// authored range is [TrackPosition + RearStopMarginM,
    /// TrackPosition + ForwardStopMarginM] (Station.Put margin1
    /// &lt;= 0, margin2 &gt;= 0); converting to s flips it with the
    /// travel direction: forward s in [-Forward, -Rear], reverse
    /// s in [Rear, Forward].
    /// </summary>
    public double NextStopToleranceMinSignedMeters { get; private set; }
    public double NextStopToleranceMaxSignedMeters { get; private set; }

    internal static void SignedToleranceInterval(
        BveRouteTimetableStop stop, int travelDirection,
        out double minSignedMeters, out double maxSignedMeters)
    {
        if (stop == null)
        {
            minSignedMeters = 0.0;
            maxSignedMeters = 0.0;
            return;
        }
        if (travelDirection < 0)
        {
            minSignedMeters = stop.RearStopMarginM;
            maxSignedMeters = stop.ForwardStopMarginM;
        }
        else
        {
            minSignedMeters = -stop.ForwardStopMarginM;
            maxSignedMeters = -stop.RearStopMarginM;
        }
    }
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
        double selectedSignedDistance = 0.0;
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

            double signedDistance =
                (candidate.TrackPosition - trackPosition) * travelDirection;
            double distance = signedDistance;
            if (distance < -PositionToleranceMeters && !insideTolerance)
                continue;
            if (insideTolerance || distance < 0.0)
                distance = 0.0;

            if (selected == null || distance < selectedDistance)
            {
                selected = candidate;
                selectedDistance = distance;
                selectedSignedDistance = signedDistance;
                selectedInsideTolerance = insideTolerance;
            }
        }

        NextStop = selected;
        DistanceToNextStopMeters = selected == null ? 0.0 : selectedDistance;
        SignedDistanceToNextStopMeters =
            selected == null ? 0.0 : selectedSignedDistance;
        double toleranceMin, toleranceMax;
        SignedToleranceInterval(selected, travelDirection,
            out toleranceMin, out toleranceMax);
        NextStopToleranceMinSignedMeters = toleranceMin;
        NextStopToleranceMaxSignedMeters = toleranceMax;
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
        SignedDistanceToNextStopMeters = 0.0;
        NextStopToleranceMinSignedMeters = 0.0;
        NextStopToleranceMaxSignedMeters = 0.0;
        IsWithinStopTolerance = false;
        IsStoppedAtStop = false;
        DwellElapsedSeconds = 0.0;
        RemainingDwellSeconds = 0.0;
    }
}
