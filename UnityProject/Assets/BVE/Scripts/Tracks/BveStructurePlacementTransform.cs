using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Converts BVE Structure.Put local offsets into a world pose on a sampled rail.
/// X is lateral, Y is vertical, and Z is longitudinal in the sampled rail frame.
/// </summary>
public static class BveStructurePlacementTransform
{
    public static bool TryEvaluate(
        BveTrackRailGeometry geometry,
        BveStructurePlacement placement,
        out BveRouteVector3 position,
        out BveRouteVector3 forward,
        out BveRouteVector3 up,
        out string diagnostic)
    {
        position = new BveRouteVector3();
        forward = new BveRouteVector3();
        up = new BveRouteVector3();
        diagnostic = string.Empty;

        if (geometry == null || geometry.Samples == null || geometry.Samples.Count < 2)
        {
            diagnostic = "配置先の Rail geometry に有効な sample が2点以上ありません。";
            return false;
        }
        if (placement == null || !IsFinite(placement.TrackPosition) ||
            !IsFinite(placement.X) || !IsFinite(placement.Y) || !IsFinite(placement.Z) ||
            !IsFinite(placement.Span) || placement.Span < 0.0 ||
            (placement.HasBveOrientation &&
                (!IsFinite(placement.RotationX) ||
                 !IsFinite(placement.RotationY) ||
                 !IsFinite(placement.RotationZ) ||
                 placement.Tilt < 0 || placement.Tilt > 3)))
        {
            diagnostic = "Structure.Put の座標・回転・tilt または span が不正です。";
            return false;
        }

        // In BVE 5.8 the modern Put z value is a distance from the current
        // route position, not a local tangent offset. Legacy Structure.Put
        // keeps its historical local-Z behavior.
        double geometryDistance = placement.TrackPosition +
            (placement.HasBveOrientation ? placement.Z : 0.0);
        BveRailSample a, b;
        double t;
        if (!TryFindSampleInterval(
            geometry.Samples, geometryDistance, out a, out b, out t))
        {
            diagnostic = "Structure.Put の距離に対応する Rail sample を取得できません。";
            return false;
        }
        BveRouteVector3 center = Lerp(a.Position, b.Position, t);
        BveRouteVector3 tangent = Lerp(a.Tangent, b.Tangent, t).Normalized;
        if (placement.HasBveOrientation && placement.Span > 1e-6)
        {
            if (!TrySampleChordTangent(
                geometry, geometryDistance, placement.Span, out tangent))
            {
                diagnostic = "Structure.Put の span に指定された長さの弦を Rail geometry 内で作成できません。";
                return false;
            }
        }
        BveRouteVector3 interpolatedNormal = Lerp(a.Normal, b.Normal, t);

        if (!IsFiniteVector(center) || !IsFiniteVector(tangent) ||
            !IsFiniteVector(interpolatedNormal) || tangent.Magnitude < 0.5)
        {
            diagnostic = "Rail sample の姿勢が不正なため配置できません。";
            return false;
        }

        // Linear interpolation of three independent frame axes can introduce
        // shear and non-perpendicular axes on curves/gradients. Rebuild a
        // right-handed orthonormal frame from tangent and interpolated normal.
        BveRouteVector3 normal = (
            interpolatedNormal - tangent * Dot(interpolatedNormal, tangent)).Normalized;
        if (normal.Magnitude < 0.5)
        {
            // A near-parallel interpolated normal is numerically unstable.
            // Fall back to the nearer endpoint's normal before rejecting.
            BveRailSample fallback = t < 0.5 ? a : b;
            BveRouteVector3 fallbackNormal = fallback.Normal;
            normal = (fallbackNormal -
                tangent * Dot(fallbackNormal, tangent)).Normalized;
        }
        if (normal.Magnitude < 0.5)
        {
            diagnostic = "Rail sample の法線が接線と平行で姿勢を復元できません。";
            return false;
        }

        BveRouteVector3 binormal =
            BveRouteVector3.Cross(normal, tangent).Normalized;
        normal = BveRouteVector3.Cross(tangent, binormal).Normalized;
        if (!IsFiniteVector(normal) || !IsFiniteVector(binormal) ||
            normal.Magnitude < 0.5 || binormal.Magnitude < 0.5 ||
            Math.Abs(Dot(tangent, normal)) > 1e-5 ||
            Math.Abs(Dot(tangent, binormal)) > 1e-5 ||
            Math.Abs(Dot(normal, binormal)) > 1e-5)
        {
            diagnostic = "Rail sample の姿勢を直交フレームに補正できません。";
            return false;
        }

        if (placement.HasBveOrientation)
        {
            double gradient = a.Gradient + (b.Gradient - a.Gradient) * t;
            double cantAngle = a.CantAngle + (b.CantAngle - a.CantAngle) * t;
            BveRouteVector3 horizontalForward =
                new BveRouteVector3(tangent.X, 0.0, tangent.Z).Normalized;
            BveRouteVector3 horizontalRight =
                BveRouteVector3.Cross(new BveRouteVector3(0.0, 1.0, 0.0),
                    horizontalForward).Normalized;
            if (horizontalForward.Magnitude < 0.5 || horizontalRight.Magnitude < 0.5)
            {
                diagnostic = "BVE Structure の tilt 用に水平軌道方向を復元できません。";
                return false;
            }

            if (placement.Tilt == 0)
            {
                tangent = horizontalForward;
                normal = new BveRouteVector3(0.0, 1.0, 0.0);
            }
            else if (placement.Tilt == 1)
            {
                tangent = new BveRouteVector3(
                    horizontalForward.X, gradient, horizontalForward.Z).Normalized;
                normal = BveRouteVector3.Cross(tangent, horizontalRight).Normalized;
            }
            else if (placement.Tilt == 2)
            {
                tangent = horizontalForward;
                normal = RotateAroundAxis(
                    new BveRouteVector3(0.0, 1.0, 0.0), tangent, cantAngle).Normalized;
            }
            else if (placement.Tilt == 3)
            {
                // Keep the sampled rail frame: both gradient and cant are inherited.
            }
            else
            {
                diagnostic = "Structure.Put の tilt は 0～3 の範囲で指定してください。";
                return false;
            }

            binormal = BveRouteVector3.Cross(normal, tangent).Normalized;
            normal = BveRouteVector3.Cross(tangent, binormal).Normalized;
        }

        position = center + binormal * placement.X +
            normal * placement.Y +
            (placement.HasBveOrientation ? new BveRouteVector3() : tangent * placement.Z);
        forward = tangent;
        up = normal;
        if (!IsFiniteVector(position))
        {
            diagnostic = "Structure.Put のワールド座標が有限範囲外です。";
            return false;
        }
        return true;
    }

