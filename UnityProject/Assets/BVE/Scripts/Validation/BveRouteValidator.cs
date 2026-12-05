using System;
using System.Collections.Generic;
using BVE.Unity.Core;
using BVE.Unity.Geometry;

namespace BVE.Unity.Validation
{
    /// <summary>
    /// Performs a lightweight consistency check after parsing a BVE route.
    /// Diagnostics are non-fatal: unsupported commands are reported rather than discarded.
    /// </summary>
    public static class BveRouteValidator
    {
        public static List<string> Validate(BveRouteDocument route, BveTrackGeometry geometry = null)
        {
            var tracks = new Dictionary<string, BveTrackGeometry>(StringComparer.OrdinalIgnoreCase);
            if (geometry != null) tracks["0"] = geometry;
            return ValidateCore(route, tracks);
        }

        /// <summary>
        /// Validates every generated Track[key] geometry and all track references used by
        /// Structure.Put / Repeater placements. Unlike the single-track overload, this does
        /// not incorrectly report valid secondary-track placements as unsupported.
        /// </summary>
        public static List<string> ValidateAllTracks(
            BveRouteDocument route, IDictionary<string, BveTrackGeometry> geometries)
        {
            return ValidateCore(route, geometries);
        }

        private static List<string> ValidateCore(
            BveRouteDocument route, IDictionary<string, BveTrackGeometry> geometries)
        {
            var messages = new List<string>();
            if (route == null)
            {
                messages.Add("ERROR: Route document is null.");
                return messages;
            }

            if (route.Events.Count == 0)
                messages.Add("ERROR: No route events were parsed.");

            double previousDistance = -1.0;
            for (int i = 0; i < route.Events.Count; i++)
            {
                BveRouteEvent item = route.Events[i];
                if (item == null)
                {
                    messages.Add("ERROR: Null route event at index " + i + ".");
                    continue;
                }

                if (Double.IsNaN(item.DistanceMeters) || Double.IsInfinity(item.DistanceMeters) ||
                    item.DistanceMeters < 0.0)
                    messages.Add(Source(item) + "ERROR: Invalid chainage " + item.DistanceMeters + ".");
                else if (item.DistanceMeters < previousDistance)
                    messages.Add(Source(item) + "WARNING: Events are not ordered by chainage.");

                previousDistance = Math.Max(previousDistance, item.DistanceMeters);
                if (String.IsNullOrWhiteSpace(item.Command))
                    messages.Add(Source(item) + "WARNING: Empty command name.");
            }

            if (route.LengthMeters < 0.0 || Double.IsNaN(route.LengthMeters) ||
                Double.IsInfinity(route.LengthMeters))
                messages.Add("ERROR: Route length is invalid.");
            else if (route.Events.Count > 0 && route.LengthMeters + 0.001 < previousDistance)
                messages.Add("WARNING: Declared route length is shorter than the final event.");

            var assetKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BveStructureAsset asset in route.StructureAssets)
            {
                if (asset == null) continue;
                if (String.IsNullOrWhiteSpace(asset.Key))
                    messages.Add("WARNING: A Structure.Load entry has an empty key.");
                else if (!assetKeys.Add(asset.Key))
                    messages.Add("WARNING: Duplicate Structure.Load key: " + asset.Key);

                if (!asset.AssetExists)
                    messages.Add("WARNING: Missing structure asset: " + asset.AssetPath);
            }

            foreach (BveStructurePlacement placement in route.StructurePlacements)
            {
                if (placement == null) continue;
                if (!assetKeys.Contains(placement.StructureKey ?? String.Empty))
                    messages.Add("WARNING: Structure placement references an unknown key: " +
                        placement.StructureKey + " at " + placement.DistanceMeters + " m.");
                string placementTrack = String.IsNullOrEmpty(placement.TrackKey)
                    ? "0" : placement.TrackKey;
                if (geometries != null && !geometries.ContainsKey(placementTrack))
                    messages.Add("WARNING: Structure placement references an unavailable track: " +
                        placementTrack + " at " + placement.DistanceMeters + " m.");
                if (placement.IsBetweenTracks &&
                    geometries != null &&
                    !geometries.ContainsKey(placement.SecondTrackKey ?? String.Empty))
                    messages.Add("WARNING: Structure.PutBetween references an unavailable second track: " +
                        placement.SecondTrackKey + " at " + placement.DistanceMeters + " m.");
            }

            if (geometries != null && geometries.Count > 0 && route.Events.Count > 0)
            {
                foreach (KeyValuePair<string, BveTrackGeometry> track in geometries)
                {
                    if (track.Value == null)
                    {
                        messages.Add("ERROR: Track " + track.Key + " has no geometry model.");
                        continue;
                    }

                    double lastChecked = -1.0;
                    foreach (BveRouteEvent item in route.Events)
                    {
                        if (item == null || item.DistanceMeters < 0.0 ||
                            Double.IsNaN(item.DistanceMeters) || Double.IsInfinity(item.DistanceMeters) ||
                            Math.Abs(item.DistanceMeters - lastChecked) < 0.000001)
                            continue;

                        try
                        {
                            BveTrackGeometry.TrackSample sample = track.Value.SampleAt(item.DistanceMeters);
                            if (Single.IsNaN(sample.Position.x) || Single.IsInfinity(sample.Position.x) ||
                                Single.IsNaN(sample.Position.y) || Single.IsInfinity(sample.Position.y) ||
                                Single.IsNaN(sample.Position.z) || Single.IsInfinity(sample.Position.z))
                                messages.Add(Source(item) + "ERROR: Track " + track.Key +
                                    " geometry produced a non-finite position.");

                            if (Single.IsNaN(sample.HeadingRadians) || Single.IsInfinity(sample.HeadingRadians) ||
                                !IsFinite(sample.Curvature) || !IsFinite(sample.Radius) ||
                                !IsFinite(sample.GradePermille) || !IsFinite(sample.CantMeters) ||
                                !IsFinite(sample.GaugeMeters))
                                messages.Add(Source(item) + "ERROR: Track " + track.Key +
                                    " geometry produced a non-finite alignment value.");

                            if (sample.GaugeMeters <= 0.1 || sample.GaugeMeters > 3.0)
                                messages.Add(Source(item) + "WARNING: Track " + track.Key +
                                    " has an implausible gauge value: " + sample.GaugeMeters + " m.");
                        }
                        catch (Exception ex)
                        {
                            messages.Add(Source(item) + "ERROR: Track " + track.Key +
                                " geometry sampling failed: " + ex.Message);
                        }
                        lastChecked = item.DistanceMeters;
                    }
                }
            }

            if (messages.Count == 0)
                messages.Add("OK: No route consistency problems were detected by the current validator.");

            return messages;
        }

        private static bool IsFinite(double value)
        {
            return !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        private static string Source(BveRouteEvent item)
        {
            string file = String.IsNullOrEmpty(item.SourceFile) ? "<unknown>" : item.SourceFile;
            return file + ":" + item.SourceLine + " (" + item.DistanceMeters + " m): ";
        }
    }
}
