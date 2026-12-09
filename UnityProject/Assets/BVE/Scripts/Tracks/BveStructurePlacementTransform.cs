using System;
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

        if (geometry == null || geometry.Samples == null || geometry.Samples.Count == 0)
        {
            diagnostic = "配置先の Rail geometry がありません。";
            return false;
        }
        if (placement == null || !IsFinite(placement.TrackPosition) ||
            !IsFinite(placement.X) || !IsFinite(placement.Y) || !IsFinite(placement.Z) ||
            !IsFinite(placement.Span) || placement.Span < 0.0)
        {
            diagnostic = "Structure.Put の配置値が不正です。";
            return false;
        }

        // In BVE 5.8 the modern Put z value is a distance from the current
        // route position, not a local tangent offset. Legacy Structure.Put
        // keeps its historical local-Z behavior.
        double geometryDistance = placement.TrackPosition +
            (placement.HasBveOrientation ? placement.Z : 0.0);
        BveRailSample a = null;
        BveRailSample b = null;
        if (geometryDistance < geometry.Samples[0].TrackPosition - 1e-6 ||
            geometryDistance > geometry.Samples[geometry.Samples.Count - 1].TrackPosition + 1e-6)
        {
            diagnostic = "Structure.Put の配置距離が Rail geometry の範囲外です。";
            return false;
        }

        for (int i = 0; i < geometry.Samples.Count; i++)
        {
            BveRailSample sample = geometry.Samples[i];
            if (sample == null) continue;
            if (Math.Abs(sample.TrackPosition - geometryDistance) <= 1e-6)
            {
                a = sample;
                b = sample;
                break;
            }
            if (i + 1 < geometry.Samples.Count &&
                geometry.Samples[i + 1] != null &&
                sample.TrackPosition < geometryDistance &&
                geometry.Samples[i + 1].TrackPosition > geometryDistance)
            {
                a = sample;
                b = geometry.Samples[i + 1];
                break;
            }
        }

        if (a == null || b == null)
        {
            diagnostic = "Structure.Put の距離に対応する Rail sample を取得できません。";
            return false;
        }

        double t = ReferenceEquals(a, b) ? 0.0 :
            (geometryDistance - a.TrackPosition) / (b.TrackPosition - a.TrackPosition);
        BveRouteVector3 center = Lerp(a.Position, b.Position, t);
        BveRouteVector3 tangent = Lerp(a.Tangent, b.Tangent, t).Normalized;
        if (placement.HasBveOrientation && placement.Span > 1e-6)
        {
            BveRouteVector3 chordStart, chordEnd;
            double halfSpan = placement.Span * 0.5;
            if (!TrySamplePosition(geometry, geometryDistance - halfSpan, out chordStart) ||
                !TrySamplePosition(geometry, geometryDistance + halfSpan, out chordEnd))
            {
                diagnostic = "Structure.Put の span に必要な弦の両端が Rail geometry の範囲外です。";
                return false;
            }
            tangent = (chordEnd - chordStart).Normalized;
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

    private static bool TrySamplePosition(
        BveTrackRailGeometry geometry,
        double distance,
        out BveRouteVector3 position)
    {
        position = new BveRouteVector3();
        if (geometry == null || geometry.Samples == null ||
            geometry.Samples.Count == 0 || !IsFinite(distance) ||
            distance < geometry.Samples[0].TrackPosition - 1e-6 ||
            distance > geometry.Samples[geometry.Samples.Count - 1].TrackPosition + 1e-6)
            return false;

        for (int i = 0; i < geometry.Samples.Count; i++)
        {
            BveRailSample sample = geometry.Samples[i];
            if (sample == null) continue;
            if (Math.Abs(sample.TrackPosition - distance) <= 1e-6)
            {
                position = sample.Position;
                return IsFiniteVector(position);
            }
            if (i + 1 >= geometry.Samples.Count || geometry.Samples[i + 1] == null)
                continue;
            BveRailSample next = geometry.Samples[i + 1];
            if (sample.TrackPosition < distance && next.TrackPosition > distance)
            {
                double t = (distance - sample.TrackPosition) /
                    (next.TrackPosition - sample.TrackPosition);
                position = Lerp(sample.Position, next.Position, t);
                return IsFiniteVector(position);
            }
        }
        return false;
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
        var result = new BveStructureModelLoadResult();
        if (source != null)
        {
            foreach (System.Collections.Generic.KeyValuePair<string, int> keyPair
                in source.StructureKeyToIndex)
                result.StructureKeyToIndex[keyPair.Key] = keyPair.Value;
            if (source.Textures != null) result.Textures.AddRange(source.Textures);
            if (source.Meshes != null) result.Meshes.AddRange(source.Meshes);
            if (source.Materials != null) result.Materials.AddRange(source.Materials);
        }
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
        GameObject root = null;
        try
        {
            root = new GameObject("BVE Placed Structure World");
            BveDistanceLodController lodManager =
                root.AddComponent<BveDistanceLodController>();
            for (int i = 0; i < placements.Placements.Count; i++)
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
                    int numericRail;
                    if (int.TryParse(placement.RailKey, out numericRail))
                        placementRailIndex = numericRail;
                    else if (placements.TrackKeyToRailIndex.TryGetValue(
                        placement.RailKey, out numericRail))
                        placementRailIndex = numericRail;
                    else
                    {
                        result.Diagnostics.Add("Structure[key].Put: Track List に trackKey '" +
                            placement.RailKey + "' がありません。");
                        continue;
                    }
                }

                if (placement.IsBetween)
                {
                    result.Diagnostics.Add("Structure[key].PutBetween は軌道間のメッシュ変形が未実装のため、配置を保留しました。");
                    continue;
                }

                BveTrackRailGeometry referenceRail = null;
                if (railGeometries != null)
                {
                    for (int railIndex = 0; railIndex < railGeometries.Count; railIndex++)
                    {
                        if (railGeometries[railIndex] != null &&
                            railGeometries[railIndex].RailIndex == placementRailIndex)
                        {
                            referenceRail = railGeometries[railIndex];
                            break;
                        }
                    }
                }
                if (referenceRail == null)
                {
                    result.Diagnostics.Add("Structure.Put: Rail " +
                        placement.RailIndex + " の geometry がありません。");
                    continue;
                }

                BveRouteVector3 position, forward, up;
                string diagnostic;
                if (!BveStructurePlacementTransform.TryEvaluate(
                    referenceRail, placement, out position, out forward, out up, out diagnostic))
                {
                    result.Diagnostics.Add("Structure.Put(" + resolvedStructureIndex +
                        ") Rail " + placement.RailIndex + " @ " +
                        placement.TrackPosition + "m: " + diagnostic);
                    continue;
                }

                for (int meshIndex = 0; meshIndex < templates.Count; meshIndex++)
                {
                    GameObject template = templates[meshIndex];
                    if (template == null) continue;
                    MeshFilter sourceFilter = template.GetComponent<MeshFilter>();
                    MeshRenderer sourceRenderer = template.GetComponent<MeshRenderer>();
                    if (sourceFilter == null || sourceFilter.sharedMesh == null)
                    {
                        result.Diagnostics.Add("Structure.Load(" + resolvedStructureIndex +
                            ") のMeshFilterがありません。");
                        continue;
                    }

                    GameObject instance = new GameObject(
                        "Structure " + resolvedStructureIndex + " @ " +
                        placement.TrackPosition + "m Mesh " + meshIndex);
                    instance.transform.SetParent(root.transform, false);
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
                    instance.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
                    MeshRenderer renderer = instance.AddComponent<MeshRenderer>();
                    if (sourceRenderer != null)
                        renderer.sharedMaterials = sourceRenderer.sharedMaterials;

                    // Register with one shared manager instead of adding an
                    // Update callback to every individual scenery object.
                    lodManager.Register(instance.transform, renderer);

                    if (!result.Models.ContainsKey(resolvedStructureIndex))
                        result.Models[resolvedStructureIndex] =
                            new System.Collections.Generic.List<GameObject>();
                    result.Models[resolvedStructureIndex].Add(instance);
                }
            }

            result.Root = root;
            result.IsValid = result.Models.Count > 0;
            if (!result.IsValid)
            {
                UnityEngine.Object.Destroy(root);
                result.Root = null;
            }
            return result;
        }
        catch (Exception ex)
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            result.Diagnostics.Add("Structure.Put の3D配置中に例外が発生しました: " + ex.Message);
            return result;
        }
    }
}
