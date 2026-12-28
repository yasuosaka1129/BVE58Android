using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a simple two-rail preview mesh from one interpreted BVE rail alignment.
/// This is a visualization scaffold, not the full BVE track-object renderer.
/// </summary>
/// <summary>
/// Builds two continuous preview rails using an extruded rail-head, web and foot
/// cross section. The geometry follows each BVE rail sample, including cant,
/// curves and gradients; route-specific rail models can later replace this
/// procedural fallback.
/// </summary>
public static class BveTrackRibbonMeshBuilder
{
    private const int CrossSectionPointCount = 12;
    private const float RailHeadTopHeight = 0.16f;
    private const float RailBaseDepth = 0.16f;

    public static bool TryBuild(
        BveTrackRailGeometry geometry,
        float gauge,
        float railTopWidth,
        out Mesh mesh,
        out string diagnostic)
    {
        mesh = null;
        diagnostic = string.Empty;
        if (geometry == null || geometry.Samples == null ||
            geometry.Samples.Count < 2)
        {
            diagnostic = "描画可能な Rail sample が2点以上ありません。";
            return false;
        }
        if (!IsFinite(gauge) || gauge <= 0f ||
            !IsFinite(railTopWidth) || railTopWidth <= 0f ||
            railTopWidth >= gauge)
        {
            diagnostic = "軌間またはレール頭部幅が不正です。";
            return false;
        }

        int sampleCount = geometry.Samples.Count;
        var vertices = new List<Vector3>(sampleCount * CrossSectionPointCount * 2);
        var uvs = new List<Vector2>(sampleCount * CrossSectionPointCount * 2);
        var triangles = new List<int>(
            (sampleCount - 1) * CrossSectionPointCount * 2 * 6);

        float headHalfWidth = railTopWidth * 0.5f;
        float webHalfWidth = Math.Max(railTopWidth * 0.22f, 0.012f);
        float footHalfWidth = Math.Max(railTopWidth * 0.85f, 0.055f);
        // Closed polygon, viewed from the front: foot -> web -> rounded-head
        // outline. The narrow web and wider foot/head make the rail visibly
        // three-dimensional instead of a pair of flat ribbons.
        float[] lateral =
        {
            -footHalfWidth, -footHalfWidth, -webHalfWidth, -webHalfWidth,
            -headHalfWidth, -headHalfWidth, headHalfWidth, headHalfWidth,
            webHalfWidth, webHalfWidth, footHalfWidth, footHalfWidth
        };
        float[] vertical =
        {
            -RailBaseDepth, -0.14f, -0.125f, -0.035f,
            -0.025f, 0.0f, 0.0f, -0.025f,
            -0.035f, -0.125f, -0.14f, -RailBaseDepth
        };

        for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            BveRailSample sample = geometry.Samples[sampleIndex];
            if (sample == null || !IsFinite(sample.TrackPosition) ||
                !FitsUnityFloat(sample.TrackPosition) ||
                !IsFiniteVector(sample.Position) ||
                !IsFiniteVector(sample.Tangent) ||
                !IsFiniteVector(sample.Normal) ||
                !IsFiniteVector(sample.Binormal) ||
                !FitsUnityFloat(sample.Position.X) ||
                !FitsUnityFloat(sample.Position.Y) ||
                !FitsUnityFloat(sample.Position.Z) ||
                !FitsUnityFloat(sample.Binormal.X) ||
                !FitsUnityFloat(sample.Binormal.Y) ||
                !FitsUnityFloat(sample.Binormal.Z))
            {
                diagnostic = "Rail sample にUnityのfloatで表現できない座標・距離・方向ベクトルがあります（項目 " + sampleIndex + "）。";
                return false;
            }
            if (sample.Tangent.Magnitude <= 1e-9 ||
                sample.Normal.Magnitude <= 1e-9 ||
                sample.Binormal.Magnitude <= 1e-9)
            {
                diagnostic = "Rail sample の方向ベクトルがゼロです（項目 " + sampleIndex + "）。";
                return false;
            }

            if (sampleIndex > 0 &&
                sample.TrackPosition <= geometry.Samples[sampleIndex - 1].TrackPosition)
            {
                diagnostic = "Rail sample の距離が昇順ではありません（項目 " + sampleIndex + "）。";
                return false;
            }

            float sampleGauge = IsFinite(sample.Gauge) && sample.Gauge > 0.0
                ? (float)sample.Gauge : gauge;
            if (!IsFinite(sampleGauge) || sampleGauge <= railTopWidth)
            {
                diagnostic = "Rail sample の軌間がレール頭部幅以下です（項目 " + sampleIndex + "）。";
                return false;
            }

            BveRouteVector3 side = sample.Binormal.Normalized;
            BveRouteVector3 normal = sample.Normal.Normalized;
            BveRouteVector3 topCenter =
                sample.Position + normal * RailHeadTopHeight;
            float halfGauge = sampleGauge * 0.5f;

            AppendCrossSection(vertices, uvs, topCenter, side, normal,
                -halfGauge, lateral, vertical, (float)(sample.TrackPosition / 10.0));
            AppendCrossSection(vertices, uvs, topCenter, side, normal,
                halfGauge, lateral, vertical, (float)(sample.TrackPosition / 10.0));

            if (sampleIndex == 0) continue;
            int previousSampleBase =
                (sampleIndex - 1) * CrossSectionPointCount * 2;
            int currentSampleBase =
                sampleIndex * CrossSectionPointCount * 2;
            for (int railIndex = 0; railIndex < 2; railIndex++)
            {
                int railOffset = railIndex * CrossSectionPointCount;
                for (int pointIndex = 0;
                    pointIndex < CrossSectionPointCount; pointIndex++)
                {
                    int nextPoint = (pointIndex + 1) % CrossSectionPointCount;
                    int previous = previousSampleBase + railOffset + pointIndex;
                    int current = currentSampleBase + railOffset + pointIndex;
                    int currentNext = currentSampleBase + railOffset + nextPoint;
                    int previousNext = previousSampleBase + railOffset + nextPoint;
                    // Two triangles for each extruded cross-section edge.
                    triangles.Add(previous);
                    triangles.Add(current);
                    triangles.Add(currentNext);
                    triangles.Add(previous);
                    triangles.Add(currentNext);
                    triangles.Add(previousNext);
                }
            }
        }

        mesh = new Mesh();
        mesh.name = "BVE Profiled Track Rails " + geometry.RailIndex;
        if (vertices.Count > 65535)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 1;
        mesh.SetTriangles(triangles, 0, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return true;
    }

    private static void AppendCrossSection(
        List<Vector3> vertices,
        List<Vector2> uvs,
        BveRouteVector3 center,
        BveRouteVector3 side,
        BveRouteVector3 normal,
        float railOffset,
        float[] lateral,
        float[] vertical,
        float longitudinalUv)
    {
        for (int pointIndex = 0;
            pointIndex < CrossSectionPointCount; pointIndex++)
        {
            BveRouteVector3 point = center +
                side * (railOffset + lateral[pointIndex]) +
                normal * vertical[pointIndex];
            vertices.Add(ToUnity(point));
            uvs.Add(new Vector2(
                (float)pointIndex / CrossSectionPointCount,
                longitudinalUv));
        }
    }

    private static Vector3 ToUnity(BveRouteVector3 value)
    {
        return new Vector3((float)value.X, (float)value.Y, (float)value.Z);
    }

