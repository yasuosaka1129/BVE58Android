using System;

/// <summary>Door leaf state for the consist.</summary>
public enum BveDoorState
{
    Closed,
    Opening,
    Open,
    Closing
}

/// <summary>
/// Passenger-door operation for station stops. Doors open automatically
/// when the train stops within a station's stop tolerance, stay open
/// for the scheduled dwell, and start closing early enough to be shut
/// by the departure time; the driver can also toggle them manually
/// while stopped. Power is inhibited until the doors are fully closed.
/// This is a logic-only component: the vehicle controller feeds it
/// station-stop telemetry and plays the [Door] sounds it requests.
/// </summary>
public sealed class BveDoorRuntime
{
    // Only [Door] CloseTime is authored. Opening time and an
    // auto-close margin are not in the source files, so opening is
    // instant and closing starts exactly CloseTime before departure
    // (shut at the departure time). A missing CloseTime means zero
    // closing time, not an estimated default.
    private double closeTravelSeconds;
    private const double openTravelSeconds = 0.0;
    private double travelElapsedSeconds;
    private bool manualOpenRequested;
    private bool manualCloseRequested;
    // The stop whose automatic opening has already been served, so a
    // manual or automatic close at the same stop does not reopen.
    private BveRouteTimetableStop servedStop;
    private bool openSoundPending;
    private bool closeSoundPending;

    public BveDoorState State { get; private set; }
    /// <summary>Open side relative to travel: -1 left, 1 right, 0 none.</summary>
    public int OpenSide { get; private set; }
    /// <summary>Station name the doors are open for, if any.</summary>
    public string StationName { get; private set; }
    /// <summary>True unless the doors are fully closed (power interlock).</summary>
    public bool IsNotFullyClosed
    {
        get { return State != BveDoorState.Closed; }
    }
    public bool IsOpen
    {
        get { return State == BveDoorState.Open; }
    }

    public void Configure(double doorCloseTimeSeconds)
    {
        closeTravelSeconds = doorCloseTimeSeconds > 0.0 &&
                !double.IsNaN(doorCloseTimeSeconds) &&
                !double.IsInfinity(doorCloseTimeSeconds)
            ? doorCloseTimeSeconds : 0.0;
        Reset();
    }

    public void Reset()
    {
        State = BveDoorState.Closed;
        OpenSide = 0;
        StationName = null;
        travelElapsedSeconds = 0.0;
        manualOpenRequested = false;
        manualCloseRequested = false;
        servedStop = null;
        openSoundPending = false;
        closeSoundPending = false;
    }

    /// <summary>Driver door button: open when closed, close otherwise.</summary>
    public void RequestToggle()
    {
        if (State == BveDoorState.Closed ||
            State == BveDoorState.Closing)
            manualOpenRequested = true;
        else
            manualCloseRequested = true;
    }

