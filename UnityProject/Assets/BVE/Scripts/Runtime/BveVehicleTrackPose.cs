using System;

/// <summary>
/// Converts accumulated vehicle travel distance into a pose on one sampled rail.
/// TrackDistanceM is measured from the configured route start; reverse travel
/// decreases absolute BVE track position. The returned axes are route-local X/Y/Z coordinates.
/// </summary>
[Serializable]
public sealed class BveVehiclePose
{
    public BveRouteVector3 Position;
    public BveRouteVector3 Forward;
    public BveRouteVector3 Up;
    public double TrackPosition;
}

public static class BveVehicleTrackPose
{
    public static bool TryEvaluate(
        BveTrackRailGeometry geometry,
        double routeStartTrackPosition,
        double travelledDistance,
        int direction,
        out BveVehiclePose pose,
        out string diagnostic)
    {
        pose = null;
        diagnostic = string.Empty;
        if (geometry == null || geometry.Samples == null ||
            geometry.Samples.Count < 2)
        {
            diagnostic = "車両を配置できる Rail geometry がありません。";
            return false;
        }
        if (!IsFinite(routeStartTrackPosition) || routeStartTrackPosition < 0.0 ||
            !IsFinite(travelledDistance) || travelledDistance < 0.0 ||
            (direction != -1 && direction != 1))
        {
            diagnostic = "車両の開始位置・走行距離・進行方向が不正です。";
            return false;
        }

        double trackPosition = routeStartTrackPosition + direction * travelledDistance;
        if (!IsFinite(trackPosition))
        {
            diagnostic = "車両の線路上の距離が範囲外です。";
            return false;
        }

        var zeroOffset = new BveStructurePlacement
        {
            TrackPosition = trackPosition,
            X = 0.0,
            Y = 0.0,
            Z = 0.0
        };
        BveRouteVector3 position, forward, up;
        if (!BveStructurePlacementTransform.TryEvaluate(
            geometry, zeroOffset, out position, out forward, out up, out diagnostic))
            return false;

        if (direction < 0)
            forward = forward * -1.0;

        pose = new BveVehiclePose
        {
            Position = position,
            Forward = forward,
            Up = up,
            TrackPosition = trackPosition
        };
        return true;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
