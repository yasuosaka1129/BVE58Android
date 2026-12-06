using System;
using UnityEngine;

/// <summary>
/// Connects the deterministic motion core to a Unity vehicle transform.
/// Call Step from the host fixed-step loop after supplying controller notches.
/// The scenario launcher parses BVE performance tables, but curve selection
/// and applying sampled forces here are still pending.
/// </summary>
public sealed class BveVehicleRuntimeController : MonoBehaviour
{
    public BveTrackRailGeometry RailGeometry { get; private set; }
    public BveVehicleMotionConfig MotionConfig { get; private set; }
    public BveVehicleMotionState MotionState { get; private set; }
    public BveVehiclePose CurrentPose { get; private set; }
    public GameObject VehicleObject { get; private set; }
    public double RouteStartTrackPosition { get; private set; }
    public int PowerNotch { get; private set; }
    public int BrakeNotch { get; private set; }
    public int Direction { get; private set; }
    public int LastTravelDirection { get; private set; }
    public BVE.Unity.BveVehicleAudioRuntime AudioRuntime { get; private set; }

    public bool Initialize(
        GameObject vehicleObject,
        BveTrackRailGeometry railGeometry,
        double routeStartTrackPosition,
        BveVehicleMotionConfig motionConfig)
    {
        if (vehicleObject == null || railGeometry == null ||
            railGeometry.Samples == null || railGeometry.Samples.Count < 2 ||
            motionConfig == null || !IsFinite(routeStartTrackPosition) ||
            routeStartTrackPosition < railGeometry.Samples[0].TrackPosition ||
            routeStartTrackPosition > railGeometry.Samples[railGeometry.Samples.Count - 1].TrackPosition)
            return false;

        VehicleObject = vehicleObject;
        AudioRuntime = vehicleObject.GetComponent<BVE.Unity.BveVehicleAudioRuntime>();
        RailGeometry = railGeometry;
        RouteStartTrackPosition = routeStartTrackPosition;
        MotionConfig = motionConfig;
        MotionState = new BveVehicleMotionState
        {
            SpeedMps = 0.0,
            TrackDistanceM = 0.0
        };
        PowerNotch = 0;
        BrakeNotch = 0;
        Direction = 0;
        LastTravelDirection = 1;
        CurrentPose = null;
        return ApplyPose();
    }

    /// <summary>Sets normalized controller inputs; actual limits are clamped by the motion model.</summary>
    public void SetController(int powerNotch, int brakeNotch, int direction)
    {
        PowerNotch = powerNotch;
        BrakeNotch = brakeNotch;
        Direction = direction;
        if (direction == -1 || direction == 1)
            LastTravelDirection = direction;
    }

    /// <summary>Advances motion and updates the visible vehicle transform atomically.</summary>
    public bool Step(double deltaTimeSeconds, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (MotionState == null || MotionConfig == null ||
            RailGeometry == null || VehicleObject == null)
        {
            diagnostic = "車両ランタイムが初期化されていません。";
            return false;
        }

        BveVehicleMotionState nextState;
        if (!BveVehicleMotionModel.TryStep(
            MotionConfig, MotionState, PowerNotch, BrakeNotch,
            Direction, deltaTimeSeconds, out nextState, out diagnostic))
            return false;

        BveVehiclePose nextPose;
        if (!BveVehicleTrackPose.TryEvaluate(
            RailGeometry, RouteStartTrackPosition,
            nextState.TrackDistanceM, LastTravelDirection,
            out nextPose, out diagnostic))
            return false;

        // Commit simulation state only after the new track pose is valid.
        MotionState = nextState;
        CurrentPose = nextPose;
        VehicleObject.transform.position = ToUnity(nextPose.Position);
        VehicleObject.transform.rotation = Quaternion.LookRotation(
            ToUnity(nextPose.Forward), ToUnity(nextPose.Up));
        if (AudioRuntime != null)
            AudioRuntime.UpdateTrainState(
                (float)MotionState.SpeedMps, PowerNotch, BrakeNotch);
        return true;
    }

    /// <summary>Forwards the driver's horn button state to the attached audio runtime.</summary>
    public void SetHornHeld(bool held)
    {
        if (AudioRuntime != null)
            AudioRuntime.SetHornHeld(held);
    }

    private bool ApplyPose()
    {
        BveVehiclePose pose;
        string diagnostic;
        if (!BveVehicleTrackPose.TryEvaluate(
            RailGeometry, RouteStartTrackPosition, 0.0, 1,
            out pose, out diagnostic))
            return false;

        CurrentPose = pose;
        VehicleObject.transform.position = ToUnity(pose.Position);
        VehicleObject.transform.rotation = Quaternion.LookRotation(
            ToUnity(pose.Forward), ToUnity(pose.Up));
        return true;
    }

    private static Vector3 ToUnity(BveRouteVector3 value)
    {
        return new Vector3((float)value.X, (float)value.Y, (float)value.Z);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
