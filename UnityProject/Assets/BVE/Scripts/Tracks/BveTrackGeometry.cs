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
    // Axes explicitly authored at exactly this state by a
    // Track[key].Position (1 = X, 2 = Y) / X.Interpolate (1) /
    // Y.Interpolate (2) command. Snapshots copied from the active state
    // by curve/gradient/cant commands keep this at zero, so the geometry
    // builder can recover the authored offset timeline and interpolate
    // between authored points over the whole interval instead of only
    // over the last snapshot segment.
    public int ExplicitTrackPositionMask;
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
        return TryBuildRail(railIndex, states, sampleInterval, 0.0,
            out geometry);
    }

    /// <summary>
    /// Builds a rail, extending the final state (curve, gradient, cant and
    /// offsets held constant) to <paramref name="extendToDistance"/> when
    /// that lies beyond the last state. Structure placements near a
    /// terminus routinely sit past the last Curve/Gradient command (the
    /// Hankyu 1130 Umeda throat is authored to 25,000 m while the last
    /// alignment state is at 24,200 m); without the extension those
    /// placements have no rail sample and are dropped.
    /// </summary>
    public static bool TryBuildRail(
        int railIndex,
        IList<BveRailState> states,
        double sampleInterval,
        double extendToDistance,
        out BveTrackRailGeometry geometry)
    {
        geometry = new BveTrackRailGeometry { RailIndex = railIndex };
        if (states != null && states.Count > 0 &&
            IsFinite(extendToDistance) &&
            extendToDistance > states[states.Count - 1].TrackPosition + 1e-9)
        {
            var extended = new List<BveRailState>(states);
            BveRailState last = states[states.Count - 1];
            extended.Add(new BveRailState
            {
                TrackPosition = extendToDistance,
                LateralOffset = last.LateralOffset,
                VerticalOffset = last.VerticalOffset,
                CurveRadius = last.CurveRadius,
                RelativeHorizontalRadius = last.RelativeHorizontalRadius,
                RelativeVerticalRadius = last.RelativeVerticalRadius,
                Gradient = last.Gradient,
                Cant = last.Cant,
                Gauge = last.Gauge,
                CantCenter = last.CantCenter,
                CantInterpolationFunction = last.CantInterpolationFunction,
                HasTrackPosition = last.HasTrackPosition,
                TrackPositionInterpolationFunction =
                    last.TrackPositionInterpolationFunction,
                CurveInterpolationFunction = last.CurveInterpolationFunction
            });
            states = extended;
        }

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
                            progress = HalfSineInterpolation(progress);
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
                        trackPositionProgress = HalfSineInterpolation(trackPositionProgress);
                    double curveProgress = linearProgress;
                    if (active.CurveInterpolationFunction == 0)
                        curveProgress = HalfSineInterpolation(curveProgress);
                    double cantProgress = linearProgress;
                    if (active.CantInterpolationFunction == 0)
                        cantProgress = HalfSineInterpolation(cantProgress);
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


    /// <summary>
    /// Builds another track's geometry from the player's rail: at each
    /// route distance the centreline is the player's position plus the
    /// authored lateral/vertical offset (interpolated between explicit
    /// Track[key].Position / X.Interpolate / Y.Interpolate points, held
    /// constant before the first and after the last). The offset is
    /// applied in the player's heading/gradient frame WITHOUT the
    /// player's cant roll, and the frame tangent is the direction of
    /// the resulting centreline itself, rolled only by this track's
    /// own cant.
    ///
    /// Two earlier choices put track pieces in visibly wrong places
    /// (40-route scan, 2026-12-29): applying the offset along the
    /// player rail's cant-tilted axes lifted/sank a parallel track by
    /// up to 0.48 m even though the author wrote Y = 0, and rotating
    /// the frame by the accumulated RadiusH/RadiusV relative heading
    /// never unwound after the track came back parallel, leaving
    /// pieces skewed by up to about 20 degrees. The centreline
    /// direction cannot diverge that way: where the authored offset
    /// is constant it is parallel to the player rail by construction,
    /// and where the offset changes it follows the authored slew.
    /// RadiusH/RadiusV therefore no longer rotate the frame; the
    /// authored X/Y timeline already encodes where the track goes.
    ///
    /// Integrating every named track independently (an even earlier
    /// approach) let small heading differences accumulate until other
    /// tracks crossed the player's track kilometres from where the map
    /// author put them, which is how buildings ended up on the running
    /// line. BVE defines other-track positions relative to the player's
    /// alignment, so deriving them from it cannot diverge.
    /// </summary>
    public static bool TryBuildDerivedRail(
        int railIndex,
        IList<BveRailState> states,
        BveTrackRailGeometry playerGeometry,
        double sampleInterval,
        double extendToDistance,
        out BveTrackRailGeometry geometry)
    {
        geometry = new BveTrackRailGeometry { RailIndex = railIndex };
        if (railIndex < 0)
            return Fail(geometry, "Rail 番号は 0 以上である必要があります。");
        if (states == null || states.Count == 0)
            return Fail(geometry, "Rail state がありません。");
        if (playerGeometry == null || playerGeometry.Samples == null ||
            playerGeometry.Samples.Count < 2)
            return Fail(geometry, "自線路の形状がありません。");
        if (!IsFinite(sampleInterval) || sampleInterval <= 0.0)
            return Fail(geometry, "サンプリング間隔は有限の正数である必要があります。");

        double previousPosition = -1.0;
        for (int i = 0; i < states.Count; i++)
        {
            BveRailState state = states[i];
            if (state == null || !IsFinite(state.TrackPosition) ||
                state.TrackPosition < 0.0 ||
                !IsFinite(state.LateralOffset) ||
                !IsFinite(state.VerticalOffset) ||
                !IsFinite(state.RelativeHorizontalRadius) ||
                !IsFinite(state.RelativeVerticalRadius) ||
                !IsFinite(state.Cant) || !IsFinite(state.Gauge) ||
                state.Gauge <= 0.0)
                return Fail(geometry,
                    "Rail state に不正な数値があります（項目 " + i + "）。");
            if (i > 0 && state.TrackPosition <= previousPosition)
                return Fail(geometry, "Rail state の距離は厳密な昇順である必要があります。");
            previousPosition = state.TrackPosition;
        }

        // Authored offset timelines, one per axis.
        var authoredX = new List<BveRailState>();
        var authoredY = new List<BveRailState>();
        for (int i = 0; i < states.Count; i++)
        {
            if ((states[i].ExplicitTrackPositionMask & 1) != 0)
                authoredX.Add(states[i]);
            if ((states[i].ExplicitTrackPositionMask & 2) != 0)
                authoredY.Add(states[i]);
        }

        double startDistance = Math.Min(states[0].TrackPosition,
            playerGeometry.Samples[0].TrackPosition);
        double endDistance = Math.Max(
            states[states.Count - 1].TrackPosition,
            playerGeometry.Samples[playerGeometry.Samples.Count - 1].TrackPosition);
        if (IsFinite(extendToDistance))
            endDistance = Math.Max(endDistance, extendToDistance);
        if (endDistance <= startDistance)
            endDistance = startDistance + sampleInterval;

        // First pass: centreline positions. The authored offset is
        // applied in the player's heading/gradient frame without the
        // player's cant roll, so a track authored at Y = 0 stays at
        // the player's height instead of riding up/down the cant.
        var distances = new List<double>();
        var positions = new List<BveRouteVector3>();
        var cants = new List<double>();
        var gauges = new List<double>();
        var fallbackTangents = new List<BveRouteVector3>();
        int stateCursor = 0;
        for (double distance = startDistance;
            distance <= endDistance + 1e-9;
            distance += sampleInterval)
        {
            double sampleDistance = Math.Min(distance, endDistance);
            while (stateCursor + 1 < states.Count &&
                states[stateCursor + 1].TrackPosition <= sampleDistance + 1e-9)
                stateCursor++;

            BveRailSample playerSample;
            if (!TrySamplePlayerRail(playerGeometry, sampleDistance,
                    out playerSample))
                return Fail(geometry, "自線路のサンプルを取得できません。");

            BveRailState active = states[stateCursor];
            BveRailState next = stateCursor + 1 < states.Count
                ? states[stateCursor + 1] : null;
            double lateralOffset = authoredX.Count > 0
                ? SampleAuthoredOffset(authoredX, sampleDistance, true)
                : SampleStateOffset(active, next, sampleDistance, true);
            double verticalOffset = authoredY.Count > 0
                ? SampleAuthoredOffset(authoredY, sampleDistance, false)
                : SampleStateOffset(active, next, sampleDistance, false);

            // Cant-free player frame: heading from the tangent (the
            // cant roll is around the tangent, so it does not change
            // the heading), pitch from the authored gradient. The
            // resulting binormal is the horizontal lateral axis and
            // the normal is perpendicular to the track in the
            // vertical plane.
            double playerHeading = Math.Atan2(
                playerSample.Tangent.X, playerSample.Tangent.Z);
            var playerTangent = new BveRouteVector3(
                Math.Sin(playerHeading), playerSample.Gradient,
                Math.Cos(playerHeading)).Normalized;
            var playerLateral = new BveRouteVector3(
                Math.Cos(playerHeading), 0.0, -Math.Sin(playerHeading));
            BveRouteVector3 playerNormal = BveRouteVector3.Cross(
                playerTangent, playerLateral).Normalized;
            BveRouteVector3 playerBinormal = BveRouteVector3.Cross(
                playerNormal, playerTangent).Normalized;

            BveRouteVector3 position = playerSample.Position +
                playerBinormal * lateralOffset +
                playerNormal * verticalOffset;
            if (!IsFiniteVector(position) ||
                playerTangent.Magnitude < 0.5 ||
                playerNormal.Magnitude < 0.5 ||
                playerBinormal.Magnitude < 0.5)
                return Fail(geometry,
                    "他軌道の位置を計算できません（距離 " + sampleDistance + "）。");
            if (positions.Count >= MaximumSampleCount)
                return Fail(geometry, "Rail のサンプル数が上限を超えました。");

            distances.Add(sampleDistance);
            positions.Add(position);
            cants.Add(SampleStateCant(active, next, sampleDistance));
            gauges.Add(active.Gauge);
            fallbackTangents.Add(playerTangent);
            if (sampleDistance >= endDistance - 1e-9)
                break;
        }
        if (positions.Count == 0)
            return Fail(geometry, "他軌道のサンプルがありません。");

        // Second pass: the frame tangent is the centreline direction
        // (central difference of the position list), so it is parallel
        // to the player rail wherever the authored offset is constant
        // and follows the authored slew where the offset changes. The
        // only roll is this track's own cant, around that tangent.
        for (int i = 0; i < positions.Count; i++)
        {
            int before = i > 0 ? i - 1 : i;
            int after = i + 1 < positions.Count ? i + 1 : i;
            BveRouteVector3 chord = positions[after] - positions[before];
            BveRouteVector3 tangent = chord.Normalized;
            if (tangent.Magnitude < 0.5)
                tangent = fallbackTangents[i];
            double horizontal = Math.Sqrt(
                chord.X * chord.X + chord.Z * chord.Z);
            double frameGradient = horizontal > 1e-9
                ? chord.Y / horizontal : 0.0;
            double frameHeading = Math.Atan2(tangent.X, tangent.Z);
            var lateral = new BveRouteVector3(
                Math.Cos(frameHeading), 0.0, -Math.Sin(frameHeading));
            BveRouteVector3 normal =
                BveRouteVector3.Cross(tangent, lateral).Normalized;
            double bankAngle = -Math.Atan(cants[i] / gauges[i]);
            normal = RotateAroundAxis(normal, tangent, bankAngle).Normalized;
            BveRouteVector3 binormal =
                BveRouteVector3.Cross(normal, tangent).Normalized;
            normal = BveRouteVector3.Cross(tangent, binormal).Normalized;

            if (!IsFiniteVector(tangent) ||
                !IsFiniteVector(normal) || !IsFiniteVector(binormal) ||
                tangent.Magnitude < 0.5 || normal.Magnitude < 0.5 ||
                binormal.Magnitude < 0.5)
                return Fail(geometry,
                    "他軌道の姿勢を計算できません（距離 " + distances[i] + "）。");

            geometry.Samples.Add(new BveRailSample
            {
                TrackPosition = distances[i],
                Gauge = gauges[i],
                Position = positions[i],
                Tangent = tangent,
                Normal = normal,
                Binormal = binormal,
                Gradient = frameGradient,
                CantAngle = bankAngle
            });
        }
        return geometry.Samples.Count > 0;
    }

    // Interpolates the player's rail at a route distance, extrapolating
    // along the end tangents outside the sampled range.
    private static bool TrySamplePlayerRail(
        BveTrackRailGeometry playerGeometry,
        double distance,
        out BveRailSample sample)
    {
        sample = null;
        var samples = playerGeometry.Samples;
        BveRailSample first = samples[0];
        BveRailSample last = samples[samples.Count - 1];
        if (distance <= first.TrackPosition)
        {
            sample = CloneSample(first, distance,
                first.Position + first.Tangent * (distance - first.TrackPosition));
            return true;
        }
        if (distance >= last.TrackPosition)
        {
            sample = CloneSample(last, distance,
                last.Position + last.Tangent * (distance - last.TrackPosition));
            return true;
        }
        int low = 0;
        int high = samples.Count - 1;
        while (high - low > 1)
        {
            int middle = low + (high - low) / 2;
            if (samples[middle].TrackPosition <= distance) low = middle;
            else high = middle;
        }
        BveRailSample a = samples[low];
        BveRailSample b = samples[high];
        double span = b.TrackPosition - a.TrackPosition;
        double t = span > 0.0 ? (distance - a.TrackPosition) / span : 0.0;
        BveRouteVector3 tangent = (a.Tangent * (1.0 - t) + b.Tangent * t).Normalized;
        BveRouteVector3 normal = (a.Normal * (1.0 - t) + b.Normal * t).Normalized;
        BveRouteVector3 binormal =
            BveRouteVector3.Cross(normal, tangent).Normalized;
        normal = BveRouteVector3.Cross(tangent, binormal).Normalized;
        sample = new BveRailSample
        {
            TrackPosition = distance,
            Gauge = a.Gauge + (b.Gauge - a.Gauge) * t,
            Position = a.Position * (1.0 - t) + b.Position * t,
            Tangent = tangent,
            Normal = normal,
            Binormal = binormal,
            Gradient = a.Gradient + (b.Gradient - a.Gradient) * t,
            CantAngle = a.CantAngle + (b.CantAngle - a.CantAngle) * t
        };
        return tangent.Magnitude > 0.5 && normal.Magnitude > 0.5 &&
            binormal.Magnitude > 0.5;
    }

    private static BveRailSample CloneSample(
        BveRailSample source, double distance, BveRouteVector3 position)
    {
        return new BveRailSample
        {
            TrackPosition = distance,
            Gauge = source.Gauge,
            Position = position,
            Tangent = source.Tangent,
            Normal = source.Normal,
            Binormal = source.Binormal,
            Gradient = source.Gradient,
            CantAngle = source.CantAngle
        };
    }

    // Authored offset at a distance: constant before the first authored
    // point and after the last, interpolated between authored points with
    // the SetFunction easing recorded on the interval's start point
    // (0 = half-sine, 1 = linear).
    private static double SampleAuthoredOffset(
        List<BveRailState> authored, double distance, bool lateral)
    {
        BveRailState first = authored[0];
        if (distance <= first.TrackPosition)
            return lateral ? first.LateralOffset : first.VerticalOffset;
        int low = 0;
        int high = authored.Count - 1;
        while (high - low > 1)
        {
            int middle = low + (high - low) / 2;
            if (authored[middle].TrackPosition <= distance) low = middle;
            else high = middle;
        }
        if (distance <= authored[high].TrackPosition)
        {
            BveRailState a = authored[low];
            BveRailState b = authored[high];
            double span = b.TrackPosition - a.TrackPosition;
            double progress = span > 0.0
                ? (distance - a.TrackPosition) / span : 1.0;
            if (a.TrackPositionInterpolationFunction == 0)
                progress = HalfSineInterpolation(progress);
            double start = lateral ? a.LateralOffset : a.VerticalOffset;
            double end = lateral ? b.LateralOffset : b.VerticalOffset;
            return start + (end - start) * progress;
        }
        BveRailState last = authored[authored.Count - 1];
        return lateral ? last.LateralOffset : last.VerticalOffset;
    }

    // Fallback for tracks with no authored point on an axis: the active
    // state's offset, interpolated only across a marked transition.
    private static double SampleStateOffset(
        BveRailState active, BveRailState next, double distance, bool lateral)
    {
        double start = lateral ? active.LateralOffset : active.VerticalOffset;
        if (next == null || !active.TrackPositionTransitionToNext ||
            next.TrackPosition <= active.TrackPosition)
            return start;
        double progress = (distance - active.TrackPosition) /
            (next.TrackPosition - active.TrackPosition);
        progress = Math.Max(0.0, Math.Min(1.0, progress));
        if (active.TrackPositionInterpolationFunction == 0)
            progress = HalfSineInterpolation(progress);
        double end = lateral ? next.LateralOffset : next.VerticalOffset;
        return start + (end - start) * progress;
    }

    private static double SampleStateCant(
        BveRailState active, BveRailState next, double distance)
    {
        if (next == null || next.TrackPosition <= active.TrackPosition ||
            (!active.CantTransitionToNext && !active.CurveTransitionToNext))
            return active.Cant;
        double progress = (distance - active.TrackPosition) /
            (next.TrackPosition - active.TrackPosition);
        progress = Math.Max(0.0, Math.Min(1.0, progress));
        int function = active.CantTransitionToNext
            ? active.CantInterpolationFunction
            : active.CurveInterpolationFunction;
        if (function == 0)
            progress = HalfSineInterpolation(progress);
        return active.Cant + (next.Cant - active.Cant) * progress;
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

    /// <summary>
    /// BVE interpolation function 0, the half-sine: (1 - cos(pi*p)) / 2.
    /// It starts and ends with zero slope and passes 0.5 at p = 0.5.
    /// The previous sin(pi*p/2) is a quarter sine: it reaches 0.707 at
    /// the midpoint and ends at full slope, which skewed every curve,
    /// cant and other-track offset transition toward its start
    /// (heading error up to about 5 degrees on real routes).
    /// </summary>
    internal static double HalfSineInterpolation(double progress)
    {
        if (!(progress > 0.0)) return 0.0;
        if (progress >= 1.0) return 1.0;
        return (1.0 - Math.Cos(Math.PI * progress)) * 0.5;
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
