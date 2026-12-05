using System;
using System.Collections.Generic;
using BVE.Unity.Core;
using BVE.Unity.Geometry;
using BVE.Unity.Import;
using BVE.Unity.Simulation;
using UnityEngine;

namespace BVE.Unity.Rendering
{
    /// <summary>
    /// Places imported .x models along named tracks, including first-pass deformation between two tracks.
    /// Curve-span correction, full switch topology and advanced culling remain future work.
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

        /// <summary>
        /// Builds a static clear-ahead preview of placed ground signals. Signal
        /// occupancy and moving-train aspects are not inferred by this renderer.
        /// </summary>
        public void BuildSignals(BveRouteDocument route, BveRouteRuntimeProfile profile,
            BveTrackGeometry mainGeometry, IDictionary<string, BveTrackGeometry> trackGeometries,
            double fromMeters, double toMeters)
        {
            if (route == null || profile == null || mainGeometry == null)
            {
                diagnostics.Add("Route, signal profile and main track geometry are required for signal preview.");
                return;
            }
            if (toMeters < fromMeters)
            {
                diagnostics.Add("Signal preview chainage range is invalid.");
                return;
            }

            var assets = new Dictionary<string, BveStructureAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (BveStructureAsset asset in route.StructureAssets)
                if (asset != null && !String.IsNullOrEmpty(asset.Key))
                    assets[asset.Key] = asset;

            IList<BveRouteSignalPlacementInfo> placements = profile.GetSignalPlacements();
            for (int i = 0; i < placements.Count; i++)
            {
                BveRouteSignalPlacementInfo placement = placements[i];
                if (placement == null || placement.DistanceMeters < fromMeters ||
                    placement.DistanceMeters > toMeters) continue;

                int signalIndex;
                string structureKey, glareStructureKey;
                if (!profile.TryGetClearSignalStructureKeys(placement, out signalIndex,
                    out structureKey, out glareStructureKey))
                {
                    diagnostics.Add("Could not resolve clear-ahead signal structure at " +
                        placement.DistanceMeters.ToString("0.###") + " m (aspect " +
                        placement.AspectKey + "). Check Section.Begin and Signal.Load.");
                    continue;
                }

                BveStructureAsset asset;
                if (!assets.TryGetValue(structureKey, out asset) || asset == null ||
                    !asset.AssetExists || String.IsNullOrEmpty(asset.AssetPath))
                {
                    diagnostics.Add("Signal structure key was not found or its model is missing: " +
                        structureKey);
                    continue;
                }

                string trackKey = String.IsNullOrEmpty(placement.TrackKey) ? "0" : placement.TrackKey;
                BveTrackGeometry signalGeometry = mainGeometry;
                if (!String.Equals(trackKey, "0", StringComparison.OrdinalIgnoreCase) &&
                    (trackGeometries == null ||
                     !trackGeometries.TryGetValue(trackKey, out signalGeometry) ||
                     signalGeometry == null))
                {
                    diagnostics.Add("Signal placement references an unavailable track: " + trackKey);
                    continue;
                }

                BveTrackGeometry.TrackSample sample;
                try { sample = signalGeometry.SampleAt(Math.Max(0.0, placement.DistanceMeters)); }
                catch (Exception ex)
                {
                    diagnostics.Add("Could not sample track for signal " + placement.AspectKey +
                        ": " + ex.Message);
                    continue;
                }

                Vector3 right = new Vector3(Mathf.Cos(sample.HeadingRadians), 0f,
                    -Mathf.Sin(sample.HeadingRadians));
                Vector3 forward = new Vector3(Mathf.Sin(sample.HeadingRadians), 0f,
                    Mathf.Cos(sample.HeadingRadians));
                Vector3 position = sample.Position + right * (float)placement.X +
                    Vector3.up * (float)placement.Y + forward * (float)placement.Z;
                float heading = sample.HeadingRadians * Mathf.Rad2Deg;
                var instance = new GameObject("BVE Signal - " + placement.AspectKey +
                    " [" + signalIndex + "]");
                instance.transform.SetParent(transform, false);
                instance.transform.SetPositionAndRotation(position,
                    Quaternion.Euler(0f, heading, 0f) *
                    Quaternion.Euler((float)placement.RotationX,
                        (float)placement.RotationY, (float)placement.RotationZ));

                var modelRenderer = instance.AddComponent<BveXModelRenderer>();
                if (!modelRenderer.LoadModel(asset.AssetPath))
                {
                    diagnostics.Add("Could not load signal .x model: " + asset.AssetPath);
                    if (Application.isPlaying) Destroy(instance);
                    else DestroyImmediate(instance);
                    continue;
                }
                instances.Add(instance);

                if (!String.IsNullOrEmpty(glareStructureKey))
                {
                    BveStructureAsset glareAsset;
                    if (!assets.TryGetValue(glareStructureKey, out glareAsset) ||
                        glareAsset == null || !glareAsset.AssetExists ||
                        String.IsNullOrEmpty(glareAsset.AssetPath))
                    {
                        diagnostics.Add("Signal glare structure key was not found: " + glareStructureKey);
                    }
                    else
                    {
                        var glareObject = new GameObject("BVE Signal Glare - " + placement.AspectKey);
                        glareObject.transform.SetParent(transform, false);
                        glareObject.transform.SetPositionAndRotation(position, instance.transform.rotation);
                        var glareRenderer = glareObject.AddComponent<BveXModelRenderer>();
                        if (glareRenderer.LoadModel(glareAsset.AssetPath))
                            instances.Add(glareObject);
                        else
                        {
                            diagnostics.Add("Could not load signal glare .x model: " + glareAsset.AssetPath);
                            if (Application.isPlaying) Destroy(glareObject);
                            else DestroyImmediate(glareObject);
                        }
                    }
                }
                if (placement.Tilt != 0 || placement.Span > 0.0)
                    diagnostics.Add("Signal placement tilt/span is retained in route data but not yet applied: " +
                        placement.AspectKey);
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
