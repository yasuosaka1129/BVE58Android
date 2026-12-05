using System;
using System.Collections.Generic;
using BVE.Unity.Core;
using BVE.Unity.Geometry;
using BVE.Unity.Import;
using UnityEngine;

namespace BVE.Unity.Rendering
{
    /// <summary>
    /// Places imported .x models along the main track for a requested visible chainage window.
    /// This is a first-pass placement renderer; branch tracks, span deformation and advanced culling
    /// are intentionally left for later stages.
    /// </summary>
    public sealed class BveStructureSceneRenderer : MonoBehaviour
    {
        private readonly List<GameObject> instances = new List<GameObject>();
        private readonly List<string> diagnostics = new List<string>();

        public IReadOnlyList<string> Diagnostics { get { return diagnostics; } }

        public void Build(BveRouteDocument route, BveTrackGeometry geometry,
            double fromMeters, double toMeters)
        {
            Build(route, geometry, null, fromMeters, toMeters);
        }

        public void Build(BveRouteDocument route, BveTrackGeometry geometry,
            IDictionary<string, BveTrackGeometry> trackGeometries,
            double fromMeters, double toMeters)
        {
            ClearInstances();
            diagnostics.Clear();

            if (route == null || geometry == null)
            {
                diagnostics.Add("Route document and track geometry are required.");
                return;
            }
            if (toMeters < fromMeters)
            {
                diagnostics.Add("Visible chainage range is invalid.");
                return;
            }

            var assets = new Dictionary<string, BveStructureAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (BveStructureAsset asset in route.StructureAssets)
                if (asset != null && !String.IsNullOrEmpty(asset.Key))
                    assets[asset.Key] = asset;

            foreach (BveStructurePlacement placement in route.StructurePlacements)
            {
                if (placement.DistanceMeters < fromMeters || placement.DistanceMeters > toMeters)
                    continue;
                AddPlacement(placement, assets, geometry, trackGeometries);
            }

            foreach (BveRepeaterSegment segment in route.RepeaterSegments)
            {
                foreach (BveStructurePlacement placement in
                    BveStructureCommandBuilder.EnumerateRepeaterPlacements(segment, fromMeters, toMeters))
                    AddPlacement(placement, assets, geometry, trackGeometries);
            }
        }

        public void ClearInstances()
        {
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i] == null) continue;
                if (Application.isPlaying) Destroy(instances[i]);
                else DestroyImmediate(instances[i]);
            }
            instances.Clear();
        }

        private void AddPlacement(BveStructurePlacement placement,
            Dictionary<string, BveStructureAsset> assets, BveTrackGeometry mainGeometry,
            IDictionary<string, BveTrackGeometry> trackGeometries)
        {
            BveStructureAsset asset;
            if (!assets.TryGetValue(placement.StructureKey ?? "", out asset))
            {
                diagnostics.Add("Structure key was not found in Structure.Load: " + placement.StructureKey);
                return;
            }
            if (!asset.AssetExists || String.IsNullOrEmpty(asset.AssetPath))
            {
                diagnostics.Add("Structure model file is missing: " + asset.AssetPath);
                return;
            }

            string trackKey = String.IsNullOrEmpty(placement.TrackKey) ? "0" : placement.TrackKey;
            BveTrackGeometry geometry = mainGeometry;
            if (!String.Equals(trackKey, "0", StringComparison.OrdinalIgnoreCase))
            {
                if (trackGeometries == null || !trackGeometries.TryGetValue(trackKey, out geometry) ||
                    geometry == null)
                {
                    diagnostics.Add("Structure placement references an unavailable track: " + trackKey);
                    return;
                }
            }

            BveTrackGeometry.TrackSample sample;
            BveTrackGeometry.TrackSample secondSample = default(BveTrackGeometry.TrackSample);
            BveTrackGeometry secondGeometry = null;
            try
            {
                sample = geometry.SampleAt(Math.Max(0.0, placement.DistanceMeters));
                if (placement.IsBetweenTracks)
                {
                    if (trackGeometries == null ||
                        !trackGeometries.TryGetValue(placement.SecondTrackKey ?? "", out secondGeometry) ||
                        secondGeometry == null)
                    {
                        diagnostics.Add("PutBetween references an unavailable second track: " +
                            placement.SecondTrackKey);
                        return;
                    }
                    secondSample = secondGeometry.SampleAt(Math.Max(0.0, placement.DistanceMeters));
                }
            }
            catch (Exception ex)
            {
                diagnostics.Add("Could not sample track for " + placement.StructureKey + ": " + ex.Message);
                return;
            }

            float heading = sample.HeadingRadians * Mathf.Rad2Deg;
            Vector3 right = new Vector3(Mathf.Cos(sample.HeadingRadians), 0f,
                -Mathf.Sin(sample.HeadingRadians));
            Vector3 position;
            if (placement.IsBetweenTracks)
            {
                position = (sample.Position + secondSample.Position) * 0.5f;
                float headingDelta = Mathf.DeltaAngle(heading,
                    secondSample.HeadingRadians * Mathf.Rad2Deg);
                heading += headingDelta * 0.5f;
            }
            else
            {
                position = sample.Position + right * (float)placement.X +
                    Vector3.up * (float)placement.Y;
            }

            var instance = new GameObject("BVE Structure - " + placement.StructureKey);
            instance.transform.SetParent(transform, false);
            instance.transform.SetPositionAndRotation(position,
                Quaternion.Euler(0f, heading, 0f) *
                Quaternion.Euler((float)placement.RotationX,
                    (float)placement.RotationY, (float)placement.RotationZ));

            var modelRenderer = instance.AddComponent<BveXModelRenderer>();
            if (!modelRenderer.LoadModel(asset.AssetPath))
            {
                diagnostics.Add("Could not load supported text .x model: " + asset.AssetPath);
                if (Application.isPlaying) Destroy(instance);
                else DestroyImmediate(instance);
                return;
            }

            if (placement.IsBetweenTracks)
            {
                float width = Vector3.Distance(sample.Position, secondSample.Position);
                float verticalDifference = secondSample.Position.y - sample.Position.y;
                if (!modelRenderer.DeformBetweenTracks(width, verticalDifference,
                    placement.BetweenTracksFlag == 0))
                    diagnostics.Add("PutBetween model could not be deformed (zero-width model): " +
                        placement.StructureKey);
            }
            instances.Add(instance);
        }

        private void OnDestroy()
        {
            ClearInstances();
        }
    }
}
