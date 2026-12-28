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
        get { return IsEmergencyBrakeLatched || IsPatternBrakeActive || IsConfirmRequired; }
    }
    public bool IsPowerCutActive { get { return IsBrakeInterventionActive; } }
    public bool HasSpeedPattern { get; private set; }
    public double TargetSpeedKph { get; private set; }
    public double DistanceToTargetM { get; private set; }
    public double PermittedSpeedKph { get; private set; }
    public int RouteBeaconCount { get; private set; }
    public bool HasRouteSpeedLimit { get; private set; }
    public double RouteSpeedLimitKph { get; private set; }
    public bool IsOverspeedWarning { get; private set; }
    public bool IsConfirmRequired { get; private set; }
    public double CheckSpeedKph { get; private set; }
    public int CurrentSignalIndex { get; set; }
    private double lastSpeedKph;
    public int LastRouteBeaconType { get; private set; }
    public int LastRouteBeaconSection { get; private set; }
    public int LastRouteBeaconSendData { get; private set; }
    public event Action<int, int, int> RouteBeaconReceived;
    public string Status
    {
        get
        {
            if (Mode == BveAtsMode.Disabled) return "ATS: 切";
            string limit = HasRouteSpeedLimit
                ? RouteSpeedLimitKph.ToString("0") + "km/h" : "--";
            string check = CheckSpeedKph > 0.0
                ? CheckSpeedKph.ToString("0") + "km/h" : "--";
            string state = IsEmergencyBrakeLatched ? "非常制動(停止後復帰)"
                : IsConfirmRequired ? "確認要求"
                : IsOverspeedWarning ? "制限超過警告"
                : IsPatternBrakeActive ? "パターン制動" : "正常";
            return "ATS: 制限" + limit + " 照査" + check +
                " 信号idx" + CurrentSignalIndex + " " + state +
                " 地上子" + LastRouteBeaconType + "/" +
                LastRouteBeaconSendData;
        }
    }

    public BveAtsRuntime()
    {
        Mode = BveAtsMode.AtsSx;
        CurrentSignalIndex = -1;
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
        if (Mode != BveAtsMode.Disabled)
        {
            // Hankyu ATS ground beacons (authored comments in _ats.txt):
            // 10=A marker, 11=S marker (stop-signal check), 17=speed
            // check with sendData 1=80, 2=70, 3=50, 5/6=20 km/h,
            // 0=release. Pattern beacons 15/16 have no authored target
            // speed, so they are recorded only, never guessed.
            if ((type == 10 || type == 11) &&
                SignalAspect == BveAtsSignalAspect.Stop)
                IsEmergencyBrakeLatched = true;
            else if (type == 17)
            {
                double check = sendData == 1 ? 80.0
                    : sendData == 2 ? 70.0
                    : sendData == 3 ? 50.0
                    : (sendData == 5 || sendData == 6) ? 20.0 : 0.0;
                CheckSpeedKph = check;
                if (check > 0.0 && lastSpeedKph > check + OverspeedToleranceKph)
                    IsConfirmRequired = true;
            }
        }
        Action<int, int, int> handler = RouteBeaconReceived;
        if (handler != null)
            handler(type, section, sendData);
        return true;
    }

    public bool SetRouteSpeedLimit(double speedKph)
    {
        if (!IsFinite(speedKph) || speedKph < 0.0) return false;
        HasRouteSpeedLimit = speedKph > 0.01;
        RouteSpeedLimitKph = speedKph;
        return true;
    }

    public bool ClearRouteSpeedLimit()
    {
        HasRouteSpeedLimit = false;
        RouteSpeedLimitKph = 0.0;
        IsOverspeedWarning = false;
        return true;
    }

    /// <summary>Driver confirmation (確認 button / key).</summary>
    public bool Confirm()
    {
        if (!IsConfirmRequired) return false;
        IsConfirmRequired = false;
        return true;
    }

    /// <summary>
    /// Panel2 ats values whose meaning is determined from authored data:
    /// ats35=confirmation lamp, ats36=shunting lamp (never lit here),
    /// ats55=speed gauge (km/h). Other numbers differ per vehicle/DLL
    /// and are deliberately not guessed.
    /// </summary>
    public bool TryGetPanelValue(int index, out double value)
    {
        value = 0.0;
        if (index == 35) { value = IsConfirmRequired ? 1.0 : 0.0; return true; }
        if (index == 36) { value = 0.0; return true; }
        if (index == 55) { value = lastSpeedKph; return true; }
        return false;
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

        lastSpeedKph = speedMps * 3.6;
        IsOverspeedWarning = Mode != BveAtsMode.Disabled &&
            HasRouteSpeedLimit &&
            lastSpeedKph > RouteSpeedLimitKph + OverspeedToleranceKph;
        if (CheckSpeedKph > 0.0 &&
            lastSpeedKph > CheckSpeedKph + 10.0 && !IsConfirmRequired)
            IsConfirmRequired = true;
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
        if (!IsFinite(speedMps) || speedMps > MinimumResetSpeedMps)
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
