using System;
using System.Collections.Generic;
using System.Globalization;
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
        private readonly Dictionary<string, GameObject> structureInstances =
            new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private readonly List<GameObject> signalInstances = new List<GameObject>();
        private readonly List<string> diagnostics = new List<string>();
        private sealed class SignalVisualSet
        {
            public int SourceOrder;
            public int CurrentSignalIndex;
            public readonly Dictionary<int, GameObject> AspectModels =
                new Dictionary<int, GameObject>();
            public readonly Dictionary<int, GameObject> GlareModels =
                new Dictionary<int, GameObject>();
        }
        private readonly Dictionary<int, SignalVisualSet> signalVisuals =
            new Dictionary<int, SignalVisualSet>();

        public IReadOnlyList<string> Diagnostics { get { return diagnostics; } }
        public int LoadedModelInstanceCount { get { return instances.Count; } }
        public int LoadedStructureInstanceCount { get { return structureInstances.Count; } }
        public int LoadedSignalModelInstanceCount { get { return signalInstances.Count; } }

        public void Build(BveRouteDocument route, BveTrackGeometry geometry,
            double fromMeters, double toMeters)
        {
            Build(route, geometry, null, fromMeters, toMeters);
        }

        public void Build(BveRouteDocument route, BveTrackGeometry geometry,
            IDictionary<string, BveTrackGeometry> trackGeometries,
            double fromMeters, double toMeters)
        {
            diagnostics.Clear();

            if (route == null || geometry == null)
            {
                ClearInstances();
                diagnostics.Add("Route document and track geometry are required.");
                return;
            }
            if (toMeters < fromMeters)
            {
                ClearInstances();
                diagnostics.Add("Visible chainage range is invalid.");
                return;
            }

            // Signal models are small in number and depend on current block aspects;
            // structure/repeater objects are retained and updated incrementally below.
            ClearSignalInstances();
            var visibleStructureIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var assets = new Dictionary<string, BveStructureAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (BveStructureAsset asset in route.StructureAssets)
                if (asset != null && !String.IsNullOrEmpty(asset.Key))
                    assets[asset.Key] = asset;

            foreach (BveStructurePlacement placement in route.StructurePlacements)
            {
                if (placement.DistanceMeters < fromMeters || placement.DistanceMeters > toMeters)
                    continue;
                AddPlacement(placement, assets, geometry, trackGeometries, visibleStructureIds);
            }

            foreach (BveRepeaterSegment segment in route.RepeaterSegments)
            {
                foreach (BveStructurePlacement placement in
                    BveStructureCommandBuilder.EnumerateRepeaterPlacements(segment, fromMeters, toMeters))
                    AddPlacement(placement, assets, geometry, trackGeometries, visibleStructureIds);
            }

            RemoveStaleStructureInstances(visibleStructureIds);
        }

        /// <summary>
        /// Builds all configured signal aspect models. Only the initial clear-ahead
        /// model is enabled; callers can switch to another route-defined index at runtime.
        /// </summary>
        public void BuildSignals(BveRouteDocument route, BveRouteRuntimeProfile profile,
            BveTrackGeometry mainGeometry, IDictionary<string, BveTrackGeometry> trackGeometries,
            double fromMeters, double toMeters)
        {
            ClearSignalInstances();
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
                    placement.DistanceMeters > toMeters || placement.AspectDefinition == null)
                    continue;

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
                Quaternion rotation = Quaternion.Euler(0f,
                    sample.HeadingRadians * Mathf.Rad2Deg, 0f) *
                    Quaternion.Euler((float)placement.RotationX,
                        (float)placement.RotationY, (float)placement.RotationZ);

                BveRouteBlockSectionInfo blockSection;
                int initialIndex = -1;
                if (profile.TryGetCurrentBlockSection(placement.DistanceMeters, out blockSection) &&
                    blockSection != null)
                    initialIndex = blockSection.GetClearSignalIndex();

                var visual = new SignalVisualSet {
                    SourceOrder = placement.SourceOrder,
                    CurrentSignalIndex = initialIndex
                };
                for (int aspectIndex = 0;
                    aspectIndex < placement.AspectDefinition.StructureKeys.Count; aspectIndex++)
                {
                    string structureKey = placement.AspectDefinition.GetStructureKey(aspectIndex);
                    BveStructureAsset aspectAsset;
                    if (String.IsNullOrEmpty(structureKey) ||
                        !assets.TryGetValue(structureKey, out aspectAsset) ||
                        aspectAsset == null || !aspectAsset.AssetExists ||
                        String.IsNullOrEmpty(aspectAsset.AssetPath))
                    {
                        diagnostics.Add("Signal aspect model is missing for " + placement.AspectKey +
                            " index " + aspectIndex + ": " + structureKey);
                        continue;
                    }

                    GameObject aspectObject = CreateSignalModel(
                        "BVE Signal - " + placement.AspectKey + " [" + aspectIndex + "]",
                        aspectAsset.AssetPath, position, rotation);
                    if (aspectObject == null) continue;
                    visual.AspectModels[aspectIndex] = aspectObject;
                    aspectObject.SetActive(aspectIndex == initialIndex);
                    instances.Add(aspectObject);
                    signalInstances.Add(aspectObject);

                    string glareKey = placement.AspectDefinition.GetGlareStructureKey(aspectIndex);
                    if (!String.IsNullOrEmpty(glareKey))
                    {
                        BveStructureAsset glareAsset;
                        if (!assets.TryGetValue(glareKey, out glareAsset) ||
                            glareAsset == null || !glareAsset.AssetExists ||
                            String.IsNullOrEmpty(glareAsset.AssetPath))
                        {
                            diagnostics.Add("Signal glare structure key was not found: " + glareKey);
                        }
                        else
                        {
                            GameObject glareObject = CreateSignalModel(
                                "BVE Signal Glare - " + placement.AspectKey + " [" + aspectIndex + "]",
                                glareAsset.AssetPath, position, rotation);
                            if (glareObject != null)
                            {
                                visual.GlareModels[aspectIndex] = glareObject;
                                glareObject.SetActive(aspectIndex == initialIndex);
                                instances.Add(glareObject);
                                signalInstances.Add(glareObject);
                            }
                        }
                    }
                }

                if (visual.AspectModels.Count == 0)
                {
                    diagnostics.Add("No signal aspect models could be loaded for " + placement.AspectKey);
                    continue;
                }
                signalVisuals[placement.SourceOrder] = visual;
                if (initialIndex >= 0 && !visual.AspectModels.ContainsKey(initialIndex))
                    diagnostics.Add("Initial clear-ahead signal index " + initialIndex +
                        " has no loaded model for " + placement.AspectKey);
                if (placement.Tilt != 0 || placement.Span > 0.0)
                    diagnostics.Add("Signal placement tilt/span is retained in route data but not yet applied: " +
                        placement.AspectKey);
            }
        }

        private GameObject CreateSignalModel(string objectName, string modelPath,
            Vector3 position, Quaternion rotation)
        {
            var instance = new GameObject(objectName);
            instance.transform.SetParent(transform, false);
            instance.transform.SetPositionAndRotation(position, rotation);
            var modelRenderer = instance.AddComponent<BveXModelRenderer>();
            if (modelRenderer.LoadModel(modelPath)) return instance;

            diagnostics.Add("Could not load signal .x model: " + modelPath);
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
            return null;
        }

        /// <summary>Switches a placed signal to a route-defined signal index.</summary>
        public bool UpdateSignalAspect(int placementSourceOrder, int signalIndex)
        {
            SignalVisualSet visual;
            if (!signalVisuals.TryGetValue(placementSourceOrder, out visual) ||
                !visual.AspectModels.ContainsKey(signalIndex))
                return false;

            foreach (KeyValuePair<int, GameObject> item in visual.AspectModels)
                if (item.Value != null) item.Value.SetActive(item.Key == signalIndex);
            foreach (KeyValuePair<int, GameObject> item in visual.GlareModels)
                if (item.Value != null) item.Value.SetActive(item.Key == signalIndex);
            visual.CurrentSignalIndex = signalIndex;
            return true;
        }

        public bool TryGetCurrentSignalAspect(int placementSourceOrder, out int signalIndex)
        {
            SignalVisualSet visual;
            if (signalVisuals.TryGetValue(placementSourceOrder, out visual))
            {
                signalIndex = visual.CurrentSignalIndex;
                return true;
            }
            signalIndex = -1;
            return false;
        }

        public void ClearInstances()
        {
            for (int i = 0; i < instances.Count; i++)
                DestroySceneObject(instances[i]);
            instances.Clear();
            structureInstances.Clear();
            signalInstances.Clear();
            signalVisuals.Clear();
        }

        private void ClearSignalInstances()
        {
            for (int i = 0; i < signalInstances.Count; i++)
            {
                GameObject instance = signalInstances[i];
                instances.Remove(instance);
                DestroySceneObject(instance);
            }
            signalInstances.Clear();
            signalVisuals.Clear();
        }

        private static void DestroySceneObject(GameObject instance)
        {
            if (instance == null) return;
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
        }

        private static string GetPlacementIdentity(BveStructurePlacement placement)
        {
            if (placement == null) return String.Empty;
            return (placement.SourceFile ?? String.Empty) + "|" +
                placement.SourceLine.ToString(CultureInfo.InvariantCulture) + "|" +
                placement.DistanceMeters.ToString("R", CultureInfo.InvariantCulture) + "|" +
                (placement.StructureKey ?? String.Empty) + "|" +
                (placement.TrackKey ?? String.Empty) + "|" +
                (placement.SecondTrackKey ?? String.Empty) + "|" +
                placement.X.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.Y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.Z.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.RotationX.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.RotationY.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.RotationZ.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.Tilt.ToString(CultureInfo.InvariantCulture) + "|" +
                placement.Span.ToString("R", CultureInfo.InvariantCulture) + "|" +
                placement.IsBetweenTracks.ToString() + "|" +
                placement.BetweenTracksFlag.ToString(CultureInfo.InvariantCulture);
        }

        private void RemoveStaleStructureInstances(HashSet<string> visibleStructureIds)
        {
            var staleKeys = new List<string>();
            foreach (KeyValuePair<string, GameObject> item in structureInstances)
                if (!visibleStructureIds.Contains(item.Key) || item.Value == null)
                    staleKeys.Add(item.Key);

            for (int i = 0; i < staleKeys.Count; i++)
            {
                GameObject instance;
                if (structureInstances.TryGetValue(staleKeys[i], out instance))
                {
                    instances.Remove(instance);
                    DestroySceneObject(instance);
                    structureInstances.Remove(staleKeys[i]);
                }
            }
        }

        private void AddPlacement(BveStructurePlacement placement,
            Dictionary<string, BveStructureAsset> assets, BveTrackGeometry mainGeometry,
            IDictionary<string, BveTrackGeometry> trackGeometries,
            HashSet<string> visibleStructureIds)
        {
            string identity = GetPlacementIdentity(placement);
            visibleStructureIds.Add(identity);
            GameObject existing;
            if (structureInstances.TryGetValue(identity, out existing))
            {
                if (existing != null) return;
                structureInstances.Remove(identity);
            }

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
            structureInstances[identity] = instance;
        }

        private void OnDestroy()
        {
            ClearInstances();
        }
    }
}
