using System;

/// <summary>
/// Platform-independent ATS safety core. It never loads or executes a Windows
/// ATS DLL. Route/beacon code supplies signal and pattern information through
/// this API; the vehicle runtime applies the resulting brake/power override.
/// </summary>
public enum BveAtsMode
{
    Disabled,
    AtsSx,
    AtsP
}

public enum BveAtsSignalAspect
{
    Unknown,
    Clear,
    Caution,
    Stop
}

public sealed class BveAtsRuntime
{
    private const double OverspeedToleranceKph = 1.0;
    private const double MinimumResetSpeedMps = 0.05;

    public BveAtsMode Mode { get; private set; }
    public BveAtsSignalAspect SignalAspect { get; private set; }
    public bool IsEmergencyBrakeLatched { get; private set; }
    public bool IsPatternBrakeActive { get; private set; }
    public bool IsBrakeInterventionActive
    {
        get { return IsEmergencyBrakeLatched || IsPatternBrakeActive; }
    }
    public bool IsPowerCutActive { get { return IsBrakeInterventionActive; } }
    public bool HasSpeedPattern { get; private set; }
    public double TargetSpeedKph { get; private set; }
    public double DistanceToTargetM { get; private set; }
    public double PermittedSpeedKph { get; private set; }
    public int RouteBeaconCount { get; private set; }
    public int LastRouteBeaconType { get; private set; }
    public int LastRouteBeaconSection { get; private set; }
    public int LastRouteBeaconSendData { get; private set; }
    public event Action<int, int, int> RouteBeaconReceived;
    public string Status
    {
        get
        {
            if (IsEmergencyBrakeLatched) return "ATS-Sx: 非常制動";
            if (Mode == BveAtsMode.Disabled) return "ATS: 切";
            if (IsPatternBrakeActive) return "ATS-P: パターン超過・制動";
            if (Mode == BveAtsMode.AtsP && HasSpeedPattern)
                return "ATS-P: 許容 " + PermittedSpeedKph.ToString("0.0") + " km/h";
            if (Mode == BveAtsMode.AtsSx && SignalAspect == BveAtsSignalAspect.Stop)
                return "ATS-Sx: 停止信号";
            return Mode == BveAtsMode.AtsSx ? "ATS-Sx: 待機" : "ATS-P: 待機";
        }
    }

    public BveAtsRuntime()
    {
        Mode = BveAtsMode.Disabled;
        SignalAspect = BveAtsSignalAspect.Unknown;
        TargetSpeedKph = 0.0;
        DistanceToTargetM = 0.0;
        PermittedSpeedKph = 0.0;
    }

    public void SetMode(BveAtsMode mode)
    {
        if (!Enum.IsDefined(typeof(BveAtsMode), mode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        Mode = mode;
        IsPatternBrakeActive = false;
        HasSpeedPattern = false;
        PermittedSpeedKph = 0.0;
        // A tripped ATS-Sx remains latched until a valid reset, even if the
        // display mode is changed. This prevents mode switching from releasing it.
    }

    public bool SetSignalAspect(BveAtsSignalAspect aspect)
    {
        if (!Enum.IsDefined(typeof(BveAtsSignalAspect), aspect))
            return false;
        SignalAspect = aspect;
        return true;
    }

    /// <summary>
    /// Called by the route beacon interpreter when an ATS-Sx stop-signal
    /// beacon is passed. Clear/unknown signals never cause a trip.
    /// </summary>
    public bool NotifyStopSignalBeacon()
    {
        if (Mode != BveAtsMode.AtsSx || SignalAspect != BveAtsSignalAspect.Stop)
            return false;
        IsEmergencyBrakeLatched = true;
        IsPatternBrakeActive = false;
        return true;
    }

    /// <summary>
    /// Delivers the exact data from a BVE Beacon.Put event. Beacon type
    /// meanings are vehicle/plugin-specific, so this method records and
    /// forwards the values without inventing a type-to-ATS mapping.
    /// </summary>
    public bool NotifyRouteBeacon(int type, int section, int sendData)
    {
        LastRouteBeaconType = type;
        LastRouteBeaconSection = section;
        LastRouteBeaconSendData = sendData;
        RouteBeaconCount++;
        Action<int, int, int> handler = RouteBeaconReceived;
        if (handler != null)
            handler(type, section, sendData);
        return true;
    }

    /// <summary>
    /// Supplies an ATS-P target speed and distance from the train to that
    /// target. A target speed of zero represents a stop target.
    /// </summary>
    public bool SetSpeedPattern(double targetSpeedKph, double distanceMeters)
    {
        if (!IsFinite(targetSpeedKph) || targetSpeedKph < 0.0 ||
            !IsFinite(distanceMeters) || distanceMeters < 0.0)
            return false;
        TargetSpeedKph = targetSpeedKph;
        DistanceToTargetM = distanceMeters;
        HasSpeedPattern = true;
        return true;
    }

    public void ClearSpeedPattern()
    {
        HasSpeedPattern = false;
        IsPatternBrakeActive = false;
        PermittedSpeedKph = 0.0;
    }

    /// <summary>
    /// Recalculates the ATS-P braking pattern from the supplied available
    /// deceleration. Values are in m/s and m/s^2; output is km/h.
    /// </summary>
    public void Update(double speedMps, double availableDecelerationMps2)
    {
        if (!IsFinite(speedMps) || speedMps < 0.0 ||
            !IsFinite(availableDecelerationMps2) || availableDecelerationMps2 <= 0.0)
        {
            IsPatternBrakeActive = false;
            return;
        }

        if (Mode != BveAtsMode.AtsP || !HasSpeedPattern)
        {
            IsPatternBrakeActive = false;
            return;
        }

        double targetMps = TargetSpeedKph / 3.6;
        double permittedMps = Math.Sqrt(
            targetMps * targetMps +
            2.0 * availableDecelerationMps2 * DistanceToTargetM);
        PermittedSpeedKph = permittedMps * 3.6;
        IsPatternBrakeActive =
            speedMps * 3.6 > PermittedSpeedKph + OverspeedToleranceKph;
    }

    /// <summary>
    /// A latched ATS-Sx trip can only be reset at standstill and after the
    /// signal has returned to Clear. ATS-P pattern braking is released by
    /// returning below the permitted speed, not by a manual reset.
    /// </summary>
    public bool TryReset(double speedMps)
    {
        if (!IsFinite(speedMps) || speedMps > MinimumResetSpeedMps ||
            SignalAspect != BveAtsSignalAspect.Clear)
            return false;
        IsEmergencyBrakeLatched = false;
        IsPatternBrakeActive = false;
        return true;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