    private static bool IsFiniteVector(BveRouteVector3 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);
    }

    private static bool FitsUnityFloat(double value)
    {
        return IsFinite(value) && value <= float.MaxValue && value >= -float.MaxValue;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

public static class BveTrackSleeperMeshBuilder
{
    // Reuse the box topology for every sleeper. Allocating this 36-element
    // array inside AddBoxTriangles caused one managed allocation per sleeper,
    // producing avoidable GC pressure on long routes.
    private static readonly int[] BoxFaceIndices = {
        0,2,3, 0,3,1, 4,5,7, 4,7,6,
        0,1,5, 0,5,4, 2,6,7, 2,7,3,
        0,4,6, 0,6,2, 1,3,7, 1,7,5
    };

    public static bool TryBuild(
        BveTrackRailGeometry geometry,
        float spacing,
        float gauge,
        float sleeperLength,
        float sleeperThickness,
        out Mesh mesh,
        out string diagnostic)
    {
        return TryBuildRange(
            geometry, spacing, gauge, sleeperLength, sleeperThickness,
            true, out mesh, out diagnostic);
    }

    /// <summary>
    /// Builds sleepers for one overlapping geometry chunk. Set includeStart
    /// to false for every chunk after the first so a sleeper exactly on the
    /// shared boundary is emitted once, not twice.
    /// </summary>
    public static bool TryBuildRange(
        BveTrackRailGeometry geometry,
        float spacing,
        float gauge,
        float sleeperLength,
        float sleeperThickness,
        bool includeStart,
        out Mesh mesh,
        out string diagnostic)
    {
        mesh = null;
        diagnostic = string.Empty;
        if (geometry == null || geometry.Samples == null || geometry.Samples.Count < 2)
        {
            diagnostic = "枕木を配置できる線路サンプルが2点以上ありません。";
            return false;
        }
        if (!IsFinite(spacing) || spacing <= 0f ||
            !IsFinite(gauge) || gauge <= 0f ||
            !IsFinite(sleeperLength) || sleeperLength <= 0f ||
            !IsFinite(sleeperThickness) || sleeperThickness <= 0f)
        {
            diagnostic = "枕木の間隔・幅・厚さが不正です。";
            return false;
        }

        double start = geometry.Samples[0].TrackPosition;
        double end = geometry.Samples[geometry.Samples.Count - 1].TrackPosition;
        if (!IsFinite(start) || !IsFinite(end) || end <= start)
        {
            diagnostic = "枕木を配置する線路距離が不正です。";
            return false;
        }

        // Validate the complete sample stream before interpolation. A locally
        // valid pair is not enough: an out-of-order point can otherwise make
        // sleeper placement silently skip part of the route.
        double previousDistance = double.NegativeInfinity;
        for (int i = 0; i < geometry.Samples.Count; i++)
        {
            BveRailSample sample = geometry.Samples[i];
            if (sample == null || !IsFinite(sample.TrackPosition) ||
                sample.TrackPosition < 0.0 ||
                sample.TrackPosition <= previousDistance ||
                !IsUnityRepresentableVector(sample.Position) ||
                !IsUnityRepresentableVector(sample.Tangent) ||
                !IsUnityRepresentableVector(sample.Normal) ||
                !IsUnityRepresentableVector(sample.Binormal) ||
                sample.Tangent.Magnitude <= 1e-9 ||
                sample.Normal.Magnitude <= 1e-9 ||
                sample.Binormal.Magnitude <= 1e-9)
            {
                diagnostic = "枕木位置の線路サンプルが不正です（項目 " + i + "）。";
                return false;
            }
            previousDistance = sample.TrackPosition;
        }

        double next = Math.Ceiling(start / spacing) * spacing;
        if (!includeStart && Math.Abs(next - start) <= 1e-6)
            next += spacing;
        if (!IsFinite(next) || next > end + 1e-6)
        {
            diagnostic = "指定範囲に枕木を配置できませんでした。";
            return false;
        }

        double estimatedCount = Math.Floor((end - next) / spacing) + 1.0;
        if (!IsFinite(estimatedCount) || estimatedCount <= 0.0 ||
            estimatedCount > 100000.0)
        {
            diagnostic = "枕木の生成数が上限を超えました。";
            return false;
        }

        int capacity = (int)estimatedCount;
        var vertices = new List<Vector3>(capacity * 8);
        var triangles = new List<int>(capacity * BoxFaceIndices.Length);
        int sleeperCount = 0;
        while (next <= end + 1e-6)
        {
            BveRailSample sample;
            if (!TrySampleAt(geometry.Samples, next, out sample))
            {
                diagnostic = "枕木位置の線路姿勢を補間できません。";
                return false;
            }
            if (!IsFiniteVector(sample.Position) || !IsFiniteVector(sample.Tangent) ||
                !IsFiniteVector(sample.Normal) || !IsFiniteVector(sample.Binormal) ||
                sample.Tangent.Magnitude <= 1e-9 ||
                sample.Normal.Magnitude <= 1e-9 ||
                sample.Binormal.Magnitude <= 1e-9)
            {
                diagnostic = "枕木位置に不正な線路姿勢があります。";
                return false;
            }

            float sampleGauge = IsFinite(sample.Gauge) && sample.Gauge > 0.0
                ? (float)sample.Gauge : gauge;
            BveRouteVector3 across = sample.Binormal.Normalized * (sampleGauge * 0.5f + 0.28f);
            BveRouteVector3 along = sample.Tangent.Normalized * (sleeperLength * 0.5f);
            BveRouteVector3 vertical = sample.Normal.Normalized * (sleeperThickness * 0.5f);
            BveRouteVector3 center = sample.Position - sample.Normal.Normalized * (sleeperThickness * 0.5);
            int baseIndex = vertices.Count;
            AddCorner(vertices, center, across, along, vertical, -1, -1, -1);
            AddCorner(vertices, center, across, along, vertical, -1, -1, 1);
            AddCorner(vertices, center, across, along, vertical, -1, 1, -1);
            AddCorner(vertices, center, across, along, vertical, -1, 1, 1);
            AddCorner(vertices, center, across, along, vertical, 1, -1, -1);
            AddCorner(vertices, center, across, along, vertical, 1, -1, 1);
            AddCorner(vertices, center, across, along, vertical, 1, 1, -1);
            AddCorner(vertices, center, across, along, vertical, 1, 1, 1);
            AddBoxTriangles(triangles, baseIndex);
            sleeperCount++;
            if (sleeperCount > 100000)
            {
                diagnostic = "枕木の生成数が上限を超えました。";
                return false;
            }
            next += spacing;
        }

        if (sleeperCount == 0)
        {
            diagnostic = "指定範囲に枕木を配置できませんでした。";
            return false;
        }
        mesh = new Mesh();
        mesh.name = "BVE Procedural Sleepers";
        if (vertices.Count > 65535)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.subMeshCount = 1;
        mesh.SetTriangles(triangles, 0, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return true;
    }

    private static bool TrySampleAt(
        IList<BveRailSample> samples, double distance, out BveRailSample result)
    {
        result = null;
        if (samples == null || samples.Count < 2 || !IsFinite(distance))
            return false;

        // Samples are validated as strictly increasing before sleeper
        // generation. Find the containing interval in O(log N), rather than
        // restarting a linear scan for every sleeper (O(N * sleeperCount)
        // on long routes).
        int low = 0;
        int high = samples.Count - 1;
        while (low < high - 1)
        {
            int middle = low + (high - low) / 2;
            BveRailSample middleSample = samples[middle];
            if (middleSample == null || !IsFinite(middleSample.TrackPosition))
                return false;
            if (middleSample.TrackPosition <= distance)
                low = middle;
            else
                high = middle;
        }

        BveRailSample a = samples[low];
        BveRailSample b = samples[high];
        if (a == null || b == null ||
            !IsFinite(a.TrackPosition) || !IsFinite(b.TrackPosition) ||
            distance < a.TrackPosition - 1e-6 ||
            distance > b.TrackPosition + 1e-6)
            return false;

        double span = b.TrackPosition - a.TrackPosition;
        if (!IsFinite(span) || span <= 0.0) return false;
        double t = Math.Max(0.0, Math.Min(1.0,
            (distance - a.TrackPosition) / span));
        result = new BveRailSample
        {
            TrackPosition = distance,
            Position = Lerp(a.Position, b.Position, t),
            Tangent = Lerp(a.Tangent, b.Tangent, t).Normalized,
            Normal = Lerp(a.Normal, b.Normal, t).Normalized,
            Binormal = Lerp(a.Binormal, b.Binormal, t).Normalized,
            Gauge = a.Gauge > 0.0 && b.Gauge > 0.0
                ? a.Gauge + (b.Gauge - a.Gauge) * t : 0.0
        };
        return true;
    }

    private static BveRouteVector3 Lerp(BveRouteVector3 a, BveRouteVector3 b, double t)
    {
        return a + (b - a) * t;
    }

    private static void AddCorner(
        List<Vector3> vertices, BveRouteVector3 center,
        BveRouteVector3 across, BveRouteVector3 along,
        BveRouteVector3 vertical, int acrossSign, int alongSign, int verticalSign)
    {
        BveRouteVector3 point = center + across * acrossSign +
            along * alongSign + vertical * verticalSign;
        vertices.Add(new Vector3((float)point.X, (float)point.Y, (float)point.Z));
    }

    private static void AddBoxTriangles(List<int> triangles, int b)
    {
        for (int i = 0; i < BoxFaceIndices.Length; i++)
            triangles.Add(b + BoxFaceIndices[i]);
    }

    private static bool IsFiniteVector(BveRouteVector3 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);
    }

    private static bool IsUnityRepresentableVector(BveRouteVector3 value)
    {
        return IsFiniteVector(value) &&
            value.X <= float.MaxValue && value.X >= -float.MaxValue &&
            value.Y <= float.MaxValue && value.Y >= -float.MaxValue &&
            value.Z <= float.MaxValue && value.Z >= -float.MaxValue;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// Builds a continuous procedural ballast bed beneath one rail alignment.
/// The shape is a generic preview and does not replace BVE structure assets.
/// </summary>
public static class BveTrackBallastMeshBuilder
{
    public static bool TryBuild(
        BveTrackRailGeometry geometry,
        float gauge,
        float shoulderWidth,
        float topThickness,
        out Mesh mesh,
        out string diagnostic)
    {
        mesh = null;
        diagnostic = string.Empty;
        if (geometry == null || geometry.Samples == null || geometry.Samples.Count < 2)
        {
            diagnostic = "バラストを生成できる線路サンプルが2点以上ありません。";
            return false;
        }
        if (!IsFinite(gauge) || gauge <= 0f ||
            !IsFinite(shoulderWidth) || shoulderWidth <= 0f ||
            !IsFinite(topThickness) || topThickness <= 0f)
        {
            diagnostic = "バラストの軌間・肩幅・厚さが不正です。";
            return false;
        }

        var vertices = new List<Vector3>(geometry.Samples.Count * 4);
        var uvs = new List<Vector2>(geometry.Samples.Count * 4);
        var triangles = new List<int>((geometry.Samples.Count - 1) * 24);
        double firstDistance = geometry.Samples[0] == null
            ? 0.0 : geometry.Samples[0].TrackPosition;
        double previousDistance = double.NegativeInfinity;
        for (int i = 0; i < geometry.Samples.Count; i++)
        {
            BveRailSample sample = geometry.Samples[i];
            if (sample == null || !IsFinite(sample.TrackPosition) ||
                sample.TrackPosition < 0.0 ||
                sample.TrackPosition <= previousDistance ||
                !IsFinite((sample.TrackPosition - firstDistance) / 10.0) ||
                Math.Abs((sample.TrackPosition - firstDistance) / 10.0) > float.MaxValue ||
                !IsFiniteVector(sample.Position) || !IsFiniteVector(sample.Normal) ||
                !IsFiniteVector(sample.Binormal) ||
                sample.Normal.Magnitude <= 1e-9 || sample.Binormal.Magnitude <= 1e-9)
            {
                diagnostic = "バラスト位置の線路サンプルが不正です（項目 " + i + "）。";
                return false;
            }
            previousDistance = sample.TrackPosition;

            double sampleGauge = IsFinite(sample.Gauge) && sample.Gauge > 0.0
                ? sample.Gauge : gauge;
            BveRouteVector3 side = sample.Binormal.Normalized;
            BveRouteVector3 normal = sample.Normal.Normalized;
            // The ballast shoulder slopes outward toward its wider base:
            // the top stays close to the sleeper ends while the lower bed
            // spreads out to support the track formation.
            double topHalfWidth = sampleGauge * 0.5 +
                Math.Min(shoulderWidth * 0.6, 0.30);
            double bottomHalfWidth = sampleGauge * 0.5 + shoulderWidth;
            BveRouteVector3 topAcross = side * topHalfWidth;
            BveRouteVector3 bottomAcross = side * bottomHalfWidth;
            // Match the 0.14m procedural sleeper depth so the ballast top
            // contacts the sleeper underside without a floating gap.
            BveRouteVector3 topCenter = sample.Position - normal * 0.14;
            BveRouteVector3 bottomCenter = topCenter - normal * topThickness;
            int b = vertices.Count;
            AddVertex(vertices, topCenter - topAcross);
            AddVertex(vertices, topCenter + topAcross);
            AddVertex(vertices, bottomCenter - bottomAcross);
            AddVertex(vertices, bottomCenter + bottomAcross);
            float longitudinalUv = (float)((sample.TrackPosition - firstDistance) / 10.0);
            uvs.Add(new Vector2(0f, longitudinalUv));
            uvs.Add(new Vector2(1f, longitudinalUv));
            uvs.Add(new Vector2(0f, longitudinalUv));
            uvs.Add(new Vector2(1f, longitudinalUv));

            if (i > 0)
            {
                int p = b - 4;
                AddQuad(triangles, p, p + 1, b, b + 1);
                AddQuad(triangles, p, p + 2, b, b + 2);
                AddQuad(triangles, p + 1, p + 3, b + 1, b + 3);
                AddQuad(triangles, p + 2, p + 3, b + 2, b + 3);
            }
        }

        if (vertices.Count < 8)
        {
            diagnostic = "バラストの頂点が不足しています。";
            return false;
        }
        mesh = new Mesh();
        mesh.name = "BVE Procedural Ballast";
        if (vertices.Count > 65535)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 1;
        mesh.SetTriangles(triangles, 0, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return true;
    }

    private static void AddVertex(List<Vector3> vertices, BveRouteVector3 point)
    {
        vertices.Add(new Vector3((float)point.X, (float)point.Y, (float)point.Z));
    }

    private static void AddQuad(List<int> triangles, int a, int b, int c, int d)
    {
        triangles.Add(a); triangles.Add(c); triangles.Add(b);
        triangles.Add(b); triangles.Add(c); triangles.Add(d);
    }

    private static bool IsFiniteVector(BveRouteVector3 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z) &&
            value.X <= float.MaxValue && value.X >= -float.MaxValue &&
            value.Y <= float.MaxValue && value.Y >= -float.MaxValue &&
            value.Z <= float.MaxValue && value.Z >= -float.MaxValue;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// Creates a broad procedural ground strip beneath the primary route rail.
/// This is a temporary route-following base surface, not a heightmap terrain
/// importer; scenery and terrain assets remain separate BVE compatibility work.
/// </summary>
public static class BveRouteGroundMeshBuilder
{
    public static bool TryBuild(
        BveTrackRailGeometry geometry,
        float width,
        float verticalOffset,
        out Mesh mesh,
        out string diagnostic)
    {
        mesh = null;
        diagnostic = string.Empty;
        if (geometry == null || geometry.Samples == null ||
            geometry.Samples.Count < 2)
        {
            diagnostic = "地面を生成できる線路サンプルが2点以上ありません。";
            return false;
        }
        if (!IsFinite(width) || width <= 0f ||
            !IsFinite(verticalOffset) || verticalOffset < 0f)
        {
            diagnostic = "地面の幅または下方向オフセットが不正です。";
            return false;
        }
        if (geometry.Samples.Count > 100000)
        {
            diagnostic = "地面のサンプル数が上限を超えています。";
            return false;
        }

        var vertices = new List<Vector3>(geometry.Samples.Count * 2);
        var uvs = new List<Vector2>(geometry.Samples.Count * 2);
        var triangles = new List<int>((geometry.Samples.Count - 1) * 6);
        double firstDistance = geometry.Samples[0] == null
            ? 0.0 : geometry.Samples[0].TrackPosition;
        double previousDistance = double.NegativeInfinity;
        for (int i = 0; i < geometry.Samples.Count; i++)
        {
            BveRailSample sample = geometry.Samples[i];
            if (sample == null || !IsFinite(sample.TrackPosition) ||
                sample.TrackPosition < 0.0 ||
                sample.TrackPosition <= previousDistance ||
                !IsValidVector(sample.Position) ||
                !IsValidVector(sample.Normal) ||
                !IsValidVector(sample.Binormal) ||
                sample.Normal.Magnitude <= 1e-9 ||
                sample.Binormal.Magnitude <= 1e-9)
            {
                diagnostic = "地面を配置する線路サンプルが不正です（項目 " + i + "）。";
                return false;
            }
            previousDistance = sample.TrackPosition;

            BveRouteVector3 normal = sample.Normal.Normalized;
            BveRouteVector3 side = sample.Binormal.Normalized * (width * 0.5);
            BveRouteVector3 center = sample.Position - normal * verticalOffset;
            BveRouteVector3 left = center - side;
            BveRouteVector3 right = center + side;
            if (!FitsUnityFloat(left) || !FitsUnityFloat(right))
            {
                diagnostic = "地面の座標がUnityのfloat範囲外です（項目 " + i + "）。";
                return false;
            }
            double longitudinalUv = (sample.TrackPosition - firstDistance) / 10.0;
            if (!IsFinite(longitudinalUv) || longitudinalUv > float.MaxValue)
            {
                diagnostic = "地面テクスチャ座標がUnityのfloat範囲外です（項目 " + i + "）。";
                return false;
            }
            vertices.Add(new Vector3((float)left.X, (float)left.Y, (float)left.Z));
            vertices.Add(new Vector3((float)right.X, (float)right.Y, (float)right.Z));
            // One U repeat per 10 metres; V spans the full ground width.
            uvs.Add(new Vector2((float)longitudinalUv, 0f));
            uvs.Add(new Vector2((float)longitudinalUv, 1f));

            if (i > 0)
            {
                int previous = (i - 1) * 2;
                int current = i * 2;
                triangles.Add(previous);
                triangles.Add(current);
                triangles.Add(previous + 1);
                triangles.Add(previous + 1);
                triangles.Add(current);
                triangles.Add(current + 1);
            }
        }

        mesh = new Mesh();
        mesh.name = "BVE Procedural Route Ground";
        if (vertices.Count > 65535)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 1;
        mesh.SetTriangles(triangles, 0, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return true;
    }

    private static bool IsValidVector(BveRouteVector3 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z) &&
            Math.Abs(value.X) <= float.MaxValue &&
            Math.Abs(value.Y) <= float.MaxValue &&
            Math.Abs(value.Z) <= float.MaxValue;
    }

    private static bool FitsUnityFloat(BveRouteVector3 value)
    {
        return IsValidVector(value);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// Runtime entry point for the Unity 3D world. It can render interpreted route
/// geometry when the scenario/file-system adapter supplies a parsed document.
/// Startup preview geometry is clearly synthetic and is not a loaded BVE route.
/// </summary>
public sealed class BveWorldRuntime : MonoBehaviour
{
    private GameObject trackRoot;
    private GameObject playerTrain;
    private Mesh playerTrainMesh;
    private Material playerTrainMaterial;
    private List<Mesh> ownedTrackMeshes = new List<Mesh>();
    private List<Material> ownedTrackMaterials = new List<Material>();
    private List<BveTrackRailGeometry> routeGeometries = new List<BveTrackRailGeometry>();
    // Structure and FreeObj share this index for one selected Scenarios tree.
    // Re-enumerating every file twice can be expensive on Android SAF providers.
    private IBveScenarioTree indexedScenarioTree;
    private HashSet<string> scenarioAssetPathIndex;
    private List<string> scenarioAssetIndexDiagnostics;
    private GameObject signalModelsRoot;
    private BveSceneryStreamingController structureStreaming;
    private BveSceneryStreamingController freeObjStreaming;
    private double streamingInitialTrackPosition;
    private string cachedLiveDiagnosticsSummary;
    private readonly System.Diagnostics.Stopwatch liveDiagnosticsClock =
        System.Diagnostics.Stopwatch.StartNew();
    private long liveDiagnosticsCachedAtMs = -1000;
    private BveSignalSceneController signalSceneController;
    private BveBackgroundSceneController backgroundSceneController;
    private static BveWorldRuntime activeInstance;
    private bool hasRouteDepartureTime;
    private float routeDepartureTimeHours;

    public BveRouteTimetable Timetable { get; private set; }

    public BveStructureLoadCatalog StructureCatalog { get; private set; }

    public BveFreeObjCatalog FreeObjCatalog { get; private set; }

    public BveStructurePlacementCatalog StructurePlacementCatalog { get; private set; }

    public BveStructureModelLoadResult StructureModels { get; private set; }

    public BveStructureModelLoadResult FreeObjModels { get; private set; }

    public BveSceneryStreamingController StructureStreaming
    {
        get { return structureStreaming; }
    }

    public BveSceneryStreamingController FreeObjStreaming
    {
        get { return freeObjStreaming; }
    }

    public BveBackgroundSceneController BackgroundSceneController
    {
        get { return backgroundSceneController; }
    }

    public BveScenarioSelectionUI SelectionUI { get; private set; }

    public static BveWorldRuntime Active
    {
        get { return activeInstance; }
    }

    /// <summary>
    /// One-line summary of what actually reached the scene, for the driving
    /// HUD and log. When scenery is missing this distinguishes "nothing was
    /// placed" from "placed but culled by LOD" from "placed far away".
    /// </summary>
    public string BuildRenderDiagnosticsSummary()
    {
        int structureInstances = structureStreaming != null
            ? structureStreaming.LoadedInstanceCount
            : (StructureModels == null
                ? 0 : StructureModels.CreatedMeshInstanceCount);
        int structureCommands = structureStreaming != null
            ? structureStreaming.TotalPlacementCount
            : (StructureModels == null
                ? 0 : StructureModels.TotalPlacementCommandCount);
        int structureTemplates = structureStreaming != null
            ? structureStreaming.LoadedTemplateCount
            : (StructureModels == null || StructureModels.Templates == null
                ? 0 : StructureModels.Templates.Count);
        int freeObjInstances = freeObjStreaming != null
            ? freeObjStreaming.LoadedInstanceCount
            : (FreeObjModels == null
                ? 0 : FreeObjModels.CreatedMeshInstanceCount);

        int lodRegistered = 0;
        int lodVisible = 0;
        BveDistanceLodController[] lodControllers = gameObject == null
            ? new BveDistanceLodController[0]
            : gameObject.GetComponentsInChildren<BveDistanceLodController>(true);
        for (int i = 0; i < lodControllers.Length; i++)
        {
            if (lodControllers[i] == null) continue;
            lodRegistered += lodControllers[i].RegisteredRendererCount;
            lodVisible += lodControllers[i].VisibleRendererCount;
        }

        string cameraText = "カメラなし";
        Camera camera = Camera.main;
        if (camera != null)
        {
            Vector3 p = camera.transform.position;
            cameraText = "カメラ(" + p.x.ToString("0") + "," +
                p.y.ToString("0") + "," + p.z.ToString("0") + ") far=" +
                camera.farClipPlane.ToString("0");
        }

        // Material-level diagnostics: a white/blank view with plenty of
        // placed instances usually means textures never bound or the
        // background dome is painting over the scene, so report both.
        string backgroundText = backgroundSceneController == null
            ? "背景材質: なし"
            : backgroundSceneController.BuildMaterialDiagnosticsSummary();
        int materialCount = 0;
        int nullTextureMaterialCount = 0;
        string texturedSample = string.Empty;
        string untexturedSample = string.Empty;
        if (gameObject != null)
        {
            var seenMaterials = new System.Collections.Generic.HashSet<Material>();
            MeshRenderer[] meshRenderers =
                gameObject.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < meshRenderers.Length; i++)
                CountMaterials(meshRenderers[i] == null
                    ? null : meshRenderers[i].sharedMaterials,
                    seenMaterials, ref materialCount,
                    ref nullTextureMaterialCount,
                    ref texturedSample, ref untexturedSample);
            SkinnedMeshRenderer[] skinnedRenderers =
                gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinnedRenderers.Length; i++)
                CountMaterials(skinnedRenderers[i] == null
                    ? null : skinnedRenderers[i].sharedMaterials,
                    seenMaterials, ref materialCount,
                    ref nullTextureMaterialCount,
                    ref texturedSample, ref untexturedSample);
        }

        string streamingText = string.Empty;
        if (structureStreaming != null)
            streamingText += "\n" + structureStreaming.BuildStatusSummary();
        if (freeObjStreaming != null &&
            freeObjStreaming.TotalPlacementCount > 0)
            streamingText += "\n" + freeObjStreaming.BuildStatusSummary();

        // Short lines only: the HUD diagnostic block is clipped at the
        // screen edge on device, so every value that distinguishes the
        // white-scenery causes (texture attachment, sample material,
        // shader, light tint, graphics API) gets its own short line.
        int texturedCount = materialCount - nullTextureMaterialCount;
        Color lightTint = Shader.GetGlobalColor("_BveLightColor");
        string drawLevelText = BveGraphicsSettingsRuntime.Active == null
            ? string.Empty
            : " 設定" + BveGraphicsSettingsRuntime.Active
                .DrawDistanceLevel + "/10";
        return "描画診断: 配置 " + structureInstances + "/" +
            structureCommands + " テンプレ " + structureTemplates +
            " LOD表示 " + lodVisible + "/" + lodRegistered +
            " 描画距離" + BveDistanceLodController.DrawDistanceMeters
                .ToString("0") + "m" + drawLevelText + " " + cameraText +
            "\n材質: tex付着 " + texturedCount + "/" + materialCount +
            " mainTextureなし材質 " + nullTextureMaterialCount + "/" +
            materialCount +
            "\n材質例: " + (texturedSample.Length > 0
                ? texturedSample : "(tex付着なし)") +
            (untexturedSample.Length > 0
                ? "\n材質例2: " + untexturedSample : string.Empty) +
            "\n" + backgroundText +
            "\n光tint " + lightTint.r.ToString("0.00") + "," +
            lightTint.g.ToString("0.00") + "," +
            lightTint.b.ToString("0.00") +
            " fog=" + (RenderSettings.fog ? "on" : "off") +
            " API=" + SystemInfo.graphicsDeviceType +
            " 色空間=" + QualitySettings.activeColorSpace +
            streamingText +
            (playerTrain == null ? string.Empty
                : "\n" + AudioDiagnosticText() +
                    "\n" + MotionDiagnosticText());
    }

    // Gradient / curve radius / acceleration on one short line so a
    // single screenshot can tell whether gradient and curve resistance
    // are acting on the train.
    private string MotionDiagnosticText()
    {
        BveVehicleRuntimeController controller = playerTrain == null
            ? null
            : playerTrain.GetComponent<BveVehicleRuntimeController>();
        if (controller == null)
            return "走行: ランタイムなし";
        string radiusText = controller.CurrentCurveRadiusM > 0.0
            ? "R" + controller.CurrentCurveRadiusM.ToString("0")
            : "直線";
        return "走行: 勾配 " +
            controller.CurrentGradientPermille.ToString("+0.0;-0.0;0.0") +
            "‰ " + radiusText + " 加速度 " +
            (controller.LongitudinalAccelerationMps2 * 3.6)
                .ToString("+0.00;-0.00;0.00") + "km/h/s" +
            "\n" + controller.PerformanceSourceDiagnosticText();
    }

    private string AudioDiagnosticText()
    {
        BVE.Unity.BveVehicleAudioRuntime audio = playerTrain == null
            ? null
            : playerTrain.GetComponent<BVE.Unity.BveVehicleAudioRuntime>();
        string vehicleText = audio == null ? "音声: ランタイムなし"
            : audio.BuildDiagnosticSummary();
        BveMapSoundRuntime mapSound = playerTrain == null
            ? null
            : playerTrain.GetComponent<BveMapSoundRuntime>();
        string text = mapSound == null ? vehicleText
            : vehicleText + "\n" + mapSound.BuildDiagnosticSummary();
        BveSound3DRuntime sound3d = playerTrain == null
            ? null
            : playerTrain.GetComponent<BveSound3DRuntime>();
        return sound3d == null ? text
            : text + "\n" + sound3d.BuildDiagnosticSummary();
    }

    private static void CountMaterials(
        Material[] materials,
        System.Collections.Generic.HashSet<Material> seen,
        ref int materialCount,
        ref int nullTextureMaterialCount,
        ref string texturedSample,
        ref string untexturedSample)
    {
        if (materials == null) return;
        for (int i = 0; i < materials.Length; i++)
        {
            Material material = materials[i];
            if (material == null || !seen.Add(material)) continue;
            materialCount++;
            if (material.mainTexture == null)
            {
                nullTextureMaterialCount++;
                if (untexturedSample.Length == 0)
                    untexturedSample = DescribeMaterial(material);
            }
            else if (texturedSample.Length == 0)
            {
                texturedSample = DescribeMaterial(material);
            }
        }
    }

    /// <summary>
    /// Compact one-material summary for the HUD: texture name/size,
    /// shader, queue and the colours the shader multiplies, so one
    /// screenshot distinguishes "texture never bound" from "bound but
    /// shaded white".
    /// </summary>
    private static string DescribeMaterial(Material material)
    {
        if (material == null) return "(なし)";
        string textureText = material.mainTexture == null
            ? "tex=なし"
            : "tex=" + (string.IsNullOrEmpty(material.mainTexture.name)
                ? "(無名)" : material.mainTexture.name) +
              " " + material.mainTexture.width + "x" +
              material.mainTexture.height;
        Color color = material.HasProperty("_Color")
            ? material.GetColor("_Color") : material.color;
        Color emission = material.HasProperty("_EmissionColor")
            ? material.GetColor("_EmissionColor") : new Color(0f, 0f, 0f, 1f);
        return textureText +
            "\n  shader=" + (material.shader == null
                ? "(なし)" : material.shader.name) +
            " q=" + material.renderQueue +
            " 色" + color.r.ToString("0.00") + "," +
            color.g.ToString("0.00") + "," + color.b.ToString("0.00") +
            " 発光" + emission.r.ToString("0.00") + "," +
            emission.g.ToString("0.00") + "," +
            emission.b.ToString("0.00");
    }

    /// <summary>Stops the current preview train and returns to the scenario picker.</summary>
    public void ReturnToSelection()
    {
        // The driving camera is parented to the preview train while driving.
        // Detach it first so ending a run does not destroy the scene's MainCamera.
        Camera drivingCamera = Camera.main;
        if (drivingCamera != null && playerTrain != null)
            drivingCamera.transform.SetParent(null, true);

        if (playerTrain != null)
        {
            UnityEngine.Object.Destroy(playerTrain);
            playerTrain = null;
        }
        ReleasePlayerTrainResources();
        ClearBackgroundModels();
        if (structureStreaming != null)
            structureStreaming.SetTrainProvider(null, null, null);
        if (freeObjStreaming != null)
            freeObjStreaming.SetTrainProvider(null, null, null);
        if (SelectionUI != null)
            SelectionUI.ShowSelectionAfterDriving();
    }

    private sealed class RoutePreparationProgress
    {
        public volatile int Percent = 46;
        public volatile string Message = "路線構造を解析しています";
        public void Report(string message, int percent)
        {
            Message = message;
            Percent = percent;
        }
    }

    private sealed class PreparedRoute
    {
        public bool Success;
        public readonly List<string> Diagnostics = new List<string>();
        public BveStructureLoadCatalog StructureCatalog;
        public BveFreeObjCatalog FreeObjCatalog;
        public BveStructurePlacementCatalog PlacementCatalog;
        public BveRouteTimetable Timetable;
        public readonly List<BveTrackRailGeometry> Geometries =
            new List<BveTrackRailGeometry>();
    }

    /// <summary>
    /// Performs route parsing and rail sampling without touching Unity objects.
    /// This work is safe to run on a worker thread so large routes do not block
    /// the Unity main thread while their geometry is calculated.
    /// </summary>
    private static PreparedRoute PrepareRoute(
        BveRouteDocument document, RoutePreparationProgress progress = null)
    {
        var prepared = new PreparedRoute();
        if (document == null)
        {
            prepared.Diagnostics.Add("路線ドキュメントがありません。");
            return prepared;
        }

        if (progress != null) progress.Report("ストラクチャ定義を解析しています", 47);
        prepared.StructureCatalog = BveStructureLoadParser.ParseDocument(document);
        if (prepared.StructureCatalog != null &&
            prepared.StructureCatalog.Diagnostics != null)
            prepared.Diagnostics.AddRange(prepared.StructureCatalog.Diagnostics);

        if (progress != null) progress.Report("FreeObj定義を解析しています", 48);
        prepared.FreeObjCatalog = BveFreeObjParser.ParseDocument(document);
        if (prepared.FreeObjCatalog != null &&
            prepared.FreeObjCatalog.Diagnostics != null)
            prepared.Diagnostics.AddRange(prepared.FreeObjCatalog.Diagnostics);
        if (prepared.FreeObjCatalog != null)
        {
            foreach (BveFreeObjPlacement freeObj in prepared.FreeObjCatalog.Placements)
            {
                if (freeObj != null &&
                    !prepared.FreeObjCatalog.Declarations.ContainsKey(freeObj.Index))
                {
                    prepared.Diagnostics.Add("[ " + freeObj.SourcePath + ":" +
                        freeObj.LineNumber + " ] FreeObj(" + freeObj.Index +
                        ").Put に対応する Structure.FreeObj 宣言がありません。");
                }
            }
        }

        if (progress != null) progress.Report("ストラクチャ配置を解析しています", 49);
        prepared.PlacementCatalog =
            BveStructurePlacementParser.ParseDocument(document);
        if (prepared.PlacementCatalog != null &&
            prepared.PlacementCatalog.Diagnostics != null)
            prepared.Diagnostics.AddRange(prepared.PlacementCatalog.Diagnostics);

        if (prepared.StructureCatalog != null &&
            prepared.PlacementCatalog != null)
        {
            for (int placementIndex = 0;
                placementIndex < prepared.PlacementCatalog.Placements.Count;
                placementIndex++)
            {
                BveStructurePlacement placement =
                    prepared.PlacementCatalog.Placements[placementIndex];
                if (string.IsNullOrEmpty(placement.StructureKey) &&
                    !prepared.StructureCatalog.Declarations.ContainsKey(
                        placement.StructureIndex))
                {
                    prepared.Diagnostics.Add("[" + placement.SourcePath + ":" +
                        placement.LineNumber + "] Structure(" +
                        placement.StructureIndex +
                        ").Put に対応する Structure.Load がありません。");
                }
            }
        }

        if (progress != null) progress.Report("Routeコマンドとレール状態を解析しています", 51);
        BveRouteTimeline timeline = BveRouteTimelineBuilder.Build(document);
        BveRouteTrackStateResult interpreted =
            BveRouteTrackStateInterpreter.Interpret(timeline);
        if (prepared.PlacementCatalog != null &&
            interpreted.TrackKeyToRailIndex != null)
        {
            foreach (KeyValuePair<string, int> trackPair in
                interpreted.TrackKeyToRailIndex)
                prepared.PlacementCatalog.TrackKeyToRailIndex[trackPair.Key] =
                    trackPair.Value;
        }

        if (document.Diagnostics != null)
            prepared.Diagnostics.AddRange(document.Diagnostics);
        if (timeline.Diagnostics != null)
            prepared.Diagnostics.AddRange(timeline.Diagnostics);
        if (interpreted.Diagnostics != null)
            prepared.Diagnostics.AddRange(interpreted.Diagnostics);

        // Geometry must reach the farthest structure placement (plus its
        // span/z reach) or terminus scenery is dropped for lack of a rail
        // sample, but cap the extension past the last alignment state so
        // dummy end-marker distances cannot stretch the route. Named
        // Track[key] rails are derived from the player's alignment plus
        // their authored offsets; integrating them independently let them
        // drift across the player's track. Legacy Rail(index) streams
        // keep independent integration.
        double extensionTarget = 0.0;
        if (prepared.PlacementCatalog != null)
        {
            foreach (BveStructurePlacement placement in
                prepared.PlacementCatalog.Placements)
            {
                if (placement == null) continue;
                double reach = placement.TrackPosition +
                    Math.Max(0.0, placement.Z) +
                    Math.Max(0.0, placement.Span);
                if (reach > extensionTarget) extensionTarget = reach;
            }
        }
        List<BveRailState> playerStates;
        double playerStateEnd = 0.0;
        if (interpreted.RailStates.TryGetValue(0, out playerStates) &&
            playerStates != null && playerStates.Count > 0)
            playerStateEnd =
                playerStates[playerStates.Count - 1].TrackPosition;
        if (playerStateEnd > 0.0)
            extensionTarget = Math.Min(extensionTarget,
                playerStateEnd + 1000.0);
        var namedRailIndexes = new HashSet<int>();
        if (interpreted.TrackKeyToRailIndex != null)
            foreach (KeyValuePair<string, int> pair in
                interpreted.TrackKeyToRailIndex)
                namedRailIndexes.Add(pair.Value);

        int railTotal = interpreted.RailStates.Count;
        int railCompleted = 0;
        BveTrackRailGeometry playerGeometry = null;
        // Build the player's rail first so named tracks can derive from it
        // regardless of dictionary order.
        var railOrder = new List<int>(interpreted.RailStates.Keys);
        railOrder.Sort(delegate(int a, int b)
        {
            if (a == 0) return -1;
            if (b == 0) return 1;
            return a.CompareTo(b);
        });
        foreach (int railIndex in railOrder)
        {
            List<BveRailState> railStates = interpreted.RailStates[railIndex];
            if (progress != null)
            {
                int geometryPercent = railTotal <= 0 ? 54 :
                    53 + (int)(10.0 * railCompleted / railTotal);
                progress.Report(
                    "線路形状を計算しています（Rail " + railIndex + " / " +
                    railTotal + "）", geometryPercent);
            }
            BveTrackRailGeometry geometry;
            bool built;
            if (railIndex != 0 && playerGeometry != null &&
                namedRailIndexes.Contains(railIndex))
            {
                built = BveTrackGeometryBuilder.TryBuildDerivedRail(
                    railIndex, railStates, playerGeometry, 2.0,
                    extensionTarget, out geometry);
            }
            else
            {
                built = BveTrackGeometryBuilder.TryBuildRail(
                    railIndex, railStates, 2.0, extensionTarget,
                    out geometry);
            }
            if (!built)
            {
                if (geometry != null && geometry.Diagnostics != null)
                    prepared.Diagnostics.AddRange(geometry.Diagnostics);
                else
                    prepared.Diagnostics.Add("Rail " + railIndex +
                        " の幾何データを生成できませんでした。");
                continue;
            }
            if (railIndex == 0)
                playerGeometry = geometry;
            prepared.Geometries.Add(geometry);
            railCompleted++;
        }

        if (prepared.Geometries.Count == 0)
        {
            prepared.Diagnostics.Add(
                "対応済みの Rail/Curve/Gradient から描画可能な線路を生成できませんでした。");
            return prepared;
        }

        if (progress != null) progress.Report("時刻表を解析しています", 64);
        prepared.Timetable = BveRouteTimetableParser.Parse(document);
        if (prepared.Timetable != null &&
            prepared.Timetable.Diagnostics != null)
            prepared.Diagnostics.AddRange(prepared.Timetable.Diagnostics);

        prepared.Success = true;
        if (progress != null) progress.Report("路線データの準備が完了しました", 65);
        return prepared;
    }

    private bool CommitPreparedRoute(
        PreparedRoute prepared, out List<string> diagnostics)
    {
        diagnostics = prepared == null
            ? new List<string>()
            : new List<string>(prepared.Diagnostics);
        if (prepared == null || !prepared.Success)
            return false;
        if (playerTrain != null)
        {
            diagnostics.Add(
                "運転中は路線を切り替えられません。先に「路線選択へ」で運転を終了してください。");
            return false;
        }

        // Route geometry is simulation/placement data. In BVE route playback,
        // visible rails, sleepers, ballast, platforms and scenery must come from
        // the route's own Structure List / .x assets and Put / Repeater commands.
        // The procedural mesh is retained only for the startup preview.
        ClearSignalModels();
        ClearBackgroundModels();
        if (!CommitRouteGeometryData(prepared.Geometries, diagnostics))
            return false;
        ApplyPreparedRouteMetadata(prepared);
        return true;
    }

    private void ApplyPreparedRouteMetadata(PreparedRoute prepared)
    {
        bool hadStreaming =
            structureStreaming != null || freeObjStreaming != null;
        ShutdownSceneryStreaming();
        // When streaming was active the snapshots do not own resources;
        // ShutdownSceneryStreaming already released them.
        if (!hadStreaming)
        {
            ReleaseModelResult(StructureModels);
            ReleaseModelResult(FreeObjModels);
        }
        StructureModels = null;
        FreeObjModels = null;
        StructureCatalog = prepared.StructureCatalog;
        FreeObjCatalog = prepared.FreeObjCatalog;
        StructurePlacementCatalog = prepared.PlacementCatalog;
        Timetable = prepared.Timetable;
        hasRouteDepartureTime = Timetable != null &&
            Timetable.HasFirstDepartureTime;
        routeDepartureTimeHours = Timetable == null
            ? 0f : (float)Timetable.FirstDepartureTimeHours;
        routeGeometries = new List<BveTrackRailGeometry>(prepared.Geometries);
    }

    public bool LoadRoute(BveRouteDocument document, out List<string> diagnostics)
    {
        PreparedRoute prepared = PrepareRoute(document, null);
        return CommitPreparedRoute(prepared, out diagnostics);
    }

    /// <summary>
    /// Calculates route catalogs, interpreted states and rail samples on a
    /// worker thread, yielding each Unity frame while the calculation runs.
    /// Unity scene objects are still created only on the main thread.
    /// </summary>
    public System.Collections.Generic.IEnumerator<object> LoadRouteIncrementally(
        BveRouteDocument document,
        Action<string, float> progress,
        Action<bool, List<string>> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };

        if (document == null)
        {
            completed(false, new List<string> { "路線ドキュメントがありません。" });
            yield break;
        }
        if (playerTrain != null)
        {
            completed(false, new List<string> {
                "運転中は路線を切り替えられません。先に「路線選択へ」で運転を終了してください。"
            });
            yield break;
        }

        var preparationProgress = new RoutePreparationProgress();
        progress(preparationProgress.Message, preparationProgress.Percent);
        System.Threading.Tasks.Task<PreparedRoute> preparation =
            System.Threading.Tasks.Task.Run(
                () => PrepareRoute(document, preparationProgress));
        int lastReportedPercent = preparationProgress.Percent;
        string lastReportedMessage = preparationProgress.Message;
        while (!preparation.IsCompleted)
        {
            int currentPercent = preparationProgress.Percent;
            string currentMessage = preparationProgress.Message;
            if (currentPercent != lastReportedPercent ||
                currentMessage != lastReportedMessage)
            {
                progress(currentMessage, currentPercent);
                lastReportedPercent = currentPercent;
                lastReportedMessage = currentMessage;
            }
            yield return null;
        }
        if (preparationProgress.Percent != lastReportedPercent ||
            preparationProgress.Message != lastReportedMessage)
            progress(preparationProgress.Message, preparationProgress.Percent);

        if (preparation.IsFaulted)
        {
            var errors = new List<string>();
            errors.Add("バックグラウンドでの路線解析に失敗しました: " +
                (preparation.Exception == null
                    ? "原因不明"
                    : preparation.Exception.GetBaseException().Message));
            completed(false, errors);
            yield break;
        }
        if (preparation.IsCanceled)
        {
            completed(false, new List<string> {
                "路線解析がキャンセルされました。"
            });
            yield break;
        }

        PreparedRoute prepared = preparation.Result;
        var diagnostics = new List<string>(prepared == null
            ? new List<string>() : prepared.Diagnostics);
        if (prepared == null || !prepared.Success)
        {
            completed(false, diagnostics);
            yield break;
        }
        if (playerTrain != null)
        {
            diagnostics.Add(
                "運転中は路線を切り替えられません。先に「路線選択へ」で運転を終了してください。");
            completed(false, diagnostics);
            yield break;
        }

        ClearSignalModels();
        bool geometrySuccess = false;
        yield return PrepareRouteGeometryForBveAssets(
            prepared.Geometries, diagnostics, progress,
            delegate(bool value) { geometrySuccess = value; });
        if (geometrySuccess)
            ApplyPreparedRouteMetadata(prepared);
        completed(geometrySuccess, diagnostics);
    }

    private static void ReleaseModelResult(BveStructureModelLoadResult result)
    {
        if (result == null) return;
        if (result.Root != null)
            UnityEngine.Object.Destroy(result.Root);
        BveStructureModelLoader.DestroyOwnedResources(result);
    }

    /// <summary>
    /// Loads declared text-.x scenery models from an attached Scenarios tree,
    /// places them against the generated rail geometry, and configures their
    /// renderers for the active shadow runtime.
    /// </summary>
    public bool LoadStructureModels(IBveScenarioTree scenarioTree,
        out List<string> diagnostics)
    {
        diagnostics = new List<string>();
        if (StructureCatalog == null)
        {
            diagnostics.Add("先にLoadRouteで路線を読み込んでください。");
            return false;
        }

        HashSet<string> assetPaths =
            GetScenarioAssetPathIndex(scenarioTree, diagnostics);
        if (scenarioAssetIndexDiagnostics != null &&
            scenarioAssetIndexDiagnostics.Count > 0)
            return false;
        BveStructureModelLoadResult loaded =
            BveStructureModelLoader.Load(StructureCatalog, scenarioTree, assetPaths);
        if (loaded != null && loaded.Diagnostics != null)
            diagnostics.AddRange(loaded.Diagnostics);
        if (loaded == null || !loaded.IsValid || loaded.Root == null)
            return false;

        BveStructureModelLoadResult placed = BveStructurePlacementSceneBuilder.Build(
            loaded, StructurePlacementCatalog, routeGeometries);
        if (placed != null && placed.Diagnostics != null)
            diagnostics.AddRange(placed.Diagnostics);
        if (placed == null || !placed.IsValid || placed.Root == null)
        {
            UnityEngine.Object.Destroy(loaded.Root);
            BveStructureModelLoader.DestroyOwnedResources(loaded);
            return false;
        }

        BveStructureModelLoadResult previousModels = StructureModels;
        GameObject previous = previousModels == null ? null : previousModels.Root;
        placed.Root.transform.SetParent(transform, false);
        BveShadowRuntime.ConfigureHierarchy(placed.Root);
        StructureModels = placed;
        UnityEngine.Object.Destroy(loaded.Root);
        if (previous != null)
            UnityEngine.Object.Destroy(previous);
        if (previousModels != null)
            BveStructureModelLoader.DestroyOwnedResources(previousModels);
        return true;
    }

    private HashSet<string> GetScenarioAssetPathIndex(
        IBveScenarioTree scenarioTree, List<string> diagnostics)
    {
        // A non-null diagnostics list is the cache-initialized sentinel.
        // Selective trees intentionally keep a null path index so every asset
        // is looked up by exact reference instead of indexing the whole folder.
        if (!object.ReferenceEquals(indexedScenarioTree, scenarioTree) ||
            scenarioAssetIndexDiagnostics == null)
        {
            indexedScenarioTree = scenarioTree;
            scenarioAssetIndexDiagnostics = new List<string>();
            IBveScenarioSelectiveTree selectiveTree =
                scenarioTree as IBveScenarioSelectiveTree;
            scenarioAssetPathIndex = selectiveTree == null
                ? BveStructureModelLoader.BuildAssetPathIndex(
                    scenarioTree, scenarioAssetIndexDiagnostics)
                : null;
        }
        if (diagnostics != null && scenarioAssetIndexDiagnostics != null)
            diagnostics.AddRange(scenarioAssetIndexDiagnostics);
        return scenarioAssetPathIndex;
    }

    private System.Collections.IEnumerator GetScenarioAssetPathIndexIncrementally(
        IBveScenarioTree scenarioTree,
        List<string> diagnostics,
        System.Action<int, int> progress,
        System.Action<HashSet<string>> completed)
    {
        if (completed == null) completed = delegate { };
        if (progress == null) progress = delegate { };
        if (object.ReferenceEquals(indexedScenarioTree, scenarioTree) &&
            scenarioAssetIndexDiagnostics != null)
        {
            if (diagnostics != null)
                diagnostics.AddRange(scenarioAssetIndexDiagnostics);
            completed(scenarioAssetPathIndex);
            yield break;
        }

        IBveScenarioSelectiveTree selectiveTree =
            scenarioTree as IBveScenarioSelectiveTree;
        if (selectiveTree != null)
        {
            // Resolve assets lazily through the adapter's cached directory
            // lookups. This avoids enumerating potentially tens of thousands
            // of unrelated files during Structure/FreeObj/vehicle setup.
            indexedScenarioTree = scenarioTree;
            scenarioAssetPathIndex = null;
            scenarioAssetIndexDiagnostics = new List<string>();
            completed(null);
            yield break;
        }

        HashSet<string> builtIndex = null;
        List<string> builtDiagnostics = null;
        yield return BveStructureModelLoader.BuildAssetPathIndexIncrementally(
            scenarioTree, 64,
            delegate(int visited, int total)
            {
                // The provider does not expose a reliable total while
                // enumerating SAF documents. Keep the phase percentage stable
                // and show the number of visited paths instead of inventing one.
                progress(visited, 0);
            },
            delegate(HashSet<string> paths, List<string> messages)
            {
                builtIndex = paths;
                builtDiagnostics = messages;
            });

        indexedScenarioTree = scenarioTree;
        scenarioAssetPathIndex = builtIndex ??
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        scenarioAssetIndexDiagnostics = builtDiagnostics ?? new List<string>();
        if (diagnostics != null)
            diagnostics.AddRange(scenarioAssetIndexDiagnostics);
        completed(scenarioAssetPathIndex);
    }

    /// <summary>
    /// Loads and places Structure models in frame-bounded batches.
    /// </summary>
    public System.Collections.IEnumerator LoadStructureModelsIncrementally(
        IBveScenarioTree scenarioTree,
        System.Action<int, int> progress,
        System.Action<bool, List<string>> completed)
    {
        var diagnostics = new List<string>();
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (StructureCatalog == null)
        {
            diagnostics.Add("先にLoadRouteで路線を読み込んでください。");
            completed(false, diagnostics);
            yield break;
        }

        HashSet<string> assetPaths = null;
        yield return GetScenarioAssetPathIndexIncrementally(
            scenarioTree, diagnostics,
            delegate(int visited, int total) { progress(visited, 0); },
            delegate(HashSet<string> value) { assetPaths = value; });
        if (scenarioAssetIndexDiagnostics != null &&
            scenarioAssetIndexDiagnostics.Count > 0)
        {
            completed(false, diagnostics);
            yield break;
        }
        BveStructureModelLoadResult loaded = null;
        yield return BveStructureModelLoader.LoadIncrementally(
            StructureCatalog, scenarioTree, assetPaths,
            delegate(int done, int total)
            {
                // Reserve the first half of this stage for model import; route
                // placement uses the second half so progress never jumps back.
                progress(done, Math.Max(1, total * 2));
            },
            delegate(BveStructureModelLoadResult value) { loaded = value; });
        if (loaded != null && loaded.Diagnostics != null)
            diagnostics.AddRange(loaded.Diagnostics);
        if (loaded == null || !loaded.IsValid || loaded.Root == null)
        {
            completed(false, diagnostics);
            yield break;
        }

        BveStructureModelLoadResult placed = null;
        yield return BveStructurePlacementSceneBuilder.BuildIncrementally(
            loaded, StructurePlacementCatalog, routeGeometries,
            delegate(int done, int total)
            {
                // Continue from 50% through 100% of the Structure stage.
                progress(done + total, Math.Max(1, total * 2));
            },
            delegate(BveStructureModelLoadResult value) { placed = value; });

        if (placed != null && placed.Diagnostics != null)
            diagnostics.AddRange(placed.Diagnostics);
        if (placed == null || !placed.IsValid || placed.Root == null)
        {
            if (loaded.Root != null) UnityEngine.Object.Destroy(loaded.Root);
            BveStructureModelLoader.DestroyOwnedResources(loaded);
            completed(false, diagnostics);
            yield break;
        }

        BveStructureModelLoadResult previousModels = StructureModels;
        GameObject previous = previousModels == null ? null : previousModels.Root;
        placed.Root.transform.SetParent(transform, false);
        BveShadowRuntime.ConfigureHierarchy(placed.Root);
        StructureModels = placed;
        if (loaded.Root != null) UnityEngine.Object.Destroy(loaded.Root);
        if (previous != null) UnityEngine.Object.Destroy(previous);
        if (previousModels != null)
            BveStructureModelLoader.DestroyOwnedResources(previousModels);
        completed(true, diagnostics);
    }

    /// <summary>
    /// Instantiates each Background.Change structure from the hidden Structure
    /// List templates and keeps it parented to the active camera.
    /// </summary>
    public bool LoadBackgroundModels(
        BveBackgroundChangeCatalog catalog,
        out List<string> diagnostics)
    {
        diagnostics = new List<string>();
        ClearBackgroundModels();
        if (catalog == null || catalog.Changes == null ||
            catalog.Changes.Count == 0)
            return true;
        if (StructureModels == null || !StructureModels.IsValid)
        {
            diagnostics.Add(
                "Background.Change の背景モデルを読み込むためのStructureモデルがありません。");
            return false;
        }

        double initialTrackPosition = 0.0;
        BveTrackRailGeometry drivingRail = null;
        for (int i = 0; i < routeGeometries.Count; i++)
        {
            if (routeGeometries[i] != null && routeGeometries[i].RailIndex == 0)
            {
                drivingRail = routeGeometries[i];
                break;
            }
        }
        if (drivingRail == null && routeGeometries.Count > 0)
            drivingRail = routeGeometries[0];
        if (drivingRail != null && drivingRail.Samples != null &&
            drivingRail.Samples.Count > 0)
            initialTrackPosition = drivingRail.Samples[0].TrackPosition;

        Camera camera = Camera.main;
        Transform parent = camera == null ? transform : camera.transform;
        backgroundSceneController = BveBackgroundSceneController.Build(
            catalog, StructureModels, parent, initialTrackPosition, diagnostics);
        return backgroundSceneController != null;
    }

    public void ClearBackgroundModels()
    {
        if (backgroundSceneController != null &&
            backgroundSceneController.Root != null)
            UnityEngine.Object.Destroy(backgroundSceneController.Root);
        backgroundSceneController = null;
    }

    /// <summary>
    /// Places static Signal.Put heads using the already loaded Structure models.
    /// Signal aspect changes are not animated in this stage.
    /// </summary>
    public bool LoadSignalModels(
        IList<BveSignalStructureBinding> bindings,
        out List<string> diagnostics)
    {
        diagnostics = new List<string>();
        ClearSignalModels();
        if (StructureModels == null || !StructureModels.IsValid)
        {
            diagnostics.Add("信号機の Structure モデルが読み込まれていません。");
            return false;
        }

        GameObject built = BveSignalPlacementSceneBuilder.Build(
            StructureModels,
            bindings,
            StructurePlacementCatalog == null
                ? null : StructurePlacementCatalog.TrackKeyToRailIndex,
            routeGeometries,
            transform,
            diagnostics);
        if (built == null) return false;
        signalModelsRoot = built;
        signalSceneController = built.GetComponent<BveSignalSceneController>();
        return signalSceneController != null;
    }

    private void ClearSignalModels()
    {
        if (signalModelsRoot != null)
            UnityEngine.Object.Destroy(signalModelsRoot);
        signalModelsRoot = null;
        signalSceneController = null;
    }

    /// <summary>
    /// Loads and places Structure.FreeObj models independently from Structure.Load.
    /// FreeObj and Structure use separate index spaces and separate resource ownership.
    /// </summary>
    public bool LoadFreeObjModels(IBveScenarioTree scenarioTree,
        out List<string> diagnostics)
    {
        diagnostics = new List<string>();
        if (FreeObjCatalog == null)
        {
            diagnostics.Add("先にLoadRouteでFreeObj定義を読み込んでください。");
            return false;
        }
        HashSet<string> assetPaths =
            GetScenarioAssetPathIndex(scenarioTree, diagnostics);
        if (scenarioAssetIndexDiagnostics != null &&
            scenarioAssetIndexDiagnostics.Count > 0)
            return false;
        BveStructureModelLoadResult loaded =
            BveStructureModelLoader.Load(FreeObjCatalog, scenarioTree, assetPaths);
        if (loaded != null && loaded.Diagnostics != null)
            diagnostics.AddRange(loaded.Diagnostics);
        if (loaded == null || !loaded.IsValid || loaded.Root == null)
            return false;

        BveStructureModelLoadResult placed =
            BveStructurePlacementSceneBuilder.BuildFreeObj(
                loaded, FreeObjCatalog, routeGeometries);
        if (placed != null && placed.Diagnostics != null)
            diagnostics.AddRange(placed.Diagnostics);
        if (placed == null || !placed.IsValid || placed.Root == null)
        {
            if (loaded.Root != null) UnityEngine.Object.Destroy(loaded.Root);
            BveStructureModelLoader.DestroyOwnedResources(loaded);
            return false;
        }

        BveStructureModelLoadResult previousModels = FreeObjModels;
        placed.Root.transform.SetParent(transform, false);
        BveShadowRuntime.ConfigureHierarchy(placed.Root);
        FreeObjModels = placed;
        if (loaded.Root != null) UnityEngine.Object.Destroy(loaded.Root);
        if (previousModels != null)
        {
            if (previousModels.Root != null)
                UnityEngine.Object.Destroy(previousModels.Root);
            BveStructureModelLoader.DestroyOwnedResources(previousModels);
        }
        return true;
    }

    /// <summary>
    /// Loads and places FreeObj models in frame-bounded batches.
    /// </summary>
    public System.Collections.IEnumerator LoadFreeObjModelsIncrementally(
        IBveScenarioTree scenarioTree,
        System.Action<int, int> progress,
        System.Action<bool, List<string>> completed)
    {
        var diagnostics = new List<string>();
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (FreeObjCatalog == null)
        {
            diagnostics.Add("先にLoadRouteでFreeObj定義を読み込んでください。");
            completed(false, diagnostics);
            yield break;
        }

        HashSet<string> assetPaths = null;
        yield return GetScenarioAssetPathIndexIncrementally(
            scenarioTree, diagnostics,
            delegate(int visited, int total) { progress(visited, 0); },
            delegate(HashSet<string> value) { assetPaths = value; });
        if (scenarioAssetIndexDiagnostics != null &&
            scenarioAssetIndexDiagnostics.Count > 0)
        {
            completed(false, diagnostics);
            yield break;
        }
        BveStructureModelLoadResult loaded = null;
        yield return BveStructureModelLoader.LoadIncrementally(
            FreeObjCatalog, scenarioTree, assetPaths,
            delegate(int done, int total)
            {
                // Import the FreeObj templates in the first half of this stage.
                progress(done, Math.Max(1, total * 2));
            },
            delegate(BveStructureModelLoadResult value) { loaded = value; });
        if (loaded != null && loaded.Diagnostics != null)
            diagnostics.AddRange(loaded.Diagnostics);
        if (loaded == null || !loaded.IsValid || loaded.Root == null)
        {
            completed(false, diagnostics);
            yield break;
        }

        var placements = new BveStructurePlacementCatalog();
        if (FreeObjCatalog.Placements != null)
        {
            for (int i = 0; i < FreeObjCatalog.Placements.Count; i++)
            {
                BveFreeObjPlacement item = FreeObjCatalog.Placements[i];
                if (item == null) continue;
                placements.Placements.Add(new BveStructurePlacement
                {
                    StructureIndex = item.Index,
                    RailIndex = item.RailIndex,
                    X = item.X, Y = item.Y, Z = item.Z,
                    TrackPosition = item.TrackPosition,
                    SourcePath = item.SourcePath,
                    LineNumber = item.LineNumber
                });
            }
        }

        BveStructureModelLoadResult placed = null;
        yield return BveStructurePlacementSceneBuilder.BuildIncrementally(
            loaded, placements, routeGeometries,
            delegate(int done, int total)
            {
                // Continue through the placement half without resetting progress.
                progress(done + total, Math.Max(1, total * 2));
            },
            delegate(BveStructureModelLoadResult value) { placed = value; });

        if (placed != null && placed.Diagnostics != null)
            diagnostics.AddRange(placed.Diagnostics);
        if (placed == null || !placed.IsValid || placed.Root == null)
        {
            if (loaded.Root != null) UnityEngine.Object.Destroy(loaded.Root);
            BveStructureModelLoader.DestroyOwnedResources(loaded);
            completed(false, diagnostics);
            yield break;
        }

        BveStructureModelLoadResult previousModels = FreeObjModels;
        placed.Root.transform.SetParent(transform, false);
        BveShadowRuntime.ConfigureHierarchy(placed.Root);
        FreeObjModels = placed;
        if (loaded.Root != null) UnityEngine.Object.Destroy(loaded.Root);
        if (previousModels != null)
        {
            if (previousModels.Root != null)
                UnityEngine.Object.Destroy(previousModels.Root);
            BveStructureModelLoader.DestroyOwnedResources(previousModels);
        }
        completed(true, diagnostics);
    }

    /// <summary>
    /// Distance where the train will start, computed before scenery loading
    /// so streaming can preload only the window around the first station.
    /// </summary>
    public double GetInitialTrackPosition(
        IList<BveRouteTimetableStop> stationStops)
    {
        BveTrackRailGeometry drivingRail = null;
        for (int i = 0; i < routeGeometries.Count; i++)
        {
            if (routeGeometries[i] != null &&
                routeGeometries[i].RailIndex == 0)
            {
                drivingRail = routeGeometries[i];
                break;
            }
        }
        if (drivingRail == null && routeGeometries.Count > 0)
            drivingRail = routeGeometries[0];
        if (drivingRail == null || drivingRail.Samples == null ||
            drivingRail.Samples.Count == 0)
            return 0.0;
        string reason;
        return BveTrainStartPositionSelector.Select(
            drivingRail.Samples[0].TrackPosition,
            drivingRail.Samples[drivingRail.Samples.Count - 1].TrackPosition,
            Timetable, stationStops, out reason);
    }

    private void ShutdownSceneryStreaming()
    {
        if (structureStreaming != null)
        {
            structureStreaming.Shutdown();
            UnityEngine.Object.Destroy(structureStreaming.gameObject);
            structureStreaming = null;
        }
        if (freeObjStreaming != null)
        {
            freeObjStreaming.Shutdown();
            UnityEngine.Object.Destroy(freeObjStreaming.gameObject);
            freeObjStreaming = null;
        }
    }

    /// <summary>
    /// Starts Structure streaming: expands the structure lists, pins the
    /// signal/background templates, and loads only the chunks around the
    /// start position. The remaining route streams in while driving, which
    /// replaces the previous whole-route import that took tens of minutes
    /// on large routes.
    /// </summary>
    public System.Collections.IEnumerator BeginStructureStreamingIncrementally(
        IBveScenarioTree scenarioTree,
        double initialTrackPosition,
        ICollection<string> pinnedStructureKeys,
        System.Action<int, int> progress,
        System.Action<bool, List<string>> completed)
    {
        var diagnostics = new List<string>();
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (StructureCatalog == null)
        {
            diagnostics.Add("先にLoadRouteで路線を読み込んでください。");
            completed(false, diagnostics);
            yield break;
        }
        streamingInitialTrackPosition = initialTrackPosition;

        HashSet<string> assetPaths = null;
        yield return GetScenarioAssetPathIndexIncrementally(
            scenarioTree, diagnostics,
            delegate(int visited, int total) { progress(visited, 0); },
            delegate(HashSet<string> value) { assetPaths = value; });
        if (scenarioAssetIndexDiagnostics != null &&
            scenarioAssetIndexDiagnostics.Count > 0)
        {
            completed(false, diagnostics);
            yield break;
        }

        BveStructureLoadCatalog expanded =
            BveStructureModelLoader.ExpandCatalog(
                StructureCatalog, scenarioTree, assetPaths, diagnostics);

        if (structureStreaming != null)
        {
            structureStreaming.Shutdown();
            UnityEngine.Object.Destroy(structureStreaming.gameObject);
            structureStreaming = null;
        }
        var host = new GameObject("BVE Structure Streaming Host");
        host.transform.SetParent(transform, false);
        structureStreaming =
            host.AddComponent<BveSceneryStreamingController>();
        structureStreaming.Initialize(
            "Structure", scenarioTree, assetPaths, expanded,
            StructurePlacementCatalog == null
                ? null : StructurePlacementCatalog.Placements,
            StructurePlacementCatalog == null
                ? null : StructurePlacementCatalog.TrackKeyToRailIndex,
            routeGeometries, transform);

        yield return structureStreaming.LoadPinnedTemplates(
            pinnedStructureKeys, delegate(bool value) { });
        yield return structureStreaming.LoadInitialWindow(
            initialTrackPosition, progress, delegate(bool value) { });

        diagnostics.AddRange(structureStreaming.Diagnostics);
        if (structureStreaming.SuppressedDiagnosticCount > 0)
            diagnostics.Add("ほかストラクチャ診断 " +
                structureStreaming.SuppressedDiagnosticCount +
                " 件を省略しました。");
        diagnostics.Add("ストラクチャは走行中ストリーミングで読み込みます: " +
            structureStreaming.BuildStatusSummary());
        StructureModels = structureStreaming.CreateTemplateSnapshot();
        completed(structureStreaming.LoadedInstanceCount > 0 ||
            structureStreaming.LoadedTemplateCount > 0, diagnostics);
    }

    /// <summary>FreeObj counterpart of BeginStructureStreamingIncrementally.</summary>
    public System.Collections.IEnumerator BeginFreeObjStreamingIncrementally(
        IBveScenarioTree scenarioTree,
        System.Action<int, int> progress,
        System.Action<bool, List<string>> completed)
    {
        var diagnostics = new List<string>();
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (FreeObjCatalog == null)
        {
            diagnostics.Add("先にLoadRouteでFreeObj定義を読み込んでください。");
            completed(false, diagnostics);
            yield break;
        }

        HashSet<string> assetPaths = null;
        yield return GetScenarioAssetPathIndexIncrementally(
            scenarioTree, diagnostics,
            delegate(int visited, int total) { progress(visited, 0); },
            delegate(HashSet<string> value) { assetPaths = value; });
        if (scenarioAssetIndexDiagnostics != null &&
            scenarioAssetIndexDiagnostics.Count > 0)
        {
            completed(false, diagnostics);
            yield break;
        }

        var expanded = new BveStructureLoadCatalog();
        foreach (KeyValuePair<int, BveFreeObjDeclaration> pair
            in FreeObjCatalog.Declarations)
        {
            BveFreeObjDeclaration item = pair.Value;
            if (item == null) continue;
            expanded.Declarations[pair.Key] = new BveStructureLoadDeclaration
            {
                Index = item.Index, ModelPath = item.ModelPath,
                SourcePath = item.SourcePath, LineNumber = item.LineNumber
            };
        }
        var placements = new List<BveStructurePlacement>();
        if (FreeObjCatalog.Placements != null)
        {
            for (int i = 0; i < FreeObjCatalog.Placements.Count; i++)
            {
                BveFreeObjPlacement item = FreeObjCatalog.Placements[i];
                if (item == null) continue;
                placements.Add(new BveStructurePlacement
                {
                    StructureIndex = item.Index,
                    RailIndex = item.RailIndex,
                    X = item.X, Y = item.Y, Z = item.Z,
                    TrackPosition = item.TrackPosition,
                    SourcePath = item.SourcePath,
                    LineNumber = item.LineNumber
                });
            }
        }

        if (freeObjStreaming != null)
        {
            freeObjStreaming.Shutdown();
            UnityEngine.Object.Destroy(freeObjStreaming.gameObject);
            freeObjStreaming = null;
        }
        var host = new GameObject("BVE FreeObj Streaming Host");
        host.transform.SetParent(transform, false);
        freeObjStreaming = host.AddComponent<BveSceneryStreamingController>();
        freeObjStreaming.Initialize(
            "FreeObj", scenarioTree, assetPaths, expanded, placements,
            null, routeGeometries, transform);
        yield return freeObjStreaming.LoadInitialWindow(
            streamingInitialTrackPosition, progress,
            delegate(bool value) { });

        diagnostics.AddRange(freeObjStreaming.Diagnostics);
        if (freeObjStreaming.SuppressedDiagnosticCount > 0)
            diagnostics.Add("ほかFreeObj診断 " +
                freeObjStreaming.SuppressedDiagnosticCount +
                " 件を省略しました。");
        diagnostics.Add("FreeObjは走行中ストリーミングで読み込みます: " +
            freeObjStreaming.BuildStatusSummary());
        FreeObjModels = freeObjStreaming.CreateTemplateSnapshot();
        completed(freeObjStreaming.LoadedInstanceCount > 0 ||
            freeObjStreaming.LoadedTemplateCount > 0, diagnostics);
    }

    /// <summary>
    /// Render diagnostics for the driving HUD, refreshed at most twice a
    /// second so the streaming status stays live without per-frame scans.
    /// </summary>
    public string BuildLiveDiagnosticsSummary()
    {
        long nowMs = liveDiagnosticsClock.ElapsedMilliseconds;
        if (cachedLiveDiagnosticsSummary == null ||
            nowMs - liveDiagnosticsCachedAtMs >= 500)
        {
            liveDiagnosticsCachedAtMs = nowMs;
            cachedLiveDiagnosticsSummary = BuildRenderDiagnosticsSummary();
        }
        return cachedLiveDiagnosticsSummary;
    }

    /// <summary>
    /// Creates a clearly marked placeholder train and connects the selected
    /// scenario's motion/performance data to the live controller. This is a
    /// playable driving scaffold; it is not a substitute for the BVE vehicle model.
    /// </summary>
    private static void ConfigureVehicleAudio(
        BveVehicleRuntimeController controller,
        BveScenarioWorldLoadResult loadResult,
        IBveScenarioTree scenarioTree)
    {
        if (controller == null || controller.AudioRuntime == null ||
            loadResult == null || scenarioTree == null)
            return;
        if (loadResult.VehicleSound == null)
        {
            loadResult.Diagnostics.Add(
                "車両サウンド: Sound設定が読み込めていないため無音です。");
            return;
        }
        // Cache only what the runtime can play today (horn, motor,
        // brake, every [Run] rolling band, [Joint]/[Switch]
        // one-shots and [Flange] loops); a full pack is tens of MB
        // of ATS and handle sounds that nothing plays yet. Run bands
        // and flange loops decode lazily on selection, so listing
        // them all here does not decode tens of MB at driving start.
        var entries = loadResult.VehicleSound.Entries;
        var playable = new List<BVE.Unity.Import.BveVehicleSoundEntry>();
        for (int i = 0; i < entries.Count; i++)
        {
            BVE.Unity.Import.BveVehicleSoundEntry entry = entries[i];
            if (entry == null || !entry.Exists) continue;
            bool horn = string.Equals(entry.Section, "Horn",
                StringComparison.OrdinalIgnoreCase);
            bool motor = string.Equals(entry.Section, "Motor",
                StringComparison.OrdinalIgnoreCase);
            bool run = string.Equals(entry.Section, "Run",
                StringComparison.OrdinalIgnoreCase);
            bool joint = string.Equals(entry.Section, "Joint",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Section, "Switch",
                    StringComparison.OrdinalIgnoreCase);
            bool brake = string.Equals(entry.Section, "Brake",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Section, "Brake Handle",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Section, "AirSpring",
                    StringComparison.OrdinalIgnoreCase);
            bool flange = string.Equals(entry.Section, "Flange",
                StringComparison.OrdinalIgnoreCase);
            if (horn || motor || run || joint || brake || flange)
                playable.Add(entry);
        }
        if (playable.Count == 0)
        {
            loadResult.Diagnostics.Add(
                "車両サウンド: 再生対象（警笛・モーター・走行音）がありません。");
            return;
        }
        // WAV clips are decoded directly from tree bytes; only non-WAV
        // formats still go through the file cache for UnityWebRequest.
        var audioDiagnostics = new List<string>();
        var needsCache = new List<BVE.Unity.Import.BveVehicleSoundEntry>();
        for (int i = 0; i < playable.Count; i++)
            if (!string.Equals(
                    System.IO.Path.GetExtension(playable[i].ResolvedPath),
                    ".wav", StringComparison.OrdinalIgnoreCase))
                needsCache.Add(playable[i]);
        if (needsCache.Count > 0)
            BveVehicleSoundAssetCache.CacheEntries(
                scenarioTree, needsCache,
                System.IO.Path.Combine(
                    Application.persistentDataPath, "bve-audio-cache"),
                audioDiagnostics);
        loadResult.Diagnostics.AddRange(audioDiagnostics);
        controller.AudioRuntime.Configure(playable, scenarioTree,
            loadResult.VehicleSound.MotorNoiseTables);
        int hornCount = 0, motorCount = 0, runCount = 0, jointCount = 0,
            flangeCount = 0;
        for (int i = 0; i < playable.Count; i++)
        {
            if (!playable[i].Exists) continue;
            if (string.Equals(playable[i].Section, "Horn",
                    StringComparison.OrdinalIgnoreCase)) hornCount++;
            else if (string.Equals(playable[i].Section, "Motor",
                    StringComparison.OrdinalIgnoreCase)) motorCount++;
            else if (string.Equals(playable[i].Section, "Run",
                    StringComparison.OrdinalIgnoreCase)) runCount++;
            else if (string.Equals(playable[i].Section, "Joint",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(playable[i].Section, "Switch",
                    StringComparison.OrdinalIgnoreCase)) jointCount++;
            else if (string.Equals(playable[i].Section, "Flange",
                    StringComparison.OrdinalIgnoreCase)) flangeCount++;
        }
        loadResult.Diagnostics.Add(
            "車両サウンド: 警笛" + hornCount + "件・モーター" + motorCount +
            "件・走行音" + runCount + "帯域・継目音" + jointCount +
            "件・フランジ音" + flangeCount +
            "帯域を再生対象に設定しました。");
    }

    public bool TryStartDriving(
        BveScenarioWorldLoadResult loadResult,
        IBveScenarioTree scenarioTree,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (loadResult == null || !loadResult.Success)
        {
            diagnostic = "走行開始には、路線の読み込みが必要です。";
            return false;
        }
        if (playerTrain != null)
        {
            diagnostic = "すでに運転中です。先に運転を終了してください。";
            return false;
        }

        BveTrackRailGeometry drivingRail = null;
        for (int i = 0; i < routeGeometries.Count; i++)
        {
            if (routeGeometries[i] != null && routeGeometries[i].RailIndex == 0)
            {
                drivingRail = routeGeometries[i];
                break;
            }
        }
        if (drivingRail == null && routeGeometries.Count > 0)
            drivingRail = routeGeometries[0];
        if (drivingRail == null || drivingRail.Samples == null ||
            drivingRail.Samples.Count < 2)
        {
            diagnostic = "運転に使用できる線路データがありません。";
            return false;
        }

        // Start with the complete estimated consist inside the sampled rail
        // instead of placing its rear cars before the first available sample.
        double routeStartTrackPosition = drivingRail.Samples[0].TrackPosition;
        double routeEndTrackPosition =
            drivingRail.Samples[drivingRail.Samples.Count - 1].TrackPosition;

        // BVE scenarios start at the first scheduled station stop, not at
        // distance zero. Real maps often place the first station many
        // kilometres into the distance scale with no structures before it,
        // so starting at the first rail sample showed only sky and ground.
        string startReason;
        double trainStartTrackPosition = BveTrainStartPositionSelector.Select(
            routeStartTrackPosition, routeEndTrackPosition,
            Timetable, loadResult.StationStops, out startReason);
        bool startsAtStation =
            trainStartTrackPosition > routeStartTrackPosition + 1e-6;
        loadResult.Diagnostics.Add(
            "列車開始位置: " + trainStartTrackPosition.ToString("0.0") +
            " m（" + startReason + "、路線範囲 " +
            routeStartTrackPosition.ToString("0.0") + "～" +
            routeEndTrackPosition.ToString("0.0") + " m）。");

        BveVehicleConsistLayout launchLayout;
        string layoutDiagnostic;
        if (!startsAtStation &&
            loadResult.VehicleParameters != null &&
            BveVehicleConsistLayout.TryCreate(
                loadResult.VehicleParameters, out launchLayout, out layoutDiagnostic))
        {
            // No station stop to start from: keep the complete estimated
            // consist inside the sampled rail instead of placing its rear
            // cars before the first available sample.
            trainStartTrackPosition +=
                launchLayout.CarLengthM * (launchLayout.Cars.Count - 1) * 0.5;
            // Very short routes may not contain the estimated full consist
            // offset. Keep the initial controller position inside the sampled
            // rail range rather than failing Initialize() before the first frame.
            if (trainStartTrackPosition > routeEndTrackPosition)
            {
                trainStartTrackPosition = routeEndTrackPosition;
                loadResult.Diagnostics.Add(
                    "路線長が編成長より短いため、仮車両の開始位置を線路終端に調整しました。");
            }
        }

        GameObject train = new GameObject("BVE Player Train Preview");
        train.transform.SetParent(transform, true);
        try
        {
            MeshFilter filter = train.AddComponent<MeshFilter>();
            MeshRenderer renderer = train.AddComponent<MeshRenderer>();
            playerTrainMesh = BuildPlaceholderTrainMesh();
            filter.sharedMesh = playerTrainMesh;
            string placeholderMaterialDiagnostic;
            if (BveRuntimeMaterialUtility.TryCreateMaterial(
                "BVE Player Train Placeholder Material",
                new Color(0.12f, 0.32f, 0.62f, 1f),
                out playerTrainMaterial, out placeholderMaterialDiagnostic))
            {
                renderer.sharedMaterial = playerTrainMaterial;
                loadResult.Diagnostics.Add(
                    "仮車両の描画マテリアルを作成しました。 " +
                    placeholderMaterialDiagnostic);
            }
            else
            {
                // Do not leave a renderer without a material: Unity displays
                // that state as a conspicuous magenta error surface.
                renderer.enabled = false;
                loadResult.Diagnostics.Add(
                    "仮車両の描画を無効にしました: " +
                    placeholderMaterialDiagnostic);
            }
            loadResult.Diagnostics.Add(
                "現在表示中の車両は仮形状です。実車両モデルの読み込み状態は VehicleModelLoaded で判定してください。");
            BveShadowRuntime.ConfigureRenderer(renderer);

            // Vehicle audio (horn/motor/run) lives on the train object;
            // the controller picks it up in Initialize().
            train.AddComponent<BVE.Unity.BveVehicleAudioRuntime>();
            BveMapSoundRuntime mapSoundRuntime =
                train.AddComponent<BveMapSoundRuntime>();
            BveSound3DRuntime sound3dRuntime =
                train.AddComponent<BveSound3DRuntime>();
            BveVehicleRuntimeController controller =
                train.AddComponent<BveVehicleRuntimeController>();
            // Incomplete vehicle data is not filled in with estimated
            // performance: missing tables mean zero force for that
            // section (see PerformanceSourceDiagnosticText).
            BveVehicleMotionConfig motionConfig =
                loadResult.VehicleMotionConfig;
            if (motionConfig == null)
            {
                // No Parameters file: official BVE default values only.
                string defaultDiagnostic;
                new BveVehicleParametersDocument().TryCreateMotionConfig(
                    out motionConfig, out defaultDiagnostic);
            }
            if (!controller.Initialize(
                train, drivingRail, trainStartTrackPosition, motionConfig))
            {
                UnityEngine.Object.Destroy(train);
                ReleasePlayerTrainResources();
                diagnostic = "仮車両の走行状態を初期化できませんでした。";
                return false;
            }

            // This path initializes the controller directly (rather than via
            // InitializeFromScenarioLoadResult), so route safety, block
            // signal state and the rendered signal scene are attached here.
            controller.ConfigureSignalSceneController(signalSceneController);
            controller.ConfigureRouteSafetyEvents(loadResult.RouteSafetyEvents);
            controller.ConfigureRouteSignalRuntime(
                loadResult.RouteSafetyEvents, loadResult.SignalAspects);
            controller.ConfigureStationStops(loadResult.StationStops);
            controller.ConfigureDoors(loadResult.VehicleParameters == null
                ? 0.0 : loadResult.VehicleParameters.DoorCloseTimeSeconds);
            ConfigureVehicleAudio(controller, loadResult, scenarioTree);
            // RollingNoise.Change / JointNoise.Play /
            // FlangeNoise.Change drive the vehicle [Run] bands,
            // [Joint] one-shots and [Flange] loop by distance.
            if (controller.AudioRuntime != null &&
                loadResult.MapSounds != null &&
                loadResult.MapSounds.TrackNoiseEvents.Count > 0)
            {
                controller.AudioRuntime.ConfigureTrackNoise(
                    loadResult.MapSounds.TrackNoiseEvents,
                    delegate
                    {
                        return controller.CurrentPose == null
                            ? trainStartTrackPosition
                            : controller.CurrentPose.TrackPosition;
                    },
                    trainStartTrackPosition);
                loadResult.Diagnostics.Add(
                    "走行・継目音: RollingNoise.Change " +
                    loadResult.MapSounds.RollingNoiseChangeCount +
                    "件・JointNoise.Play " +
                    loadResult.MapSounds.JointNoisePlayCount +
                    "件・FlangeNoise.Change " +
                    loadResult.MapSounds.FlangeNoiseChangeCount +
                    "件を車両サウンドに接続しました。");
            }
            // Map sounds (announcements) are independent of the vehicle
            // audio runtime so their playback/failure state can be told
            // apart from motor/run/horn in the HUD diagnostic.
            mapSoundRuntime.Configure(
                loadResult.MapSounds, scenarioTree,
                delegate
                {
                    return controller.CurrentPose == null
                        ? trainStartTrackPosition
                        : controller.CurrentPose.TrackPosition;
                },
                trainStartTrackPosition,
                delegate { return controller.StationStopRuntime; });
            // Ground sounds (crossing bells, station chimes) loop at
            // their placements with distance-based volume; separate
            // runtime so the HUD can tell them apart from announcements.
            sound3dRuntime.Configure(
                loadResult.MapSounds, scenarioTree,
                delegate
                {
                    return controller.CurrentPose == null
                        ? trainStartTrackPosition
                        : controller.CurrentPose.TrackPosition;
                });
            controller.ConfigureBackgroundSceneController(backgroundSceneController);
            if (controller.NextStationStop != null)
                loadResult.Diagnostics.Add("運転中の次停車駅を設定しました: " +
                    controller.NextStationStop.StationName + " (" +
                    controller.DistanceToNextStationStopMeters.ToString("0.0") + "m)");

            if (loadResult.VehicleParameters != null)
            {
                BveAirBrakeConfiguration airBrakeConfiguration =
                    loadResult.VehicleParameters.AirBrakeConfiguration;
                string airBrakeDiagnostic;
                int airBrakeCarCount = Math.Max(1,
                    loadResult.VehicleParameters.MotorcarCount +
                    loadResult.VehicleParameters.TrailerCount);
                if (controller.ConfigureAirBrakeSystem(
                    airBrakeConfiguration, airBrakeCarCount,
                    out airBrakeDiagnostic))
                {
                    loadResult.Diagnostics.Add(
                        "空気ブレーキ系統を接続しました (" +
                        loadResult.VehicleParameters.BrakeSystemSection +
                        ", 編成 " + airBrakeCarCount + " 両)。");
                }
                else if (!string.IsNullOrEmpty(airBrakeDiagnostic))
                {
                    loadResult.Diagnostics.Add(
                        "空気ブレーキ系統を利用できません: " +
                        airBrakeDiagnostic);
                }
            }

            if (loadResult.VehiclePerformance != null)
            {
                // Initialize first so the controller's fresh-run reset does
                // not clear the performance step state configured below.
                // Preserve the Vehicle Parameters load-compensation switch.
                bool loadCompensatingEnabled =
                    loadResult.VehicleParameters != null &&
                    loadResult.VehicleParameters.LoadCompensating;
                string performanceDiagnostic;
                if (!controller.ConfigurePerformance(
                    loadResult.VehiclePerformance,
                    loadCompensatingEnabled,
                    out performanceDiagnostic))
                {
                    loadResult.Diagnostics.Add(
                        "車両性能データを適用できません（推定で補いません）: " +
                        performanceDiagnostic);
                }
            }
            else
            {
                loadResult.Diagnostics.Add(
                    "PerformanceCurve がないため、引張力・電気制動力0で運転します。");
            }

            if (loadResult.VehicleParameters != null)
            {
                BveVehicleConsistLayout optionalLayout;
                string optionalLayoutDiagnostic;
                if (BveVehicleConsistLayout.TryCreate(
                    loadResult.VehicleParameters, out optionalLayout,
                    out optionalLayoutDiagnostic))
                    controller.SetConsistLayout(optionalLayout);
                else if (!string.IsNullOrEmpty(optionalLayoutDiagnostic))
                    loadResult.Diagnostics.Add(
                        "編成情報を利用できないため、単純な仮車両で運転します: " +
                        optionalLayoutDiagnostic);
            }

            // A consist.txt beside Vehicle.txt is an optional, explicit
            // model manifest. Never guess a body model from Vehicle.txt.
            string manifestDiagnostic = string.Empty;
            string manifestPath = GetVehicleManifestPath(loadResult.Plan.VehiclePath);
            if (scenarioTree != null && !string.IsNullOrEmpty(manifestPath))
            {
                BveVehicleConsistVisualRuntime consistVisual =
                    train.AddComponent<BveVehicleConsistVisualRuntime>();
                // Structure/FreeObj import has normally indexed this tree
                // already. Reuse that index for the consist instead of walking
                // every Scenarios document again on Android SAF.
                System.Collections.Generic.ISet<string> sharedAssetPaths =
                    object.ReferenceEquals(indexedScenarioTree, scenarioTree)
                        ? scenarioAssetPathIndex : null;
                bool vehicleModelConfigured = sharedAssetPaths != null
                    ? consistVisual.ConfigureFromScenarioManifest(
                        controller, scenarioTree, manifestPath,
                        sharedAssetPaths, out manifestDiagnostic)
                    : consistVisual.ConfigureFromScenarioManifest(
                        controller, scenarioTree, manifestPath,
                        out manifestDiagnostic);
                if (vehicleModelConfigured)
                {
                    loadResult.VehicleModelLoaded = true;
                    renderer.enabled = false;
                    loadResult.Diagnostics.Add(
                        "車両モデルは共有済みScenarios素材インデックスを使用して読み込みました。");
                }
                else if (!string.IsNullOrEmpty(manifestDiagnostic))
                {
                    loadResult.Diagnostics.Add(
                        "実車両モデルは読み込めず、仮車両を表示します: " +
                        manifestDiagnostic);
                }
            }
            else
            {
                loadResult.Diagnostics.Add(
                    "実車両モデルの読み込み設定がありません。現在は Vehicle.txt から車体モデルを自動推測せず、同じフォルダーの consist.txt に車両ごとのテキスト .x モデルを指定した場合のみ実車両を表示します。");
            }

            BveDrivingInputRuntime input =
                train.AddComponent<BveDrivingInputRuntime>();
            playerTrain = train;
            Camera camera = Camera.main;
            if (camera != null)
                input.SetCamera(camera);

            // Surface what actually reached the scene. Previously a
            // successful launch discarded every diagnostic, so missing
            // scenery gave the player no clue which stage had failed.
            string renderSummary = BuildRenderDiagnosticsSummary();
            loadResult.Diagnostics.Add(renderSummary);
            Debug.Log("[BVE58Android] " + renderSummary);
            for (int i = 0; i < loadResult.Diagnostics.Count; i++)
                Debug.Log("[BVE58Android] " + loadResult.Diagnostics[i]);

            // Scenery streams around the moving train from here on.
            if (structureStreaming != null)
                structureStreaming.SetTrainProvider(
                    delegate { return controller.CurrentPose.TrackPosition; },
                    delegate { return controller.MotionState.SpeedMps; },
                    delegate { return controller.LastTravelDirection; });
            if (freeObjStreaming != null)
                freeObjStreaming.SetTrainProvider(
                    delegate { return controller.CurrentPose.TrackPosition; },
                    delegate { return controller.MotionState.SpeedMps; },
                    delegate { return controller.LastTravelDirection; });

            input.Initialize(controller, loadResult.Panel2Config, scenarioTree,
                renderSummary);
            input.SetRenderDiagnosticsProvider(BuildLiveDiagnosticsSummary);
            input.SetPlaceholderTrainVisible(!loadResult.VehicleModelLoaded);
            BveDayNightLightingRuntime drivingClock =
                BveDayNightLightingRuntime.Active;
            if (drivingClock != null)
                drivingClock.BeginDrivingSession(
                    hasRouteDepartureTime, routeDepartureTimeHours);

            return true;
        }
        catch (Exception ex)
        {
            UnityEngine.Object.Destroy(train);
            ReleasePlayerTrainResources();
            diagnostic = "運転車両の初期化に失敗しました: " + ex.Message;
            return false;
        }
    }

    private void ReleasePlayerTrainResources()
    {
        if (playerTrainMesh != null)
            UnityEngine.Object.Destroy(playerTrainMesh);
        if (playerTrainMaterial != null)
            UnityEngine.Object.Destroy(playerTrainMaterial);
        playerTrainMesh = null;
        playerTrainMaterial = null;
    }

    private static string GetVehicleManifestPath(string vehiclePath)
    {
        if (string.IsNullOrWhiteSpace(vehiclePath))
            return string.Empty;
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            vehiclePath, out normalized))
            return string.Empty;
        int slash = normalized.LastIndexOf('/');
        string directory = slash < 0 ? string.Empty :
            normalized.Substring(0, slash + 1);
        return directory + "consist.txt";
    }

    private static Mesh BuildPlaceholderTrainMesh()
    {
        // A simple, unmistakably generic preview body until a real BVE vehicle
        // model and its consist manifest can be loaded.
        var vertices = new List<Vector3>
        {
            new Vector3(-1.25f, 0.0f, -5.0f),
            new Vector3( 1.25f, 0.0f, -5.0f),
            new Vector3( 1.25f, 0.0f,  5.0f),
            new Vector3(-1.25f, 0.0f,  5.0f),
            new Vector3(-1.25f, 3.2f, -5.0f),
            new Vector3( 1.25f, 3.2f, -5.0f),
            new Vector3( 1.25f, 3.2f,  5.0f),
            new Vector3(-1.25f, 3.2f,  5.0f)
        };
        var triangles = new List<int>
        {
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 1, 5, 0, 5, 4,
            1, 2, 6, 1, 6, 5,
            2, 3, 7, 2, 7, 6,
            3, 0, 4, 3, 4, 7
        };
        var mesh = new Mesh();
        mesh.name = "Generic Train Placeholder";
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0, true);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public bool ShowStartupPreview()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 0.0, Gradient = 0.0 },
            new BveRailState { TrackPosition = 120.0, CurveRadius = 0.0, Gradient = 0.0 }
        };
        BveTrackRailGeometry geometry;
        if (!BveTrackGeometryBuilder.TryBuildRail(0, states, 2.0, out geometry))
            return false;
        return ReplaceTrackGeometry(
            new List<BveTrackRailGeometry> { geometry }, new List<string>());
    }

    /// <summary>
    /// Validates and stores the interpreted route alignment without inventing
    /// visible rails or scenery. The actual 3D track is imported from the BVE
    /// route's Structure List (.x models) and placed by Structure.Put/Repeater.
    /// </summary>
    private bool CommitRouteGeometryData(
        IList<BveTrackRailGeometry> geometries,
        List<string> diagnostics)
    {
        if (diagnostics == null) diagnostics = new List<string>();
        if (geometries == null || geometries.Count == 0)
        {
            diagnostics.Add("有効なBVE軌道形状がありません。線路モデルを配置できません。");
            return false;
        }

        int validRailCount = 0;
        for (int i = 0; i < geometries.Count; i++)
        {
            BveTrackRailGeometry geometry = geometries[i];
            if (geometry == null || geometry.Samples == null ||
                geometry.Samples.Count < 2)
            {
                diagnostics.Add("Rail geometry " + i +
                    " は有効なサンプルが2点未満のため使用できません。");
                continue;
            }
            validRailCount++;
        }
        if (validRailCount == 0)
        {
            diagnostics.Add("有効なBVE Rail geometry がありません。");
            return false;
        }

        // Do not leave the synthetic startup preview mixed with real BVE
        // assets after a route has been selected.
        ClearProceduralTrackPreview();
        diagnostics.Add("BVE軌道データを準備しました（" + validRailCount +
            " rail）。3Dレール・枕木・バラスト・駅・沿線物件は、路線が参照する" +
            "Structure List / .x モデルと Put / Repeater の配置データから表示します。");
        return true;
    }

    /// <summary>
    /// Keeps route preparation responsive while checking each BVE rail
    /// alignment. No substitute rail meshes are generated on this path.
    /// </summary>
    private System.Collections.IEnumerator PrepareRouteGeometryForBveAssets(
        IList<BveTrackRailGeometry> geometries,
        List<string> diagnostics,
        Action<string, float> progress,
        Action<bool> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (geometries == null || geometries.Count == 0)
        {
            diagnostics.Add("有効なBVE軌道形状がありません。");
            completed(false);
            yield break;
        }

        int validRailCount = 0;
        for (int i = 0; i < geometries.Count; i++)
        {
            BveTrackRailGeometry geometry = geometries[i];
            if (geometry == null || geometry.Samples == null ||
                geometry.Samples.Count < 2)
            {
                diagnostics.Add("Rail geometry " + i +
                    " は有効なサンプルが2点未満のため使用できません。");
            }
            else
            {
                validRailCount++;
            }

            progress("BVE軌道データを確認中（Rail " + (i + 1) +
                " / " + geometries.Count + "）",
                66f + 27f * (i + 1) / geometries.Count);
            yield return null;
        }

        if (validRailCount == 0)
        {
            diagnostics.Add("有効なBVE Rail geometry がありません。");
            completed(false);
            yield break;
        }

        ClearProceduralTrackPreview();
        diagnostics.Add("BVE軌道データを準備しました（" + validRailCount +
            " rail）。3Dレール・枕木・バラスト・駅・沿線物件は、路線が参照する" +
            "Structure List / .x モデルと Put / Repeater の配置データから表示します。");
        completed(true);
    }

    private void ClearProceduralTrackPreview()
    {
        GameObject previousRoot = trackRoot;
        List<Mesh> previousMeshes = ownedTrackMeshes;
        List<Material> previousMaterials = ownedTrackMaterials;
        trackRoot = null;
        ownedTrackMeshes = new List<Mesh>();
        ownedTrackMaterials = new List<Material>();

        if (previousRoot != null)
            UnityEngine.Object.Destroy(previousRoot);
        DestroyOwnedTrackResources(previousMeshes, previousMaterials);
    }

    private bool ReplaceTrackGeometry(
        IList<BveTrackRailGeometry> geometries,
        List<string> diagnostics)
    {
        if (geometries == null || geometries.Count == 0)
        {
            diagnostics.Add("置き換え可能な線路ジオメトリがありません。現在のワールドを維持します。");
            return false;
        }

        GameObject replacementRoot = new GameObject("BVE Startup Preview Track World");
        var replacementMeshes = new List<Mesh>();
        var replacementMaterials = new List<Material>();
        int groundRailGeometryIndex = FindGroundRailGeometryIndex(geometries);
        if (groundRailGeometryIndex < 0)
            diagnostics.Add("Rail(0) がないため、路線全体の地面ベースは生成しません。");

        bool anyCreated = false;
        for (int i = 0; i < geometries.Count; i++)
        {
            bool railCreated = TryAppendRailGeometry(
                geometries[i], i == groundRailGeometryIndex, replacementRoot,
                replacementMeshes, replacementMaterials, diagnostics);
            anyCreated |= railCreated;
        }
        return CommitTrackGeometryReplacement(
            replacementRoot, replacementMeshes, replacementMaterials,
            anyCreated, diagnostics);
    }

    /// <summary>
    /// Creates one rail group per frame so a route with many named rails does
    /// not instantiate every Unity object in a single frame. Mesh generation
    /// for an individual rail is still synchronous and may be expensive.
    /// </summary>
    private System.Collections.Generic.IEnumerator<object>
        ReplaceTrackGeometryIncrementally(
            IList<BveTrackRailGeometry> geometries,
            List<string> diagnostics,
            Action<string, float> progress,
            Action<bool> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (geometries == null || geometries.Count == 0)
        {
            diagnostics.Add("置き換え可能な線路ジオメトリがありません。現在のワールドを維持します。");
            completed(false);
            yield break;
        }

        GameObject replacementRoot = new GameObject("BVE Generated Track World");
        var replacementMeshes = new List<Mesh>();
        var replacementMaterials = new List<Material>();
        int groundRailGeometryIndex = FindGroundRailGeometryIndex(geometries);
        if (groundRailGeometryIndex < 0)
            diagnostics.Add("Rail(0) がないため、路線全体の地面ベースは生成しません。");

        bool anyCreated = false;
        for (int i = 0; i < geometries.Count; i++)
        {
            bool railCreated = false;
            System.Collections.IEnumerator railBuild = AppendRailGeometryInChunks(
                geometries[i], i == groundRailGeometryIndex, replacementRoot,
                replacementMeshes, replacementMaterials, diagnostics,
                delegate(bool value) { railCreated = value; });
            while (railBuild.MoveNext())
                yield return railBuild.Current;
            anyCreated |= railCreated;
            float percent = 66f + 28f * (i + 1) / geometries.Count;
            progress(
                "Unityメッシュ生成中（Rail " +
                (geometries[i] == null ? "?" : geometries[i].RailIndex.ToString()) +
                " / " + geometries.Count + "）", percent);
            yield return null;
        }

        bool success = CommitTrackGeometryReplacement(
            replacementRoot, replacementMeshes, replacementMaterials,
            anyCreated, diagnostics);
        completed(success);
    }

    private static int FindGroundRailGeometryIndex(
        IList<BveTrackRailGeometry> geometries)
    {
        if (geometries == null) return -1;
        for (int i = 0; i < geometries.Count; i++)
            if (geometries[i] != null && geometries[i].RailIndex == 0)
                return i;
        return -1;
    }

    /// <summary>
    /// Builds rails, ground, sleepers and ballast in bounded overlapping
    /// sample chunks. Adjacent surface chunks share one sample to keep their
    /// seams continuous, while sleeper spacing remains route-aligned and
    /// assigns each shared-boundary sleeper to only one chunk.
    /// </summary>
    private System.Collections.IEnumerator AppendRailGeometryInChunks(
        BveTrackRailGeometry geometry,
        bool includeGround,
        GameObject replacementRoot,
        List<Mesh> replacementMeshes,
        List<Material> replacementMaterials,
        List<string> diagnostics,
        Action<bool> completed)
    {
        if (completed == null) completed = delegate { };
        if (geometry == null || geometry.Samples == null ||
            geometry.Samples.Count < 2)
        {
            diagnostics.Add("描画可能な Rail sample が2点以上ありません。");
            completed(false);
            yield break;
        }

        const int samplesPerChunk = 2048;
        int meshStart = replacementMeshes.Count;
        int materialStart = replacementMaterials.Count;
        GameObject railGroup = new GameObject(
            "BVE Rail Group " + geometry.RailIndex);
        railGroup.transform.SetParent(replacementRoot.transform, false);
        bool completedSuccessfully = false;
        try
        {
            // One material per component and rail, shared by every generated
            // chunk. This avoids multiplying material instances on long routes.
            Material railMaterial = CreateTrackMaterial(
                "BVE Rail Material " + geometry.RailIndex,
                Color.white, replacementMaterials, diagnostics);
            Material groundMaterial = includeGround
                ? CreateTrackMaterial("BVE Ground Material " + geometry.RailIndex,
                    new Color(0.24f, 0.30f, 0.20f, 1f),
                    replacementMaterials, diagnostics)
                : null;
            Material sleeperMaterial = CreateTrackMaterial(
                "BVE Sleeper Material " + geometry.RailIndex,
                new Color(0.34f, 0.25f, 0.16f, 1f),
                replacementMaterials, diagnostics);
            Material ballastMaterial = CreateTrackMaterial(
                "BVE Ballast Material " + geometry.RailIndex,
                new Color(0.38f, 0.36f, 0.32f, 1f),
                replacementMaterials, diagnostics);

            int start = 0;
            int chunkIndex = 0;
            while (start < geometry.Samples.Count - 1)
            {
                int endExclusive = Math.Min(
                    geometry.Samples.Count, start + samplesPerChunk);
                var chunk = new BveTrackRailGeometry
                {
                    RailIndex = geometry.RailIndex
                };
                for (int sampleIndex = start;
                    sampleIndex < endExclusive; sampleIndex++)
                    chunk.Samples.Add(geometry.Samples[sampleIndex]);

                Mesh railMesh;
                string railDiagnostic;
                if (!BveTrackRibbonMeshBuilder.TryBuild(
                    chunk, 1.067f, 0.07f,
                    out railMesh, out railDiagnostic))
                {
                    diagnostics.Add("Rail " + geometry.RailIndex +
                        " の区間 " + chunkIndex + ": " + railDiagnostic);
                    UnityEngine.Object.Destroy(railGroup);
                    for (int i = replacementMeshes.Count - 1; i >= meshStart; i--)
                    {
                        if (replacementMeshes[i] != null)
                            UnityEngine.Object.Destroy(replacementMeshes[i]);
                        replacementMeshes.RemoveAt(i);
                    }
                    for (int i = replacementMaterials.Count - 1; i >= materialStart; i--)
                    {
                        if (replacementMaterials[i] != null)
                            UnityEngine.Object.Destroy(replacementMaterials[i]);
                        replacementMaterials.RemoveAt(i);
                    }
                    completed(false);
                    yield break;
                }

                replacementMeshes.Add(railMesh);
                CreateTrackMeshChild(
                    railGroup,
                    "BVE Rail " + geometry.RailIndex + " Chunk " + chunkIndex,
                    railMesh, railMaterial);

                if (includeGround)
                {
                    Mesh groundMesh;
                    string groundDiagnostic;
                    if (BveRouteGroundMeshBuilder.TryBuild(
                        chunk, 100f, 0.75f,
                        out groundMesh, out groundDiagnostic))
                    {
                        replacementMeshes.Add(groundMesh);
                        CreateTrackMeshChild(
                            railGroup,
                            "BVE Route Ground Rail " + geometry.RailIndex +
                                " Chunk " + chunkIndex,
                            groundMesh, groundMaterial);
                    }
                    else
                    {
                        diagnostics.Add("地面ベース Rail " + geometry.RailIndex +
                            " 区間 " + chunkIndex + ": " + groundDiagnostic);
                    }
                }

                Mesh sleeperMesh;
                string sleeperDiagnostic;
                if (BveTrackSleeperMeshBuilder.TryBuildRange(
                    chunk, 0.60f, 1.067f, 0.24f, 0.14f,
                    chunkIndex == 0, out sleeperMesh, out sleeperDiagnostic))
                {
                    replacementMeshes.Add(sleeperMesh);
                    CreateTrackMeshChild(
                        railGroup,
                        "BVE Procedural Sleepers Rail " + geometry.RailIndex +
                            " Chunk " + chunkIndex,
                        sleeperMesh, sleeperMaterial);
                }
                else
                {
                    diagnostics.Add("枕木 Rail " + geometry.RailIndex +
                        " 区間 " + chunkIndex + ": " + sleeperDiagnostic);
                }

                Mesh ballastMesh;
                string ballastDiagnostic;
                if (BveTrackBallastMeshBuilder.TryBuild(
                    chunk, 1.067f, 0.48f, 0.22f,
                    out ballastMesh, out ballastDiagnostic))
                {
                    replacementMeshes.Add(ballastMesh);
                    CreateTrackMeshChild(
                        railGroup,
                        "BVE Procedural Ballast Rail " + geometry.RailIndex +
                            " Chunk " + chunkIndex,
                        ballastMesh, ballastMaterial);
                }
                else
                {
                    diagnostics.Add("バラスト Rail " + geometry.RailIndex +
                        " 区間 " + chunkIndex + ": " + ballastDiagnostic);
                }

                // Keep one overlapping sample so rail, ground and ballast
                // surface strips join exactly. Sleeper range generation assigns
                // the shared-boundary sleeper to the preceding chunk only.
                start = endExclusive - 1;
                chunkIndex++;
                yield return null;
            }

            completedSuccessfully = true;
            completed(true);
        }
        finally
        {
            // Iterator disposal (including coroutine cancellation) must not
            // leave partially generated meshes or a detached rail hierarchy.
            if (!completedSuccessfully)
            {
                UnityEngine.Object.Destroy(railGroup);
                for (int i = replacementMeshes.Count - 1; i >= meshStart; i--)
                {
                    if (replacementMeshes[i] != null)
                        UnityEngine.Object.Destroy(replacementMeshes[i]);
                    replacementMeshes.RemoveAt(i);
                }
                for (int i = replacementMaterials.Count - 1; i >= materialStart; i--)
                {
                    if (replacementMaterials[i] != null)
                        UnityEngine.Object.Destroy(replacementMaterials[i]);
                    replacementMaterials.RemoveAt(i);
                }
            }
        }
    }

    private bool TryAppendRailGeometry(
        BveTrackRailGeometry geometry,
        bool includeGround,
        GameObject replacementRoot,
        List<Mesh> replacementMeshes,
        List<Material> replacementMaterials,
        List<string> diagnostics)
    {
        if (geometry == null)
        {
            diagnostics.Add("null の Rail ジオメトリをスキップしました。");
            return false;
        }

        int meshStart = replacementMeshes.Count;
        int materialStart = replacementMaterials.Count;
        GameObject railGroup = new GameObject("BVE Rail Group " + geometry.RailIndex);
        railGroup.transform.SetParent(replacementRoot.transform, false);
        try
        {
            Mesh railMesh;
            string diagnostic;
            if (!BveTrackRibbonMeshBuilder.TryBuild(
                geometry, 1.067f, 0.07f, out railMesh, out diagnostic))
            {
                diagnostics.Add("Rail " + geometry.RailIndex + ": " + diagnostic);
                UnityEngine.Object.Destroy(railGroup);
                return false;
            }
            replacementMeshes.Add(railMesh);
            CreateTrackMeshChild(
                railGroup, "BVE Rail " + geometry.RailIndex,
                railMesh, Color.white, false, replacementMaterials);

            if (includeGround)
            {
                Mesh groundMesh;
                string groundDiagnostic;
                if (BveRouteGroundMeshBuilder.TryBuild(
                    geometry, 100f, 0.75f,
                    out groundMesh, out groundDiagnostic))
                {
                    replacementMeshes.Add(groundMesh);
                    CreateTrackMeshChild(
                        railGroup, "BVE Route Ground Base", groundMesh,
                        new Color(0.24f, 0.30f, 0.20f, 1f), true,
                        replacementMaterials);
                }
                else
                {
                    diagnostics.Add("地面ベース: " + groundDiagnostic);
                }
            }

            Mesh sleeperMesh;
            string sleeperDiagnostic;
            if (BveTrackSleeperMeshBuilder.TryBuild(
                geometry, 0.60f, 1.067f, 0.24f, 0.14f,
                out sleeperMesh, out sleeperDiagnostic))
            {
                replacementMeshes.Add(sleeperMesh);
                CreateTrackMeshChild(
                    railGroup, "BVE Procedural Sleepers Rail " + geometry.RailIndex,
                    sleeperMesh, new Color(0.34f, 0.25f, 0.16f, 1f), true,
                    replacementMaterials);
            }
            else
            {
                diagnostics.Add("枕木: " + sleeperDiagnostic);
            }

            Mesh ballastMesh;
            string ballastDiagnostic;
            if (BveTrackBallastMeshBuilder.TryBuild(
                geometry, 1.067f, 0.48f, 0.22f,
                out ballastMesh, out ballastDiagnostic))
            {
                replacementMeshes.Add(ballastMesh);
                CreateTrackMeshChild(
                    railGroup, "BVE Procedural Ballast Rail " + geometry.RailIndex,
                    ballastMesh, new Color(0.38f, 0.36f, 0.32f, 1f), true,
                    replacementMaterials);
            }
            else
            {
                diagnostics.Add("バラスト: " + ballastDiagnostic);
            }
            return true;
        }
        catch (Exception ex)
        {
            UnityEngine.Object.Destroy(railGroup);
            for (int i = replacementMeshes.Count - 1; i >= meshStart; i--)
            {
                if (replacementMeshes[i] != null)
                    UnityEngine.Object.Destroy(replacementMeshes[i]);
                replacementMeshes.RemoveAt(i);
            }
            for (int i = replacementMaterials.Count - 1; i >= materialStart; i--)
            {
                if (replacementMaterials[i] != null)
                    UnityEngine.Object.Destroy(replacementMaterials[i]);
                replacementMaterials.RemoveAt(i);
            }
            diagnostics.Add(
                "Rail " + geometry.RailIndex + " のUnityオブジェクト生成に失敗しました: " +
                ex.Message);
            return false;
        }
    }

    private static Material CreateTrackMaterial(
        string objectName,
        Color color,
        List<Material> ownedMaterials,
        List<string> diagnostics)
    {
        Material material;
        string materialDiagnostic;
        if (!BveRuntimeMaterialUtility.TryCreateMaterial(
            objectName, color, out material, out materialDiagnostic))
        {
            if (diagnostics != null)
                diagnostics.Add("BVEマテリアルを作成できません: " +
                    objectName + " / " + materialDiagnostic);
            Debug.LogWarning(
                "BVE 3Dオブジェクトのマテリアルを作成できません: " +
                objectName + " / " + materialDiagnostic);
            return null;
        }

        if (ownedMaterials != null)
            ownedMaterials.Add(material);
        return material;
    }

    private static void CreateTrackMeshChild(
        GameObject parent,
        string objectName,
        Mesh mesh,
        Material sharedMaterial)
    {
        GameObject meshObject = new GameObject(objectName);
        meshObject.transform.SetParent(parent.transform, false);
        MeshFilter filter = meshObject.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        MeshRenderer renderer = meshObject.AddComponent<MeshRenderer>();
        BveShadowRuntime.ConfigureRenderer(renderer);
        if (sharedMaterial == null)
        {
            renderer.enabled = false;
            return;
        }
        renderer.sharedMaterial = sharedMaterial;
    }

    private static void CreateTrackMeshChild(
        GameObject parent,
        string objectName,
        Mesh mesh,
        Color color,
        bool applyColor,
        List<Material> ownedMaterials)
    {
        GameObject meshObject = new GameObject(objectName);
        meshObject.transform.SetParent(parent.transform, false);
        MeshFilter filter = meshObject.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        MeshRenderer renderer = meshObject.AddComponent<MeshRenderer>();
        BveShadowRuntime.ConfigureRenderer(renderer);

        // Do not assume the Built-in Render Pipeline's Standard shader is
        // present. Android builds may use URP, where that shader can be
        // unavailable or stripped. Use the same pipeline-aware resolver as
        // imported BVE structures and the player preview.
        Material material;
        string materialDiagnostic;
        if (!BveRuntimeMaterialUtility.TryCreateMaterial(
            objectName + " Material",
            applyColor ? color : Color.white,
            out material, out materialDiagnostic))
        {
            // A renderer without a supported material appears bright magenta
            // in Unity. Hide only this failed mesh and retain the rest of the
            // route instead of displaying an error-colored placeholder.
            renderer.enabled = false;
            Debug.LogWarning(
                "BVE 3Dオブジェクトのマテリアルを作成できません: " +
                objectName + " / " + materialDiagnostic);
            return;
        }

        ownedMaterials.Add(material);
        renderer.sharedMaterial = material;
    }

    private bool CommitTrackGeometryReplacement(
        GameObject replacementRoot,
        List<Mesh> replacementMeshes,
        List<Material> replacementMaterials,
        bool anyCreated,
        List<string> diagnostics)
    {
        if (!anyCreated)
        {
            UnityEngine.Object.Destroy(replacementRoot);
            DestroyOwnedTrackResources(replacementMeshes, replacementMaterials);
            diagnostics.Add("新しい線路を1本も描画できなかったため、現在のワールドを維持します。");
            return false;
        }

        replacementRoot.transform.SetParent(transform, false);
        GameObject previousRoot = trackRoot;
        List<Mesh> previousMeshes = ownedTrackMeshes;
        List<Material> previousMaterials = ownedTrackMaterials;
        trackRoot = replacementRoot;
        ownedTrackMeshes = replacementMeshes;
        ownedTrackMaterials = replacementMaterials;

        if (previousRoot != null)
            UnityEngine.Object.Destroy(previousRoot);
        DestroyOwnedTrackResources(previousMeshes, previousMaterials);
        return true;
    }

    private static void DestroyOwnedTrackResources(
        IList<Mesh> meshes, IList<Material> materials)
    {
        if (meshes != null)
        {
            for (int i = 0; i < meshes.Count; i++)
                if (meshes[i] != null)
                    UnityEngine.Object.Destroy(meshes[i]);
            meshes.Clear();
        }
        if (materials != null)
        {
            for (int i = 0; i < materials.Count; i++)
                if (materials[i] != null)
                    UnityEngine.Object.Destroy(materials[i]);
            materials.Clear();
        }
    }

    private void OnDestroy()
    {
        Camera drivingCamera = Camera.main;
        if (drivingCamera != null && playerTrain != null)
            drivingCamera.transform.SetParent(null, true);

        if (playerTrain != null)
        {
            UnityEngine.Object.Destroy(playerTrain);
            playerTrain = null;
        }
        ReleasePlayerTrainResources();

        ClearSignalModels();
        bool hadStreaming =
            structureStreaming != null || freeObjStreaming != null;
        ShutdownSceneryStreaming();
        if (!hadStreaming)
        {
            ReleaseModelResult(StructureModels);
            ReleaseModelResult(FreeObjModels);
        }
        StructureModels = null;
        FreeObjModels = null;
        DestroyOwnedTrackResources(ownedTrackMeshes, ownedTrackMaterials);
        ownedTrackMeshes.Clear();
        ownedTrackMaterials.Clear();

        if (activeInstance == this)
            activeInstance = null;
    }

    /// <summary>
    /// The BVE background dome is drawn in the Background queue without
    /// writing depth, and Unity draws the skybox after opaque objects
    /// with a far-depth test, so a skybox clear paints over the whole
    /// dome (the blue sky on device was the default skybox, not the
    /// route background). Clear to a solid sky colour instead: the
    /// dome then shows through, and the colour is only a fallback for
    /// routes without a background model.
    /// </summary>
    private static void ConfigureCameraClear(Camera camera)
    {
        if (camera == null) return;
        camera.clearFlags = CameraClearFlags.Color;
        camera.backgroundColor = new Color(0.45f, 0.62f, 0.82f, 1f);
    }

    public static void CreateWorldIfNeeded()
    {
        if (activeInstance != null)
            return;

        // Create the persistent root before any scene objects. The startup
        // scene is intentionally minimal, so the runtime must survive the
        // scene transition and own every object needed to display the picker.
        GameObject worldObject = new GameObject("BVE World Runtime");
        UnityEngine.Object.DontDestroyOnLoad(worldObject);

        if (Camera.main == null)
        {
            GameObject cameraObject = new GameObject("BVE World Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(worldObject.transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            // Without a listener nothing is audible on device.
            cameraObject.AddComponent<AudioListener>();
            camera.fieldOfView = 50f;
            camera.transform.position = new Vector3(0f, 18f, -24f);
            camera.transform.LookAt(new Vector3(0f, 0f, 48f));
            ConfigureCameraClear(camera);
        }
        else
        {
            ConfigureCameraClear(Camera.main);
            if (Camera.main.gameObject.GetComponent<AudioListener>() == null)
            {
                // A scene camera without a listener would silence everything.
                Camera.main.gameObject.AddComponent<AudioListener>();
            }
        }

        GameObject lightObject = new GameObject("BVE World Light");
        lightObject.transform.SetParent(worldObject.transform, false);
        Light light = lightObject.AddComponent<Light>();
        BveShadowRuntime.ConfigureLight(light);
        activeInstance = worldObject.AddComponent<BveWorldRuntime>();

        // Initialize settings providers before the selection UI builds its
        // shared tabbed settings panel. Unity invokes Awake immediately from
        // AddComponent, so the previous order left both Active references null
        // while the home screen was being constructed.
        BveDayNightLightingRuntime dayNight =
            worldObject.AddComponent<BveDayNightLightingRuntime>();
        dayNight.ConfigureLight(light);
        worldObject.AddComponent<BveGraphicsSettingsRuntime>();
        worldObject.AddComponent<BveCabDisplaySettingsRuntime>();

        activeInstance.SelectionUI = worldObject.AddComponent<BveScenarioSelectionUI>();
        // Do not draw a fabricated track before a BVE scenario is selected.
        // The visible route will be built from that scenario's referenced assets.
    }

    // Build the launcher before the first scene is activated. This avoids
    // depending on a scene-authored camera or Canvas in the minimal startup
    // scene. The persistent root is checked again after scene loading.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void OnBeforeSceneLoad()
    {
        CreateWorldIfNeeded();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void OnAfterSceneLoad()
    {
        CreateWorldIfNeeded();
    }
}
