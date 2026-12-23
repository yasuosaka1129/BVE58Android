using System;
using System.Collections.Generic;

/// <summary>
/// Route-local vector using X=lateral right, Y=up, Z=forward.
/// Kept independent of UnityEngine so geometry can be tested before rendering.
/// </summary>
[Serializable]
public struct BveRouteVector3
{
    public double X;
    public double Y;
    public double Z;

    public BveRouteVector3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public double Magnitude
    {
        get { return Math.Sqrt(X * X + Y * Y + Z * Z); }
    }

    public BveRouteVector3 Normalized
    {
        get
        {
            double scale = Math.Max(Math.Abs(X), Math.Max(Math.Abs(Y), Math.Abs(Z)));
            if (scale <= 1e-12)
                return new BveRouteVector3(0.0, 0.0, 0.0);

            double sx = X / scale;
            double sy = Y / scale;
            double sz = Z / scale;
            double scaledLength = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            return new BveRouteVector3(
                sx / scaledLength, sy / scaledLength, sz / scaledLength);
        }
    }

    public static BveRouteVector3 operator +(BveRouteVector3 a, BveRouteVector3 b)
    {
        return new BveRouteVector3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    }

    public static BveRouteVector3 operator -(BveRouteVector3 a, BveRouteVector3 b)
    {
        return new BveRouteVector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    public static BveRouteVector3 operator *(BveRouteVector3 value, double scale)
    {
        return new BveRouteVector3(value.X * scale, value.Y * scale, value.Z * scale);
    }

    public static BveRouteVector3 Cross(BveRouteVector3 a, BveRouteVector3 b)
    {
        return new BveRouteVector3(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);
    }
}

/// <summary>
/// Rail state at a route distance, including intervals that interpolate to the next state.
/// CurveRadius is signed metres; zero means straight. Gradient is rise/run.
/// Offsets are measured in metres from the shared route reference alignment.
/// </summary>
[Serializable]
public sealed class BveRailState
{
    public double TrackPosition;
    public double LateralOffset;
    public double VerticalOffset;
    public double CurveRadius;
    // Relative planar curvature radius from the player rail (0 = same curvature).
    public double RelativeHorizontalRadius;
    // Relative vertical curve radius from the player rail (0 = same vertical curve).
    public double RelativeVerticalRadius;
    public double Gradient;
    // BVE map Curve cant and track gauge are expressed in metres.
    public double Cant;
    public double Gauge = 1.435;
    // Lateral rotation center for this rail's cant, in metres.
    public double CantCenter;
    public bool CantTransitionToNext;
    // Last explicit Track[key].Cant.Interpolate target (omitted args reuse it).
    public double LastCantInterpolationValue;
    public bool HasLastCantInterpolationValue;
    // 0 = half-sine, 1 = linear (Track[key].Cant.SetFunction).
    public int CantInterpolationFunction;
    // Interpolate radius and cant toward the next state over this interval.
    public bool CurveTransitionToNext;
    // Other-track X/Y coordinates interpolate to the next Track command using SetFunction.
    public bool TrackPositionTransitionToNext;
    // True only after an explicit Track[key].Position/X/Y position command.
    public bool HasTrackPosition;
    // 0 = half-sine, 1 = linear (Track[key].SetFunction).
    // BVE interpolates other-track offsets linearly unless SetFunction(0)
    // selects the half-sine function.
    public int TrackPositionInterpolationFunction = 1;
    // Vertical-curve interpolation from this state to the next state.
    public bool GradientTransitionToNext;
    // 0 = half-sine, 1 = linear (BVE Curve.SetFunction).
    public int CurveInterpolationFunction;
}

/// <summary>
/// One sampled point and its local orientation frame for a single BVE rail.
/// </summary>
[Serializable]
public sealed class BveRailSample
{
    public double TrackPosition;
    public double Gauge;
    public BveRouteVector3 Position;
    public BveRouteVector3 Tangent;
    public BveRouteVector3 Normal;
    public BveRouteVector3 Binormal;
    public double Gradient;
    public double CantAngle;
}

/// <summary>
/// Independent sampled geometry for one BVE rail index.
/// </summary>
[Serializable]
public sealed class BveTrackRailGeometry
{
    public int RailIndex;
    public List<BveRailSample> Samples = new List<BveRailSample>();
    public List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Builds independent rail samples from already-interpreted rail states.
/// It does not parse BVE curve, gradient, or rail commands itself.
/// </summary>
public static class BveTrackGeometryBuilder
{
    private const int MaximumSampleCount = 1000000;
    private const double StraightCurvatureThreshold = 1e-9;