    /// <summary>
    /// Advances door state. <paramref name="stop"/> is the next/current
    /// timetable stop, <paramref name="isStoppedAtStop"/> reports the
    /// train stopped inside its tolerance, and
    /// <paramref name="remainingDwellSeconds"/> counts down to the
    /// scheduled departure while stopped there.
    /// </summary>
    public void Update(
        double deltaTimeSeconds,
        double speedMetersPerSecond,
        BveRouteTimetableStop stop,
        bool isStoppedAtStop,
        double remainingDwellSeconds,
        int travelDirection)
    {
        if (double.IsNaN(deltaTimeSeconds) ||
            double.IsInfinity(deltaTimeSeconds) ||
            deltaTimeSeconds < 0.0 || deltaTimeSeconds > 1.0)
            return;
        // Standstill state threshold (operational, not performance).
        bool stopped = Math.Abs(speedMetersPerSecond) <= 0.05;

        if (State == BveDoorState.Opening ||
            State == BveDoorState.Closing)
        {
            travelElapsedSeconds += deltaTimeSeconds;
            double travel = State == BveDoorState.Opening
                ? openTravelSeconds : closeTravelSeconds;
            if (travelElapsedSeconds >= travel)
            {
                travelElapsedSeconds = 0.0;
                if (State == BveDoorState.Opening)
                {
                    State = BveDoorState.Open;
                }
                else
                {
                    State = BveDoorState.Closed;
                    OpenSide = 0;
                    StationName = null;
                }
            }
        }

        if (manualCloseRequested)
        {
            manualCloseRequested = false;
            if (State == BveDoorState.Open ||
                State == BveDoorState.Opening)
                BeginClosing();
            return;
        }

        if (manualOpenRequested)
        {
            manualOpenRequested = false;
            // Manual opening is only possible at a standstill. The side
            // follows the current stop when stopped at one; otherwise
            // the upcoming stop's side is used so the button still works
            // after an over/under-run stop.
            if (stopped && State != BveDoorState.Open &&
                State != BveDoorState.Opening)
            {
                int side = ResolveSide(stop, travelDirection);
                BeginOpening(side, stop);
                if (isStoppedAtStop)
                    servedStop = stop;
            }
            return;
        }

        if (State == BveDoorState.Closed)
        {
            // Automatic opening on arrival at a booked stop. A stop
            // already served (doors closed again there) is not reopened
            // until the train reaches a different stop.
            if (isStoppedAtStop && stop != null && !stop.IsPassThrough &&
                !object.ReferenceEquals(servedStop, stop))
            {
                servedStop = stop;
                BeginOpening(ResolveSide(stop, travelDirection), stop);
            }
            return;
        }

        if (State == BveDoorState.Open)
        {
            // Automatic closing so the doors are shut by departure.
            // Terminal stops keep the doors open until the driver
            // closes them; a zero dwell (no booked departure) also
            // waits for the driver instead of closing immediately.
            if (isStoppedAtStop && stop != null && !stop.IsTerminal &&
                stop.DwellSeconds > 0.0 &&
                remainingDwellSeconds <= closeTravelSeconds)
                BeginClosing();
        }
    }

    /// <summary>
    /// Consumes a pending door-sound request. Returns true once per
    /// opening/closing with the side the sound should play for.
    /// </summary>
    public bool TryConsumeSoundRequest(out bool opening, out int side)
    {
        opening = false;
        side = OpenSide;
        if (openSoundPending)
        {
            openSoundPending = false;
            opening = true;
            return true;
        }
        if (closeSoundPending)
        {
            closeSoundPending = false;
            opening = false;
            return true;
        }
        return false;
    }

    /// <summary>Diagnostic line for the HUD.</summary>
    public string StatusText
    {
        get
        {
            string stateText;
            switch (State)
            {
                case BveDoorState.Open: stateText = "開"; break;
                case BveDoorState.Opening: stateText = "開動作中"; break;
                case BveDoorState.Closing: stateText = "閉動作中"; break;
                default: stateText = "閉"; break;
            }
            string sideText = OpenSide < 0 ? "左" :
                (OpenSide > 0 ? "右" : string.Empty);
            string text = "ドア: " + stateText;
            if (sideText.Length > 0 && State != BveDoorState.Closed)
                text += "(" + sideText + ")";
            if (!string.IsNullOrEmpty(StationName) &&
                State != BveDoorState.Closed)
                text += " " + StationName;
            if (IsNotFullyClosed)
                text += " 力行不可";
            return text;
        }
    }

    private void BeginOpening(int side, BveRouteTimetableStop stop)
    {
        State = openTravelSeconds <= 0.0
            ? BveDoorState.Open : BveDoorState.Opening;
        OpenSide = side == 0 ? -1 : side;
        StationName = stop == null ? null : stop.StationName;
        travelElapsedSeconds = 0.0;
        openSoundPending = true;
    }

    private void BeginClosing()
    {
        travelElapsedSeconds = 0.0;
        closeSoundPending = true;
        if (closeTravelSeconds <= 0.0)
        {
            State = BveDoorState.Closed;
            OpenSide = 0;
            StationName = null;
        }
        else
            State = BveDoorState.Closing;
    }

    private static int ResolveSide(
        BveRouteTimetableStop stop, int travelDirection)
    {
        // Station.Put door: -1 opens on the left and 1 on the right in
        // the direction of increasing track position; travelling the
        // other way flips the side relative to the train.
        int door = stop == null ? -1 : stop.DoorDirection;
        if (door != -1 && door != 1)
            door = -1;
        return travelDirection < 0 ? -door : door;
    }
}