    private static bool TrySampleChordTangent(
        BveTrackRailGeometry geometry,
        double centerDistance,
        double chordLength,
        out BveRouteVector3 tangent)
    {
        tangent = new BveRouteVector3();
        if (geometry == null || geometry.Samples == null ||
            geometry.Samples.Count < 2 || !IsFinite(chordLength) || chordLength <= 0.0)
            return false;

        double minDistance = geometry.Samples[0].TrackPosition;
        double maxDistance = geometry.Samples[geometry.Samples.Count - 1].TrackPosition;
        if (!IsFinite(minDistance) || !IsFinite(maxDistance) ||
            centerDistance < minDistance || centerDistance > maxDistance)
            return false;

        double backwardAvailable = centerDistance - minDistance;
        double forwardAvailable = maxDistance - centerDistance;
        double symmetricAvailable = Math.Min(
            backwardAvailable, forwardAvailable);

        // Prefer the centered chord because it gives the structure a stable
        // orientation around its placement point. At the beginning/end of a
        // route, however, a centered chord may extend outside the sampled rail.
        // In that case use a one-sided chord while keeping the structure origin
        // at the requested route distance. This is essential for repeaters
        // starting at 0m and for structures near the route terminus.
        if (symmetricAvailable > 1e-6)
        {
            double low = 0.0;
            double high = Math.Min(chordLength, symmetricAvailable);
            double measuredChord;
            if (TryMeasureCenteredChord(
                    geometry, centerDistance, high, out measuredChord) &&
                measuredChord >= chordLength - 1e-5)
            {
                return TrySolveCenteredChord(
                    geometry, centerDistance, chordLength,
                    low, high, out tangent);
            }

            // On a very tight curve, the chord distance can reach its maximum
            // before the requested span and then shrink again. Testing only at
            // halfArc == span misses a valid symmetric chord (for example, a
            // span equal to the diameter of a tight circular curve). Search
            // for the local maximum before falling back to a one-sided chord.
            double bracketLow;
            double bracketHigh;
            if (TryFindCenteredChordBracket(
                    geometry, centerDistance, high,
                    chordLength, out bracketLow, out bracketHigh))
            {
                return TrySolveCenteredChord(
                    geometry, centerDistance, chordLength,
                    bracketLow, bracketHigh, out tangent);
            }
        }

        // Use the side with more remaining route geometry first. For a
        // backward chord, reverse the vector so the result still points in
        // increasing route-distance direction.
        if (forwardAvailable >= backwardAvailable)
        {
            if (TrySampleOneSidedChord(
                geometry, centerDistance, chordLength, true,
                forwardAvailable, out tangent))
                return true;
            if (TrySampleOneSidedChord(
                geometry, centerDistance, chordLength, false,
                backwardAvailable, out tangent))
                return true;
        }
        else
        {
            if (TrySampleOneSidedChord(
                geometry, centerDistance, chordLength, false,
                backwardAvailable, out tangent))
                return true;
            if (TrySampleOneSidedChord(
                geometry, centerDistance, chordLength, true,
                forwardAvailable, out tangent))
                return true;
        }
        return false;
    }

    private static bool TryMeasureCenteredChord(
        BveTrackRailGeometry geometry,
        double centerDistance,
        double halfArc,
        out double chordDistance)
    {
        chordDistance = 0.0;
        BveRouteVector3 start, end;
        if (!IsFinite(halfArc) || halfArc < 0.0 ||
            !TrySampleCenterPosition(
                geometry, centerDistance - halfArc, out start) ||
            !TrySampleCenterPosition(
                geometry, centerDistance + halfArc, out end))
            return false;
        chordDistance = (end - start).Magnitude;
        return IsFinite(chordDistance);
    }

    private static bool TrySolveCenteredChord(
        BveTrackRailGeometry geometry,
        double centerDistance,
        double requestedChord,
        double low,
        double high,
        out BveRouteVector3 tangent)
    {
        tangent = new BveRouteVector3();
        if (!IsFinite(low) || !IsFinite(high) ||
            low < 0.0 || high < low)
            return false;

        for (int i = 0; i < 40; i++)
        {
            double middle = (low + high) * 0.5;
            double measuredChord;
            if (!TryMeasureCenteredChord(
                    geometry, centerDistance, middle, out measuredChord))
                return false;
            if (measuredChord < requestedChord)
                low = middle;
            else
                high = middle;
        }

        double halfArc = (low + high) * 0.5;
        BveRouteVector3 start, end;
        if (!TrySampleCenterPosition(
                geometry, centerDistance - halfArc, out start) ||
            !TrySampleCenterPosition(
                geometry, centerDistance + halfArc, out end))
            return false;
        tangent = (end - start).Normalized;
        return IsFiniteVector(tangent) && tangent.Magnitude > 0.5;
    }

    private static bool TryFindCenteredChordBracket(
        BveTrackRailGeometry geometry,
        double centerDistance,
        double maximumHalfArc,
        double requestedChord,
        out double bracketLow,
        out double bracketHigh)
    {
        bracketLow = 0.0;
        bracketHigh = 0.0;
        if (geometry == null || geometry.Samples == null ||
            !IsFinite(centerDistance) || !IsFinite(maximumHalfArc) ||
            !IsFinite(requestedChord) || maximumHalfArc <= 1e-6 ||
            requestedChord <= 0.0)
            return false;

        // The rail centreline is piecewise linear between generated samples.
        // Between the half-arc values where either endpoint crosses a sample,
        // the centered chord vector is linear; its magnitude is convex, so it
        // cannot exceed both endpoint measurements. Checking all breakpoints
        // therefore finds the first valid symmetric chord without assuming a
        // globally unimodal curve (an S-curve can have several local maxima).
        var breakpoints = new System.Collections.Generic.List<double>();
        breakpoints.Add(0.0);
        breakpoints.Add(maximumHalfArc);
        for (int i = 0; i < geometry.Samples.Count; i++)
        {
            BveRailSample sample = geometry.Samples[i];
            if (sample == null || !IsFinite(sample.TrackPosition))
                return false;
            double halfArc = Math.Abs(sample.TrackPosition - centerDistance);
            if (halfArc > 1e-6 && halfArc < maximumHalfArc - 1e-6)
                breakpoints.Add(halfArc);
        }
        breakpoints.Sort();

        double previousHalfArc = 0.0;
        for (int i = 1; i < breakpoints.Count; i++)
        {
            double halfArc = breakpoints[i];
            if (halfArc - previousHalfArc <= 1e-8)
                continue;

            double measuredChord;
            if (!TryMeasureCenteredChord(
                    geometry, centerDistance, halfArc, out measuredChord))
                return false;
            if (measuredChord >= requestedChord - 1e-5)
            {
                bracketLow = previousHalfArc;
                bracketHigh = halfArc;
                return true;
            }
            previousHalfArc = halfArc;
        }
        return false;
    }

    private static bool TrySampleOneSidedChord(
        BveTrackRailGeometry geometry,
        double centerDistance,
        double chordLength,
        bool forward,
        double availableDistance,
        out BveRouteVector3 tangent)
    {
        tangent = new BveRouteVector3();
        if (!IsFinite(availableDistance) || availableDistance <= 0.0)
            return false;

        BveRouteVector3 start, end;
        double low = 0.0;
        double high = availableDistance;
        if (forward)
        {
            if (!TrySampleCenterPosition(geometry, centerDistance, out start) ||
                !TrySampleCenterPosition(geometry, centerDistance + high, out end))
                return false;
        }
        else
        {
            if (!TrySampleCenterPosition(geometry, centerDistance - high, out start) ||
                !TrySampleCenterPosition(geometry, centerDistance, out end))
                return false;
        }

        if ((end - start).Magnitude < chordLength - 1e-5)
            return false;

        // Solve for the arc distance whose straight endpoint separation is the
        // requested chord length; span is not simply a distance-along-track.
        for (int i = 0; i < 40; i++)
        {
            double middle = (low + high) * 0.5;
            if (forward)
            {
                if (!TrySampleCenterPosition(geometry, centerDistance, out start) ||
                    !TrySampleCenterPosition(geometry, centerDistance + middle, out end))
                    return false;
            }
            else
            {
                if (!TrySampleCenterPosition(geometry, centerDistance - middle, out start) ||
                    !TrySampleCenterPosition(geometry, centerDistance, out end))
                    return false;
            }

            if ((end - start).Magnitude < chordLength)
                low = middle;
            else
                high = middle;
        }

        double arcDistance = (low + high) * 0.5;
        if (forward)
        {
            if (!TrySampleCenterPosition(geometry, centerDistance, out start) ||
                !TrySampleCenterPosition(geometry, centerDistance + arcDistance, out end))
                return false;
        }
        else
        {
            if (!TrySampleCenterPosition(geometry, centerDistance - arcDistance, out start) ||
                !TrySampleCenterPosition(geometry, centerDistance, out end))
                return false;
        }

        tangent = (end - start).Normalized;
        return IsFiniteVector(tangent) && tangent.Magnitude > 0.5;
    }