    public static bool TryBuildRail(
        int railIndex,
        IList<BveRailState> states,
        double sampleInterval,
        out BveTrackRailGeometry geometry)
    {
        geometry = new BveTrackRailGeometry { RailIndex = railIndex };

        if (railIndex < 0)
            return Fail(geometry, "Rail 番号は 0 以上である必要があります。");
        if (states == null || states.Count == 0)
            return Fail(geometry, "Rail state がありません。");
        if (!IsFinite(sampleInterval) || sampleInterval <= 0.0)
            return Fail(geometry, "サンプリング間隔は有限の正数である必要があります。");

        double previousPosition = -1.0;
        for (int i = 0; i < states.Count; i++)
        {
            BveRailState state = states[i];
            if (state == null)
                return Fail(geometry, "null の Rail state があります（項目 " + i + "）。");
            if (!IsFinite(state.TrackPosition) || state.TrackPosition < 0.0 ||
                !IsFinite(state.LateralOffset) || !IsFinite(state.VerticalOffset) ||
                !IsFinite(state.CurveRadius) ||
                !IsFinite(state.RelativeHorizontalRadius) ||
                !IsFinite(state.RelativeVerticalRadius) ||
                !IsFinite(state.Gradient) || !IsFinite(state.CantCenter))
                return Fail(geometry, "Rail state に不正な数値があります（項目 " + i + "）。");
            if (i > 0 && state.TrackPosition <= previousPosition)
                return Fail(geometry, "Rail state の距離は厳密な昇順である必要があります。");
            previousPosition = state.TrackPosition;
        }

        double x = 0.0;
        double y = 0.0;
        double z = states[0].TrackPosition;
        double heading = 0.0;
        // Other-track RadiusH/RadiusV are relative curvature: they rotate
        // the other rail's frame (heading/pitch) relative to the player
        // rail. The other rail's position itself is defined by the
        // interpolated X/Y offsets from the player rail (Track[key].Position
        // / X.Interpolate / Y.Interpolate), so the centreline integrated
        // here must follow the player alignment only. Integrating the
        // relative curvature into the centreline as well double-counts the
        // lateral/vertical divergence: on the Hankyu 1130 map the residual
        // relative heading (Exp 3.66 degrees, LOC 12.73 degrees) would push
        // those rails hundreds to thousands of metres away from their
        // specified X offsets by the end of the route.
        double relativeHeading = 0.0;
        double relativeGradient = 0.0;

        if (!AddSample(geometry, states[0], states[0].TrackPosition, x, y, z,
            heading, relativeHeading, states[0].Gradient, states[0].Gradient))
            return Fail(geometry, "Rail の初期座標を計算できません。");

        for (int stateIndex = 0; stateIndex < states.Count - 1; stateIndex++)
        {
            BveRailState active = states[stateIndex];
            BveRailState next = states[stateIndex + 1];
            double distance = active.TrackPosition;

            while (distance < next.TrackPosition)
            {
                double targetDistance = Math.Min(next.TrackPosition, distance + sampleInterval);
                double step = targetDistance - distance;
                if (!IsFinite(step) || step <= 0.0)
                    return Fail(geometry, "サンプリング距離を前進できません。");

                // A constant-radius arc is integrated analytically below. During a
                // transition, however, curvature changes continuously. Subdivide
                // the integration independently of the visible sample interval so
                // long render samples do not turn a clothoid-like transition into
                // a coarse sequence of circular arcs.
                int integrationSteps = 1;
                if (active.CurveTransitionToNext)
                {
                    double startCurvature = active.CurveRadius == 0.0
                        ? 0.0 : 1.0 / active.CurveRadius;
                    double endCurvature = next.CurveRadius == 0.0
                        ? 0.0 : 1.0 / next.CurveRadius;
                    double maximumCurvature = Math.Max(
                        Math.Abs(startCurvature), Math.Abs(endCurvature));
                    if (!IsFinite(maximumCurvature))
                        return Fail(geometry, "曲線半径が小さすぎるため計算できません。");

                    const double maximumIntegrationDistance = 0.25;
                    const double maximumHeadingStep = 0.004363323129985824;
                    double distanceSteps = Math.Ceiling(
                        step / maximumIntegrationDistance);
                    if (!IsFinite(distanceSteps) || distanceSteps > 100000.0)
                        return Fail(geometry,
                            "曲線遷移の積分分割数が上限を超えました。");
                    integrationSteps = Math.Max(1, (int)distanceSteps);
                    if (maximumCurvature > 0.0)
                    {
                        double angularSteps = Math.Ceiling(
                            step * maximumCurvature / maximumHeadingStep);
                        if (angularSteps > 100000.0)
                            return Fail(geometry,
                                "曲線遷移の積分分割数が上限を超えました。");
                        integrationSteps = Math.Max(
                            integrationSteps, (int)angularSteps);
                    }
                    if (integrationSteps > 100000)
                        return Fail(geometry,
                            "曲線遷移の積分分割数が上限を超えました。");
                }

                double integrationStep = step / integrationSteps;
                double relativeHorizontalCurvature =
                    active.RelativeHorizontalRadius == 0.0
                        ? 0.0 : 1.0 / active.RelativeHorizontalRadius;
                if (!IsFinite(relativeHorizontalCurvature))
                    return Fail(geometry,
                        "相対曲線の半径が小さすぎるため計算できません。");
                double relativeVerticalCurvature =
                    active.RelativeVerticalRadius == 0.0
                        ? 0.0 : 1.0 / active.RelativeVerticalRadius;
                if (!IsFinite(relativeVerticalCurvature))
                    return Fail(geometry,
                        "相対縦曲線の半径が小さすぎるため計算できません。");

                for (int integrationIndex = 0;
                    integrationIndex < integrationSteps; integrationIndex++)
                {
                    double subStart = distance + integrationStep * integrationIndex;
                    double subMidpoint = subStart + integrationStep * 0.5;
                    double subEnd = subStart + integrationStep;
                    double curvature;

                    if (active.CurveTransitionToNext)
                    {
                        double progress = (subMidpoint - active.TrackPosition) /
                            (next.TrackPosition - active.TrackPosition);
                        progress = Math.Max(0.0, Math.Min(1.0, progress));
                        if (active.CurveInterpolationFunction == 0)
                            progress = Math.Sin(progress * Math.PI * 0.5);
                        double startCurvature = active.CurveRadius == 0.0
                            ? 0.0 : 1.0 / active.CurveRadius;
                        double endCurvature = next.CurveRadius == 0.0
                            ? 0.0 : 1.0 / next.CurveRadius;
                        curvature = startCurvature +
                            (endCurvature - startCurvature) * progress;
                    }
                    else
                    {
                        curvature = active.CurveRadius == 0.0
                            ? 0.0 : 1.0 / active.CurveRadius;
                    }

                    if (!IsFinite(curvature))
                        return Fail(geometry, "曲線半径が小さすぎるため計算できません。");

                    double nextHeading = heading + integrationStep * curvature;
                    if (!IsFinite(nextHeading))
                        return Fail(geometry, "曲線の方向計算で不正な値が発生しました。");

                    if (Math.Abs(curvature) >= StraightCurvatureThreshold)
                    {
                        x += (Math.Cos(heading) - Math.Cos(nextHeading)) / curvature;
                        z += (Math.Sin(nextHeading) - Math.Sin(heading)) / curvature;
                    }
                    else
                    {
                        double middleHeading = (heading + nextHeading) * 0.5;
                        z += integrationStep * Math.Cos(middleHeading);
                        x += integrationStep * Math.Sin(middleHeading);
                    }

                    double gradient = active.Gradient;
                    double gradientProgressAtMidpoint =
                        (subMidpoint - active.TrackPosition) /
                        (next.TrackPosition - active.TrackPosition);
                    gradientProgressAtMidpoint = Math.Max(0.0,
                        Math.Min(1.0, gradientProgressAtMidpoint));
                    if (active.GradientTransitionToNext)
                        gradient += (next.Gradient - gradient) *
                            gradientProgressAtMidpoint;

                    // Integrate the player rail's vertical profile at the
                    // same substeps. Relative curvature only accumulates
                    // into the other rail's frame orientation (see above);
                    // its position comes from the X/Y offsets.
                    y += integrationStep * gradient;
                    relativeHeading +=
                        relativeHorizontalCurvature * integrationStep;
                    relativeGradient += relativeVerticalCurvature * integrationStep;
                    heading = nextHeading;
                }

                double sampleGradient = active.Gradient;
                if (active.GradientTransitionToNext)
                {
                    double sampleProgress =
                        (targetDistance - active.TrackPosition) /
                        (next.TrackPosition - active.TrackPosition);
                    sampleProgress = Math.Max(0.0, Math.Min(1.0, sampleProgress));
                    sampleGradient += (next.Gradient - sampleGradient) * sampleProgress;
                }
                double sampleOwnGradient = sampleGradient;
                sampleGradient += relativeGradient;
                distance = targetDistance;
                if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z))
                    return Fail(geometry, "Rail の座標計算で不正な値が発生しました。");

                if (geometry.Samples.Count >= MaximumSampleCount)
                    return Fail(geometry, "Rail のサンプル数が上限を超えました。");

                BveRailState offsetState = distance >= next.TrackPosition ? next : active;
                if (offsetState == active &&
                    (active.CurveTransitionToNext ||
                     active.TrackPositionTransitionToNext ||
                     active.CantTransitionToNext ||
                     active.GradientTransitionToNext))
                {
                    double linearProgress = (distance - active.TrackPosition) /
                        (next.TrackPosition - active.TrackPosition);
                    linearProgress = Math.Max(0.0, Math.Min(1.0, linearProgress));
                    double trackPositionProgress = linearProgress;
                    if (active.TrackPositionInterpolationFunction == 0)
                        trackPositionProgress = Math.Sin(trackPositionProgress * Math.PI * 0.5);
                    double curveProgress = linearProgress;
                    if (active.CurveInterpolationFunction == 0)
                        curveProgress = Math.Sin(curveProgress * Math.PI * 0.5);
                    double cantProgress = linearProgress;
                    if (active.CantInterpolationFunction == 0)
                        cantProgress = Math.Sin(cantProgress * Math.PI * 0.5);
                    offsetState = new BveRailState
                    {
                        TrackPosition = distance,
                        LateralOffset = active.TrackPositionTransitionToNext
                            ? active.LateralOffset +
                                (next.LateralOffset - active.LateralOffset) * trackPositionProgress
                            : active.LateralOffset,
                        VerticalOffset = active.TrackPositionTransitionToNext
                            ? active.VerticalOffset +
                                (next.VerticalOffset - active.VerticalOffset) * trackPositionProgress
                            : active.VerticalOffset,
                        CurveRadius = active.CurveTransitionToNext
                            ? active.CurveRadius +
                                (next.CurveRadius - active.CurveRadius) * curveProgress
                            : active.CurveRadius,
                        RelativeHorizontalRadius = active.RelativeHorizontalRadius,
                        RelativeVerticalRadius = active.RelativeVerticalRadius,
                        Gradient = active.GradientTransitionToNext
                            ? active.Gradient +
                                (next.Gradient - active.Gradient) * linearProgress
                            : active.Gradient,
                        GradientTransitionToNext = false,
                        Cant = active.CantTransitionToNext
                            ? active.Cant + (next.Cant - active.Cant) * cantProgress
                            : (active.CurveTransitionToNext
                                ? active.Cant + (next.Cant - active.Cant) * curveProgress
                                : active.Cant),
                        Gauge = active.Gauge,
                        CantCenter = active.CantCenter,
                        CantTransitionToNext = false,
                        CantInterpolationFunction = active.CantInterpolationFunction,
                        CurveTransitionToNext = false,
                        TrackPositionTransitionToNext = false,
                        TrackPositionInterpolationFunction = active.TrackPositionInterpolationFunction,
                        CurveInterpolationFunction = active.CurveInterpolationFunction
                    };
                }
                if (!AddSample(geometry, offsetState, distance, x, y, z,
                    heading, relativeHeading, sampleOwnGradient,
                    sampleGradient))
                    return Fail(geometry, "Rail の姿勢を計算できません（距離 " + distance + "）。");
            }
        }

        return geometry.Samples.Count > 0;
    }

    private static bool AddSample(
        BveTrackRailGeometry geometry,
        BveRailState state,
        double distance,
        double x,
        double y,
        double z,
        double heading,
        double relativeHeading,
        double ownGradient,
        double sampleGradient)
    {
        if (!IsFinite(sampleGradient) || !IsFinite(relativeHeading) || !IsFinite(state.Cant) || !IsFinite(state.Gauge) || state.Gauge <= 0.0)
            return false;

        // Orientation frame: player heading plus the accumulated relative
        // heading from RadiusH (sampleGradient likewise already includes
        // the accumulated relative pitch from RadiusV).
        double frameHeading = heading + relativeHeading;
        var tangent = new BveRouteVector3(
            Math.Sin(frameHeading), sampleGradient, Math.Cos(frameHeading)).Normalized;
        var lateral = new BveRouteVector3(Math.Cos(frameHeading), 0.0, -Math.Sin(frameHeading));
        var normal = BveRouteVector3.Cross(tangent, lateral).Normalized;

        // BVE cant and gauge are both metres. Positive cant rolls the
        // track to the right (right side down, as on a right-hand curve
        // where the outer/left rail is raised). Rotating the up vector
        // around the forward tangent by a positive right-hand angle
        // raises the right side instead, so the sign is negated here.
        double bankAngle = -Math.Atan(state.Cant / state.Gauge);
        normal = RotateAroundAxis(normal, tangent, bankAngle).Normalized;
        var binormal = BveRouteVector3.Cross(normal, tangent).Normalized;
        normal = BveRouteVector3.Cross(tangent, binormal).Normalized;
        // Position frame: X/Y offsets are measured from the player rail, so
        // they are applied along the player heading (with this rail's cant),
        // not along the relative-heading-rotated orientation frame. Applying
        // them in the rotated frame would swing the rail longitudinally by
        // LateralOffset * sin(relativeHeading) on top of the offset itself.
        var positionLateral = new BveRouteVector3(
            Math.Cos(heading), 0.0, -Math.Sin(heading));
        var positionTangent = new BveRouteVector3(
            Math.Sin(heading), ownGradient, Math.Cos(heading)).Normalized;
        var positionNormal = BveRouteVector3.Cross(
            positionTangent, positionLateral).Normalized;
        positionNormal = RotateAroundAxis(
            positionNormal, positionTangent, bankAngle).Normalized;
        var positionBinormal = BveRouteVector3.Cross(
            positionNormal, positionTangent).Normalized;
        positionNormal = BveRouteVector3.Cross(
            positionTangent, positionBinormal).Normalized;
        // Rotate the track around the configured cant center rather than
        // around its own origin. A zero center preserves the usual rail frame.
        var position = new BveRouteVector3(x, y, z) +
            positionLateral * state.CantCenter +
            positionBinormal * (state.LateralOffset - state.CantCenter) +
            positionNormal * state.VerticalOffset;

        if (!IsFiniteVector(position) || !IsFiniteVector(tangent) ||
            !IsFiniteVector(normal) || !IsFiniteVector(binormal))
            return false;

        geometry.Samples.Add(new BveRailSample
        {
            TrackPosition = distance,
            Gauge = state.Gauge,
            Position = position,
            Tangent = tangent,
            Normal = normal,
            Binormal = binormal,
            Gradient = sampleGradient,
            CantAngle = bankAngle
        });
        return true;
    }

    private static BveRouteVector3 RotateAroundAxis(
        BveRouteVector3 value, BveRouteVector3 axis, double angle)
    {
        double cosine = Math.Cos(angle);
        double sine = Math.Sin(angle);
        return value * cosine +
            BveRouteVector3.Cross(axis, value) * sine +
            axis * (Dot(axis, value) * (1.0 - cosine));
    }

    private static double Dot(BveRouteVector3 a, BveRouteVector3 b)
    {
        return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }

    private static bool IsFiniteVector(BveRouteVector3 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);
    }

    private static bool Fail(BveTrackRailGeometry geometry, string diagnostic)
    {
        geometry.Diagnostics.Add(diagnostic);
        return false;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