    /// <summary>
    /// Samples only the world-space rail centreline position. Chord endpoint
    /// calculations need this value without the full orientation frame, so
    /// they can avoid unnecessary tangent/normal orthogonalization.
    /// </summary>
    internal static bool TrySampleCenterPosition(
        BveTrackRailGeometry geometry,
        double distance,
        out BveRouteVector3 position)
    {
        position = new BveRouteVector3();
        BveRailSample a, b;
        double t;
        if (geometry == null || geometry.Samples == null ||
            !IsFinite(distance) ||
            !TryFindSampleInterval(geometry.Samples, distance, out a, out b, out t))
            return false;
        position = ReferenceEquals(a, b)
            ? a.Position : Lerp(a.Position, b.Position, t);
        return IsFiniteVector(position);
    }

    /// <summary>
    /// Finds the sample pair bracketing an absolute route distance in O(log N).
    /// Rail geometry is generated in strictly increasing TrackPosition order.
    /// Exact sample hits return the same sample for both endpoints.
    /// </summary>
    internal static bool TryFindSampleInterval(
        System.Collections.Generic.IList<BveRailSample> samples,
        double distance,
        out BveRailSample a,
        out BveRailSample b,
        out double t)
    {
        a = null;
        b = null;
        t = 0.0;
        if (samples == null || samples.Count < 2 || !IsFinite(distance))
            return false;
        BveRailSample first = samples[0];
        BveRailSample last = samples[samples.Count - 1];
        if (first == null || last == null ||
            !IsFinite(first.TrackPosition) || !IsFinite(last.TrackPosition) ||
            distance < first.TrackPosition - 1e-6 ||
            distance > last.TrackPosition + 1e-6)
            return false;

        int low = 0;
        int high = samples.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            BveRailSample sample = samples[middle];
            if (sample == null || !IsFinite(sample.TrackPosition))
                return false;
            double delta = sample.TrackPosition - distance;
            if (Math.Abs(delta) <= 1e-6)
            {
                a = b = sample;
                return true;
            }
            if (delta < 0.0) low = middle + 1;
            else high = middle - 1;
        }

        if (high < 0 || low >= samples.Count)
            return false;
        a = samples[high];
        b = samples[low];
        if (a == null || b == null ||
            !IsFinite(a.TrackPosition) || !IsFinite(b.TrackPosition) ||
            b.TrackPosition <= a.TrackPosition ||
            distance < a.TrackPosition || distance > b.TrackPosition)
        {
            a = b = null;
            return false;
        }
        t = (distance - a.TrackPosition) /
            (b.TrackPosition - a.TrackPosition);
        return IsFinite(t) && t >= 0.0 && t <= 1.0;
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

    private static BveRouteVector3 Lerp(BveRouteVector3 a, BveRouteVector3 b, double t)
    {
        return a * (1.0 - t) + b * t;
    }

    private static double Dot(BveRouteVector3 a, BveRouteVector3 b)
    {
        return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }

    private static bool IsFiniteVector(BveRouteVector3 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// Creates one visible model instance for each Structure.Put placement.
/// Models are copied by sharing parsed Unity meshes/materials, not re-parsed.
/// </summary>
public static class BveStructurePlacementSceneBuilder
{
    private const int MaxCachedLongitudinalSamples = 8192;

    private struct BetweenRailPositionPair
    {
        public BveRouteVector3 Rail1;
        public BveRouteVector3 Rail2;
        public BveRouteVector3 Forward1;
        public BveRouteVector3 Up1;
    }

    /// <summary>
    /// Builds placed scenery in bounded batches. Each batch is a child root with
    /// its own shared LOD controller, so the Unity-heavy instantiation work is
    /// spread across frames instead of blocking one long frame.
    /// </summary>
    public static System.Collections.IEnumerator BuildIncrementally(
        BveStructureModelLoadResult source,
        BveStructurePlacementCatalog placements,
        System.Collections.Generic.IList<BveTrackRailGeometry> railGeometries,
        System.Action<int, int> progress,
        System.Action<BveStructureModelLoadResult> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        var result = new BveStructureModelLoadResult();
        var ownedMeshSet = new System.Collections.Generic.HashSet<Mesh>();
        if (source != null)
        {
            foreach (System.Collections.Generic.KeyValuePair<string, int> pair
                in source.StructureKeyToIndex)
                result.StructureKeyToIndex[pair.Key] = pair.Value;
            if (source.Textures != null) result.Textures.AddRange(source.Textures);
            if (source.Meshes != null)
            {
                for (int i = 0; i < source.Meshes.Count; i++)
                {
                    Mesh mesh = source.Meshes[i];
                    if (mesh != null && ownedMeshSet.Add(mesh))
                        result.Meshes.Add(mesh);
                }
            }
            if (source.Materials != null) result.Materials.AddRange(source.Materials);
        }
        if (source == null || !source.IsValid || source.Models == null)
        {
            result.Diagnostics.Add("配置元のStructureモデルがありません。");
            completed(result);
            yield break;
        }
        if (placements == null || placements.Placements == null)
        {
            result.Diagnostics.Add("Structure.Put カタログがありません。");
            completed(result);
            yield break;
        }

        GameObject root = new GameObject("BVE Placed Structure World (Incremental)");
        var generatedMeshesForCleanup = new System.Collections.Generic.List<Mesh>();
        bool ownershipTransferred = false;
        try
        {
        // Imported source resources are already registered once in the
        // aggregate result above. Each batch now reports only newly generated
        // PutBetween meshes, avoiding a complete source-model scan per batch.

        // One controller owns every incremental batch. Creating a new
        // Update-driven LOD manager for each 32 placements scales component
        // count with route length (thousands on long repeater sections).
        BveDistanceLodController sharedLodManager =
            root.AddComponent<BveDistanceLodController>();

        // Reuse the expensive source-template component and rail lookups across
        // batches. Rebuilding these dictionaries for every 32 placements made
        // large scenery routes repeatedly scan every imported model and rail.
        var sharedRailGeometryByIndex =
            new System.Collections.Generic.Dictionary<int, BveTrackRailGeometry>();
        if (railGeometries != null)
        {
            for (int railIndex = 0; railIndex < railGeometries.Count; railIndex++)
            {
                BveTrackRailGeometry geometry = railGeometries[railIndex];
                if (geometry == null ||
                    sharedRailGeometryByIndex.ContainsKey(geometry.RailIndex))
                    continue;
                sharedRailGeometryByIndex.Add(geometry.RailIndex, geometry);
            }
        }
        var sharedTemplateFilters =
            new System.Collections.Generic.Dictionary<GameObject, MeshFilter[]>();
        var sharedTemplateRenderers =
            new System.Collections.Generic.Dictionary<GameObject, Renderer[]>();

        int total = placements.Placements.Count;
        const int batchSize = 32;
        result.TotalPlacementCommandCount = total;
        int batchCount = Math.Max(1, (total + batchSize - 1) / batchSize);
        for (int batchIndex = 0; batchIndex < batchCount; batchIndex++)
        {
            int first = batchIndex * batchSize;
            int end = Math.Min(total, first + batchSize);
            // Process a range of the original catalog directly. Copying the
            // full Track List dictionary and building a temporary placement
            // catalog for every 32 commands adds cost without changing data.
            BveStructureModelLoadResult part = BuildInternal(
                source, placements, railGeometries,
                sharedRailGeometryByIndex,
                sharedTemplateFilters,
                sharedTemplateRenderers,
                first, end,
                batchIndex == 0,
                sharedLodManager);
            if (part != null)
            {
                if (part.Diagnostics != null) result.Diagnostics.AddRange(part.Diagnostics);
                if (part.Root != null)
                    part.Root.transform.SetParent(root.transform, false);
                // BuildInternal carries source-owned meshes as well as any
                // PutBetween meshes generated in this batch. The source meshes
                // were registered once above; transfer only new references.
                if (part.Meshes != null)
                {
                    for (int meshIndex = 0; meshIndex < part.Meshes.Count; meshIndex++)
                    {
                        Mesh mesh = part.Meshes[meshIndex];
                        if (mesh != null && ownedMeshSet.Add(mesh))
                        {
                            result.Meshes.Add(mesh);
                            generatedMeshesForCleanup.Add(mesh);
                        }
                    }
                }
                if (part.Templates != null)
                {
                    foreach (System.Collections.Generic.KeyValuePair<int,
                        System.Collections.Generic.List<GameObject>> pair in part.Templates)
                        result.Templates[pair.Key] = pair.Value;
                }
                if (part.Models != null)
                {
                    foreach (System.Collections.Generic.KeyValuePair<int,
                        System.Collections.Generic.List<GameObject>> pair in part.Models)
                    {
                        System.Collections.Generic.List<GameObject> combined;
                        if (!result.Models.TryGetValue(pair.Key, out combined))
                        {
                            combined = new System.Collections.Generic.List<GameObject>();
                            result.Models[pair.Key] = combined;
                        }
                        if (pair.Value != null) combined.AddRange(pair.Value);
                    }
                }
                result.CreatedMeshInstanceCount += part.CreatedMeshInstanceCount;
            }

            progress(end, total);
            // Yield after every batch, including an empty-placement template pass.
            yield return null;
        }

        if (total > 0)
            result.Diagnostics.Add("ストラクチャ配置結果: " +
                result.CreatedMeshInstanceCount + " Mesh instances / " +
                total + " placement commands。");
        if (total > 0 && result.CreatedMeshInstanceCount == 0)
            result.Diagnostics.Add("警告: ストラクチャ配置コマンド " + total +
                " 件すべてが失敗しました。線路・景色は表示されません。" +
                "直前の診断でキー解決・Rail解決・モデル読込の失敗を確認してください。");
        result.Root = root;
        result.IsValid = result.Templates.Count > 0 || result.Models.Count > 0;
        if (!result.IsValid)
        {
            UnityEngine.Object.Destroy(root);
            result.Root = null;
            for (int i = 0; i < generatedMeshesForCleanup.Count; i++)
            {
                Mesh generated = generatedMeshesForCleanup[i];
                if (generated != null)
                {
                    result.Meshes.Remove(generated);
                    UnityEngine.Object.Destroy(generated);
                }
            }
            generatedMeshesForCleanup.Clear();
        }

        // From this point the caller owns the combined root, source resources,
        // and any PutBetween meshes returned in the result.
        ownershipTransferred = true;
        completed(result);
        }
        finally
        {
            // Disposing/stopping the coroutine before completion must not leave
            // partial scenery roots or runtime-deformed meshes in the scene.
            if (!ownershipTransferred)
            {
                if (root != null)
                    UnityEngine.Object.Destroy(root);
                for (int i = 0; i < generatedMeshesForCleanup.Count; i++)
                    if (generatedMeshesForCleanup[i] != null)
                        UnityEngine.Object.Destroy(generatedMeshesForCleanup[i]);
                generatedMeshesForCleanup.Clear();
            }
        }
    }

    /// <summary>
    /// Builds one distance chunk of placements for streaming scenery. Unlike
    /// BuildIncrementally this never reparents or deactivates the source
    /// templates: they stay in the caller's template cache so later chunks
    /// can clone them again after this chunk is evicted. The returned result
    /// owns only the chunk root and any PutBetween meshes generated for it.
    /// Diagnostics are capped because a chunk can contain thousands of
    /// placements failing for the same reason.
    /// </summary>
    public static System.Collections.IEnumerator BuildChunkIncrementally(
        BveStructureModelLoadResult source,
        System.Collections.Generic.IList<BveStructurePlacement> placements,
        System.Collections.Generic.Dictionary<string, int> trackKeyToRailIndex,
        System.Collections.Generic.IList<BveTrackRailGeometry> railGeometries,
        BveDistanceLodController sharedLodManager,
        System.Collections.Generic.Dictionary<GameObject, MeshFilter[]> sharedTemplateFilters,
        System.Collections.Generic.Dictionary<GameObject, Renderer[]> sharedTemplateRenderers,
        System.Action<int, int> progress,
        System.Action<BveStructureModelLoadResult> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        var result = new BveStructureModelLoadResult();
        if (source == null || source.Models == null)
        {
            result.Diagnostics.Add("配置元のStructureモデルがありません。");
            completed(result);
            yield break;
        }

        var catalog = new BveStructurePlacementCatalog();
        if (placements != null)
            catalog.Placements.AddRange(placements);
        if (trackKeyToRailIndex != null)
        {
            foreach (System.Collections.Generic.KeyValuePair<string, int> pair
                in trackKeyToRailIndex)
                catalog.TrackKeyToRailIndex[pair.Key] = pair.Value;
        }
        foreach (System.Collections.Generic.KeyValuePair<string, int> pair
            in source.StructureKeyToIndex)
            result.StructureKeyToIndex[pair.Key] = pair.Value;

        GameObject root = new GameObject("BVE Scenery Chunk");
        var generatedMeshes = new System.Collections.Generic.List<Mesh>();
        var ownedMeshSet = new System.Collections.Generic.HashSet<Mesh>();
        bool ownershipTransferred = false;
        const int MaxChunkDiagnostics = 100;
        int suppressedDiagnostics = 0;
        try
        {
            var railGeometryByIndex =
                new System.Collections.Generic.Dictionary<int, BveTrackRailGeometry>();
            if (railGeometries != null)
            {
                for (int i = 0; i < railGeometries.Count; i++)
                {
                    BveTrackRailGeometry geometry = railGeometries[i];
                    if (geometry == null ||
                        railGeometryByIndex.ContainsKey(geometry.RailIndex))
                        continue;
                    railGeometryByIndex.Add(geometry.RailIndex, geometry);
                }
            }

            int total = catalog.Placements.Count;
            result.TotalPlacementCommandCount = total;
            const int batchSize = 32;
            int batchCount = Math.Max(1, (total + batchSize - 1) / batchSize);
            for (int batchIndex = 0; batchIndex < batchCount; batchIndex++)
            {
                int first = batchIndex * batchSize;
                int end = Math.Min(total, first + batchSize);
                BveStructureModelLoadResult part = BuildInternal(
                    source, catalog, railGeometries,
                    railGeometryByIndex,
                    sharedTemplateFilters,
                    sharedTemplateRenderers,
                    first, end,
                    false,
                    sharedLodManager,
                    true);
                if (part != null)
                {
                    if (part.Diagnostics != null)
                    {
                        for (int i = 0; i < part.Diagnostics.Count; i++)
                        {
                            if (result.Diagnostics.Count < MaxChunkDiagnostics)
                                result.Diagnostics.Add(part.Diagnostics[i]);
                            else
                                suppressedDiagnostics++;
                        }
                    }
                    if (part.Root != null)
                        part.Root.transform.SetParent(root.transform, false);
                    if (part.Meshes != null)
                    {
                        for (int i = 0; i < part.Meshes.Count; i++)
                        {
                            Mesh mesh = part.Meshes[i];
                            if (mesh != null && ownedMeshSet.Add(mesh))
                            {
                                result.Meshes.Add(mesh);
                                generatedMeshes.Add(mesh);
                            }
                        }
                    }
                    result.CreatedMeshInstanceCount +=
                        part.CreatedMeshInstanceCount;
                }
                progress(end, total);
                yield return null;
            }

            if (suppressedDiagnostics > 0)
                result.Diagnostics.Add("ほか配置診断 " +
                    suppressedDiagnostics + " 件を省略しました。");
            result.Root = root;
            result.IsValid = true;
            ownershipTransferred = true;
            completed(result);
        }
        finally
        {
            if (!ownershipTransferred)
            {
                if (root != null)
                    UnityEngine.Object.Destroy(root);
                for (int i = 0; i < generatedMeshes.Count; i++)
                    if (generatedMeshes[i] != null)
                        UnityEngine.Object.Destroy(generatedMeshes[i]);
                generatedMeshes.Clear();
            }
        }
    }

    public static BveStructureModelLoadResult BuildFreeObj(
        BveStructureModelLoadResult source,
        BveFreeObjCatalog freeObjects,
        System.Collections.Generic.IList<BveTrackRailGeometry> railGeometries)
    {
        var converted = new BveStructurePlacementCatalog();
        if (freeObjects != null)
        {
            for (int i = 0; i < freeObjects.Placements.Count; i++)
            {
                BveFreeObjPlacement item = freeObjects.Placements[i];
                if (item == null) continue;
                converted.Placements.Add(new BveStructurePlacement
                {
                    StructureIndex = item.Index, RailIndex = item.RailIndex,
                    X = item.X, Y = item.Y, Z = item.Z,
                    TrackPosition = item.TrackPosition,
                    SourcePath = item.SourcePath, LineNumber = item.LineNumber
                });
            }
            converted.Diagnostics.AddRange(freeObjects.Diagnostics);
        }
        return Build(source, converted, railGeometries);
    }

    public static BveStructureModelLoadResult Build(
        BveStructureModelLoadResult source,
        BveStructurePlacementCatalog placements,
        System.Collections.Generic.IList<BveTrackRailGeometry> railGeometries)
    {
        int placementCount = placements == null || placements.Placements == null
            ? 0 : placements.Placements.Count;
        BveStructureModelLoadResult result = BuildInternal(
            source, placements, railGeometries,
            null, null, null,
            0, placementCount, true, null);
        CopySourceResources(source, result);
        return result;
    }

    private static void CopySourceResources(
        BveStructureModelLoadResult source,
        BveStructureModelLoadResult result)
    {
        if (source == null || result == null) return;
        foreach (System.Collections.Generic.KeyValuePair<string, int> pair
            in source.StructureKeyToIndex)
            result.StructureKeyToIndex[pair.Key] = pair.Value;
        if (source.Textures != null)
            result.Textures.AddRange(source.Textures);
        if (source.Meshes != null)
            result.Meshes.InsertRange(0, source.Meshes);
        if (source.Materials != null)
            result.Materials.AddRange(source.Materials);
    }

    private static BveStructureModelLoadResult BuildInternal(
        BveStructureModelLoadResult source,
        BveStructurePlacementCatalog placements,
        System.Collections.Generic.IList<BveTrackRailGeometry> railGeometries,
        System.Collections.Generic.Dictionary<int, BveTrackRailGeometry> sharedRailGeometryByIndex,
        System.Collections.Generic.Dictionary<GameObject, MeshFilter[]> sharedTemplateFilters,
        System.Collections.Generic.Dictionary<GameObject, Renderer[]> sharedTemplateRenderers,
        int firstPlacementIndex,
        int endPlacementIndex,
        bool prepareTemplates,
        BveDistanceLodController sharedLodManager,
        bool suppressSummaryDiagnostics = false)
    {
        var result = new BveStructureModelLoadResult();
        if (source == null || !source.IsValid || source.Models == null)
        {
            result.Diagnostics.Add("配置元のStructureモデルがありません。");
            return result;
        }
        if (placements == null || placements.Placements == null)
        {
            result.Diagnostics.Add("Structure.Put カタログがありません。");
            return result;
        }
        if (firstPlacementIndex < 0 ||
            endPlacementIndex < firstPlacementIndex ||
            endPlacementIndex > placements.Placements.Count)
        {
            result.Diagnostics.Add("Structure.Put の処理範囲が不正です。");
            return result;
        }
        // Build a rail-index lookup once. A route can contain many placement
        // commands, and scanning every rail for every command made placement
        // cost grow with both placement count and rail count.
        System.Collections.Generic.Dictionary<int, BveTrackRailGeometry>
            railGeometryByIndex = sharedRailGeometryByIndex;
        if (railGeometryByIndex == null)
        {
            railGeometryByIndex =
                new System.Collections.Generic.Dictionary<int, BveTrackRailGeometry>();
            if (railGeometries != null)
            {
                for (int railIndex = 0; railIndex < railGeometries.Count; railIndex++)
                {
                    BveTrackRailGeometry geometry = railGeometries[railIndex];
                    if (geometry == null ||
                        railGeometryByIndex.ContainsKey(geometry.RailIndex))
                        continue;
                    railGeometryByIndex.Add(geometry.RailIndex, geometry);
                }
            }
        }

        // Incremental batches share these caches so each imported template is
        // inspected only once, even when thousands of placement commands exist.
        var templateFilters = sharedTemplateFilters ??
            new System.Collections.Generic.Dictionary<GameObject, MeshFilter[]>();
        var templateRenderers = sharedTemplateRenderers ??
            new System.Collections.Generic.Dictionary<GameObject, Renderer[]>();

        GameObject root = null;
        // PutBetween creates a new, deformed Mesh for each placement. Keep
        // those meshes separate from source-owned template meshes until the
        // whole scene build succeeds, then transfer ownership to the result.
        var generatedBetweenMeshes = new System.Collections.Generic.List<Mesh>();
        try
        {
            root = new GameObject("BVE Placed Structure World");
            // The incremental builder supplies its scene-wide manager; the
            // synchronous builder keeps a manager local to its single root.
            BveDistanceLodController lodManager = sharedLodManager;
            if (lodManager == null)
                lodManager = root.AddComponent<BveDistanceLodController>();

            // Keep the original model meshes as hidden templates. Signal.Put
            // refers to Structure List keys directly and must still be able
            // to instantiate those models even when no Structure.Put uses them.
            if (prepareTemplates)
            {
                foreach (System.Collections.Generic.KeyValuePair<int, System.Collections.Generic.List<GameObject>> pair
                    in source.Models)
                {
                    if (pair.Value == null) continue;
                    result.Templates[pair.Key] = pair.Value;
                    for (int templateIndex = 0; templateIndex < pair.Value.Count; templateIndex++)
                    {
                        GameObject template = pair.Value[templateIndex];
                        if (template == null) continue;
                        template.transform.SetParent(root.transform, false);
                        // Imported .x Frame roots often have no root renderer:
                        // their MeshFilters and Renderers live under Frame nodes.
                        // Cache the complete subtree, then deactivate only the
                        // template root. Renderer.enabled remains authored state,
                        // so another Build call can still clone it faithfully.
                        MeshFilter[] hierarchyFilters =
                            template.GetComponentsInChildren<MeshFilter>(true);
                        Renderer[] hierarchyRenderers =
                            template.GetComponentsInChildren<Renderer>(true);
                        templateFilters[template] = hierarchyFilters;
                        templateRenderers[template] = hierarchyRenderers;
                        template.SetActive(false);
                    }
                }
            }

            result.TotalPlacementCommandCount =
                endPlacementIndex - firstPlacementIndex;
            for (int i = firstPlacementIndex; i < endPlacementIndex; i++)
            {
                BveStructurePlacement placement = placements.Placements[i];
                int resolvedStructureIndex = placement.StructureIndex;
                if (!string.IsNullOrEmpty(placement.StructureKey))
                {
                    if (!source.StructureKeyToIndex.TryGetValue(
                        placement.StructureKey, out resolvedStructureIndex))
                    {
                        result.Diagnostics.Add("Structure[key].Put: Structure List に key '" +
                            placement.StructureKey + "' がありません。");
                        continue;
                    }
                }
                System.Collections.Generic.List<GameObject> templates;
                if (!source.Models.TryGetValue(resolvedStructureIndex, out templates) ||
                    templates == null || templates.Count == 0)
                {
                    result.Diagnostics.Add("Structure.Put: Structure.Load(" +
                        resolvedStructureIndex + ") のモデルがありません。");
                    continue;
                }

                int placementRailIndex = placement.RailIndex;
                if (!string.IsNullOrEmpty(placement.RailKey))
                {
                    // BVE5 track keys are arbitrary strings and real routes
                    // routinely use numeric keys (Track['1'], Track['7'],
                    // ...). The named-track map must win over parsing the
                    // key as a legacy Rail(index); otherwise Put(7, ...)
                    // looks for a non-existent Rail 7 geometry and the
                    // structure is silently dropped. Key "0" is the own
                    // track and is not in the named map, so it still falls
                    // through to the numeric parse.
                    int resolvedRail;
                    if (placements.TrackKeyToRailIndex.TryGetValue(
                        placement.RailKey, out resolvedRail))
                        placementRailIndex = resolvedRail;
                    else if (int.TryParse(placement.RailKey, out resolvedRail) &&
                        resolvedRail >= 0)
                        placementRailIndex = resolvedRail;
                    else
                    {
                        result.Diagnostics.Add("Structure[key].Put: Track List に trackKey '" +
                            placement.RailKey + "' がありません。");
                        continue;
                    }
                }

                int betweenRailIndex = -1;
                if (placement.IsBetween &&
                    !TryResolveRailKey(placement.RailKey2,
                        placements.TrackKeyToRailIndex, out betweenRailIndex))
                {
                    result.Diagnostics.Add("Structure[key].PutBetween: Track List に trackKey '" +
                        placement.RailKey2 + "' がありません。");
                    continue;
                }

                BveTrackRailGeometry referenceRail;
                railGeometryByIndex.TryGetValue(placementRailIndex, out referenceRail);
                BveTrackRailGeometry betweenRail = null;
                if (placement.IsBetween)
                    railGeometryByIndex.TryGetValue(betweenRailIndex, out betweenRail);
                if (referenceRail == null || (placement.IsBetween && betweenRail == null))
                {
                    result.Diagnostics.Add(placement.IsBetween
                        ? "Structure.PutBetween: 2本の配置先 Rail geometry がそろっていません。"
                        : "Structure.Put: Rail " + placementRailIndex +
                            " の geometry がありません。");
                    continue;
                }

                BveRouteVector3 position = new BveRouteVector3();
                BveRouteVector3 forward = new BveRouteVector3(0.0, 0.0, 1.0);
                BveRouteVector3 up = new BveRouteVector3(0.0, 1.0, 0.0);
                string diagnostic = string.Empty;
                if (!placement.IsBetween &&
                    !BveStructurePlacementTransform.TryEvaluate(
                        referenceRail, placement, out position, out forward, out up, out diagnostic))
                {
                    result.Diagnostics.Add("Structure.Put(" + resolvedStructureIndex +
                        ") Rail " + placementRailIndex + " @ " +
                        placement.TrackPosition + "m: " + diagnostic);
                    continue;
                }

                // PutBetween spans the complete logical Structure, which may
                // be represented by one Frame root or several mesh GameObjects
                // when the .x file has no Frame hierarchy. Compute one common
                // lateral range before creating any instance.
                float placementModelMinX = 0f;
                float placementModelMaxX = 0f;
                if (placement.IsBetween)
                {
                    var placementMeshFilters = new List<MeshFilter>();
                    bool hasSkinnedRenderer = false;
                    for (int sourceTemplateIndex = 0;
                        sourceTemplateIndex < templates.Count;
                        sourceTemplateIndex++)
                    {
                        GameObject sourceTemplate = templates[sourceTemplateIndex];
                        if (sourceTemplate == null) continue;
                        if (sourceTemplate.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0)
                        {
                            hasSkinnedRenderer = true;
                            break;
                        }

                        MeshFilter[] sourceTemplateFilters;
                        if (!templateFilters.TryGetValue(
                            sourceTemplate, out sourceTemplateFilters) ||
                            sourceTemplateFilters == null)
                        {
                            sourceTemplateFilters =
                                sourceTemplate.GetComponentsInChildren<MeshFilter>(true);
                            templateFilters[sourceTemplate] = sourceTemplateFilters;
                        }
                        if (sourceTemplateFilters != null)
                            placementMeshFilters.AddRange(sourceTemplateFilters);
                    }

                    if (hasSkinnedRenderer)
                    {
                        result.Diagnostics.Add("Structure.PutBetween(" +
                            (placement.StructureKey ?? resolvedStructureIndex.ToString()) +
                            ") @ " + placement.TrackPosition +
                            "m: SkinnedMeshRenderer を含むモデルは現在のPutBetween変形対象外です。");
                        continue;
                    }
                    if (!TryGetModelMeshXBounds(
                        placementMeshFilters.ToArray(),
                        out placementModelMinX,
                        out placementModelMaxX,
                        out diagnostic))
                    {
                        result.Diagnostics.Add("Structure.PutBetween(" +
                            (placement.StructureKey ?? resolvedStructureIndex.ToString()) +
                            ") @ " + placement.TrackPosition + "m: " + diagnostic);
                        continue;
                    }
                }

                for (int templateIndex = 0; templateIndex < templates.Count; templateIndex++)
                {
                    GameObject template = templates[templateIndex];
                    if (template == null) continue;

                    MeshFilter[] sourceFilters;
                    if (!templateFilters.TryGetValue(template, out sourceFilters) ||
                        sourceFilters == null)
                        sourceFilters = template.GetComponentsInChildren<MeshFilter>(true);
                    Renderer[] sourceRenderers;
                    if (!templateRenderers.TryGetValue(template, out sourceRenderers) ||
                        sourceRenderers == null)
                        sourceRenderers = template.GetComponentsInChildren<Renderer>(true);
                    if (sourceRenderers == null || sourceRenderers.Length == 0)
                    {
                        result.Diagnostics.Add("Structure.Load(" + resolvedStructureIndex +
                            ") のモデル階層に Renderer がありません。");
                        continue;
                    }

                    GameObject instance = UnityEngine.Object.Instantiate(template);
                    if (instance == null)
                    {
                        result.Diagnostics.Add("Structure.Load(" + resolvedStructureIndex +
                            ") のモデル階層を複製できませんでした。");
                        continue;
                    }
                    instance.name = "Structure " + resolvedStructureIndex + " @ " +
                        placement.TrackPosition + "m Model " + templateIndex;
                    instance.SetActive(true);
                    instance.transform.SetParent(root.transform, false);
                    BveXAnimationRuntime sourceAnimation =
                        template.GetComponent<BveXAnimationRuntime>();
                    if (sourceAnimation != null && sourceAnimation.IsInitialized)
                    {
                        BveXAnimationRuntime instanceAnimation =
                            instance.GetComponent<BveXAnimationRuntime>();
                        if (instanceAnimation == null)
                            instanceAnimation =
                                instance.AddComponent<BveXAnimationRuntime>();
                        if (!instanceAnimation.RebindFromClone(
                            sourceAnimation, instance, out diagnostic))
                            result.Diagnostics.Add(
                                "Structure.Load(" + resolvedStructureIndex +
                                ") の配置先AnimationSetを再結合できません: " + diagnostic);
                    }

                    int generatedMeshStart = generatedBetweenMeshes.Count;
                    bool placementFailed = false;
                    if (placement.IsBetween && !placementFailed)
                    {
                        MeshFilter[] instanceFilters =
                            instance.GetComponentsInChildren<MeshFilter>(true);
                        if (sourceFilters.Length == 0 ||
                            instanceFilters.Length != sourceFilters.Length)
                        {
                            result.Diagnostics.Add("Structure.PutBetween(" +
                                (placement.StructureKey ?? resolvedStructureIndex.ToString()) +
                                ") @ " + placement.TrackPosition +
                                "m: Frame階層内のMeshFilter構成が複製前後で一致しません。");
                            placementFailed = true;
                        }
                        else
                        {
                            var deformedMeshes = new List<Mesh>(sourceFilters.Length);
                            for (int filterIndex = 0;
                                filterIndex < sourceFilters.Length; filterIndex++)
                            {
                                MeshFilter sourceFilter = sourceFilters[filterIndex];
                                if (sourceFilter == null || sourceFilter.sharedMesh == null)
                                {
                                    diagnostic = "Frame階層内のMeshFilterまたはMeshがありません。";
                                    placementFailed = true;
                                    break;
                                }

                                Mesh deformedMesh;
                                if (!TryBuildBetweenMesh(
                                    sourceFilter.sharedMesh,
                                    referenceRail, betweenRail, placement,
                                    placementModelMinX, placementModelMaxX,
                                    out deformedMesh, out diagnostic))
                                {
                                    placementFailed = true;
                                    break;
                                }
                                deformedMeshes.Add(deformedMesh);
                            }

                            if (placementFailed)
                            {
                                for (int generatedIndex = 0;
                                    generatedIndex < deformedMeshes.Count;
                                    generatedIndex++)
                                    if (deformedMeshes[generatedIndex] != null)
                                        UnityEngine.Object.Destroy(deformedMeshes[generatedIndex]);
                                result.Diagnostics.Add("Structure.PutBetween(" +
                                    (placement.StructureKey ?? resolvedStructureIndex.ToString()) +
                                    ") @ " + placement.TrackPosition + "m: " + diagnostic);
                            }
                            else
                            {
                                for (int filterIndex = 0;
                                    filterIndex < instanceFilters.Length; filterIndex++)
                                {
                                    instanceFilters[filterIndex].sharedMesh =
                                        deformedMeshes[filterIndex];
                                    generatedBetweenMeshes.Add(deformedMeshes[filterIndex]);
                                }
                            }
                        }

                        // Mesh vertices now contain their route/world positions.
                        // Keep the full Frame subtree but don't apply the rail pose twice.
                        instance.transform.position = new Vector3(0.0f, 0.0f, 0.0f);
                        instance.transform.rotation = Quaternion.identity;
                    }
                    else
                    {
                        instance.transform.position = new Vector3(
                            (float)position.X, (float)position.Y, (float)position.Z);
                        instance.transform.rotation = Quaternion.LookRotation(
                            new Vector3((float)forward.X, (float)forward.Y, (float)forward.Z),
                            new Vector3((float)up.X, (float)up.Y, (float)up.Z));
                        if (placement.HasBveOrientation)
                        {
                            instance.transform.rotation = instance.transform.rotation *
                                Quaternion.Euler(
                                    (float)placement.RotationX,
                                    (float)placement.RotationY,
                                    (float)placement.RotationZ);
                        }
                    }

                    if (placementFailed)
                    {
                        UnityEngine.Object.Destroy(instance);
                        continue;
                    }

                    Renderer[] instanceRenderers =
                        instance.GetComponentsInChildren<Renderer>(true);
                    int activeRendererCount = 0;
                    for (int rendererIndex = 0;
                        rendererIndex < instanceRenderers.Length;
                        rendererIndex++)
                    {
                        Renderer renderer = instanceRenderers[rendererIndex];
                        if (renderer == null) continue;
                        BveShadowRuntime.ConfigureRenderer(renderer);
                        if (!renderer.enabled) continue;
                        lodManager.Register(renderer.transform, renderer);
                        activeRendererCount++;
                    }

                    if (activeRendererCount == 0)
                    {
                        UnityEngine.Object.Destroy(instance);
                        for (int generatedIndex = generatedMeshStart;
                            generatedIndex < generatedBetweenMeshes.Count;
                            generatedIndex++)
                            if (generatedBetweenMeshes[generatedIndex] != null)
                                UnityEngine.Object.Destroy(generatedBetweenMeshes[generatedIndex]);
                        if (generatedBetweenMeshes.Count > generatedMeshStart)
                            generatedBetweenMeshes.RemoveRange(
                                generatedMeshStart,
                                generatedBetweenMeshes.Count - generatedMeshStart);
                        result.Diagnostics.Add("Structure.Load(" + resolvedStructureIndex +
                            ") の配置先モデルに有効なRendererがありません。");
                        continue;
                    }

                    if (!result.Models.ContainsKey(resolvedStructureIndex))
                        result.Models[resolvedStructureIndex] =
                            new System.Collections.Generic.List<GameObject>();
                    result.Models[resolvedStructureIndex].Add(instance);
                    result.CreatedMeshInstanceCount += activeRendererCount;
                }
            }

            if (!suppressSummaryDiagnostics &&
                result.TotalPlacementCommandCount > 0)
                result.Diagnostics.Add("ストラクチャ配置結果: " +
                    result.CreatedMeshInstanceCount + " Mesh instances / " +
                    result.TotalPlacementCommandCount + " placement commands。");
            if (!suppressSummaryDiagnostics &&
                result.TotalPlacementCommandCount > 0 &&
                result.CreatedMeshInstanceCount == 0)
                result.Diagnostics.Add("警告: ストラクチャ配置コマンド " +
                    result.TotalPlacementCommandCount +
                    " 件すべてが失敗しました。線路・景色は表示されません。" +
                    "直前の診断でキー解決・Rail解決・モデル読込の失敗を確認してください。");

            result.IsValid = result.Templates.Count > 0 || result.Models.Count > 0;
            if (!result.IsValid)
            {
                UnityEngine.Object.Destroy(root);
                for (int i = 0; i < generatedBetweenMeshes.Count; i++)
                    if (generatedBetweenMeshes[i] != null)
                        UnityEngine.Object.Destroy(generatedBetweenMeshes[i]);
                generatedBetweenMeshes.Clear();
                result.Root = null;
                return result;
            }

            // The caller now owns these runtime-generated meshes and will
            // release them through BveStructureModelLoader.DestroyOwnedResources.
            result.Meshes.AddRange(generatedBetweenMeshes);
            generatedBetweenMeshes.Clear();
            result.Root = root;
            return result;
        }
        catch (Exception ex)
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            for (int i = 0; i < generatedBetweenMeshes.Count; i++)
                if (generatedBetweenMeshes[i] != null)
                    UnityEngine.Object.Destroy(generatedBetweenMeshes[i]);
            generatedBetweenMeshes.Clear();
            result.Diagnostics.Add("Structure.Put の3D配置中に例外が発生しました: " + ex.Message);
            return result;
        }
    }
    private static bool TryResolveRailKey(
        string key,
        System.Collections.Generic.Dictionary<string, int> namedTracks,
        out int railIndex)
    {
        railIndex = 0;
        if (string.IsNullOrWhiteSpace(key)) return false;
        // Named tracks win over the numeric parse: real BVE5 routes use
        // numeric track keys such as Track['7'].
        if (namedTracks != null && namedTracks.TryGetValue(key, out railIndex))
            return true;
        return int.TryParse(key, out railIndex) && railIndex >= 0;
    }

    private static bool TryGetModelMeshXBounds(
        MeshFilter[] meshFilters,
        out float minX,
        out float maxX,
        out string diagnostic)
    {
        minX = 0f;
        maxX = 0f;
        diagnostic = string.Empty;
        if (meshFilters == null || meshFilters.Length == 0)
        {
            diagnostic = "PutBetween の対象モデルに MeshFilter がありません。";
            return false;
        }

        minX = float.MaxValue;
        maxX = float.MinValue;
        bool foundVertex = false;
        for (int filterIndex = 0; filterIndex < meshFilters.Length; filterIndex++)
        {
            MeshFilter filter = meshFilters[filterIndex];
            if (filter == null || filter.sharedMesh == null)
            {
                diagnostic = "PutBetween 対象モデルに MeshFilter または Mesh がありません。";
                return false;
            }
            Vector3[] vertices = filter.sharedMesh.vertices;
            if (vertices == null || vertices.Length == 0) continue;
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                float x = vertices[vertexIndex].x;
                if (!IsFinite(x))
                {
                    diagnostic = "PutBetween 対象モデルに不正な X 座標があります。";
                    return false;
                }
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                foundVertex = true;
            }
        }

        if (!foundVertex || maxX - minX < 1e-5f)
        {
            diagnostic = "PutBetween 対象モデル全体の X 幅が 0 または不正です。";
            return false;
        }
        return true;
    }

    private static bool TryBuildBetweenMesh(
        Mesh sourceMesh,
        BveTrackRailGeometry rail1,
        BveTrackRailGeometry rail2,
        BveStructurePlacement placement,
        float modelMinX,
        float modelMaxX,
        out Mesh deformedMesh,
        out string diagnostic)
    {
        deformedMesh = null;
        diagnostic = string.Empty;
        if (sourceMesh == null)
        {
            diagnostic = "元の Mesh がありません。";
            return false;
        }
        Vector3[] vertices = sourceMesh.vertices;
        Color[] sourceColors = sourceMesh.colors;
        if (vertices == null || vertices.Length == 0)
        {
            diagnostic = "PutBetween 対象 Mesh に頂点がありません。";
            return false;
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 vertex = vertices[i];
            if (!IsFinite(vertex.x) || !IsFinite(vertex.y) || !IsFinite(vertex.z))
            {
                diagnostic = "PutBetween 対象 Mesh に有限範囲外の頂点があります。";
                return false;
            }
        }
        float minX = modelMinX;
        float maxX = modelMaxX;
        if (!IsFinite(minX) || !IsFinite(maxX) || maxX - minX < 1e-5f)
        {
            diagnostic = "PutBetween 対象モデル全体の X 幅が 0 または不正です。";
            return false;
        }

        Vector3[] transformed = new Vector3[vertices.Length];
        // PutBetween uses only the rail centreline position at each vertex Z.
        // Cache repeated cross-section positions (common in platform/bridge
        // meshes) and cap the cache so unusually dense unique-Z meshes cannot
        // allocate an unbounded dictionary on Android.
        var railPositionCache =
            new System.Collections.Generic.Dictionary<float, BetweenRailPositionPair>();
        // One reusable descriptor avoids a per-vertex allocation. Each cached
        // Z still evaluates both full rail frames, preserving cant/gradient
        // orientation exactly as the original PutBetween implementation did.
        var samplePlacement = new BveStructurePlacement();
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 vertex = vertices[i];
            BetweenRailPositionPair railPair;
            if (!railPositionCache.TryGetValue(vertex.z, out railPair))
            {
                samplePlacement.TrackPosition =
                    placement.TrackPosition + (double)vertex.z;
                BveRouteVector3 ignoredForward, ignoredUp;
                string sampleDiagnostic;
                if (!BveStructurePlacementTransform.TryEvaluate(
                        rail1, samplePlacement,
                        out railPair.Rail1, out railPair.Forward1,
                        out railPair.Up1, out sampleDiagnostic))
                {
                    diagnostic = "PutBetween の頂点位置で1本目の軌道姿勢を取得できません: " +
                        sampleDiagnostic;
                    return false;
                }
                if (!BveStructurePlacementTransform.TryEvaluate(
                        rail2, samplePlacement,
                        out railPair.Rail2, out ignoredForward,
                        out ignoredUp, out sampleDiagnostic))
                {
                    diagnostic = "PutBetween の頂点位置で2本目の軌道姿勢を取得できません: " +
                        sampleDiagnostic;
                    return false;
                }
                if (railPositionCache.Count < MaxCachedLongitudinalSamples)
                    railPositionCache.Add(vertex.z, railPair);
            }

            BveRouteVector3 p1 = railPair.Rail1;
            BveRouteVector3 p2 = railPair.Rail2;
            BveRouteVector3 f1 = railPair.Forward1;
            BveRouteVector3 up1 = railPair.Up1;
            double u = (vertex.x - minX) / (maxX - minX);
            BveRouteVector3 separation = p2 - p1;
            // BVE PutBetween deforms the source mesh only in its local X/Y
            // plane. The two rail samples may differ in world Y and Z when
            // the route is banked, graded, or the alignments have different
            // curvature, so world-axis clipping is not equivalent.
            BveRouteVector3 lateralAxis =
                BveRouteVector3.Cross(up1, f1).Normalized;
            BveRouteVector3 verticalAxis = up1.Normalized;
            double lateralSeparation =
                separation.X * lateralAxis.X +
                separation.Y * lateralAxis.Y +
                separation.Z * lateralAxis.Z;
            double verticalSeparation =
                separation.X * verticalAxis.X +
                separation.Y * verticalAxis.Y +
                separation.Z * verticalAxis.Z;
            if (placement.BetweenFlag == 1)
                verticalSeparation = 0.0;
            separation = lateralAxis * lateralSeparation +
                verticalAxis * verticalSeparation;
            BveRouteVector3 world = p1 + separation * u + up1 * vertex.y;
            transformed[i] = new Vector3(
                (float)world.X, (float)world.Y, (float)world.Z);
        }

        deformedMesh = new Mesh();
        deformedMesh.name = sourceMesh.name + " (PutBetween)";
        deformedMesh.vertices = transformed;
        deformedMesh.uv = sourceMesh.uv;
        // PutBetween changes only vertex positions. Keep the source colour
        // data attached to the same vertex indices so platform/bridge decals,
        // painted markings and alpha gradients survive the deformation.
        if (sourceColors != null && sourceColors.Length == vertices.Length)
            deformedMesh.colors = sourceColors;
        deformedMesh.subMeshCount = sourceMesh.subMeshCount;
        for (int subMesh = 0; subMesh < sourceMesh.subMeshCount; subMesh++)
            deformedMesh.SetTriangles(sourceMesh.GetTriangles(subMesh), subMesh, false);
        deformedMesh.RecalculateNormals();
        deformedMesh.RecalculateBounds();
        return true;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
