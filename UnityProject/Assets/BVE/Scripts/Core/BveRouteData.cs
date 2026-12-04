using System;
using System.Collections.Generic;

namespace BVE.Unity.Core
{
    public enum BveCommandCategory
    {
        Curve, Gradient, Station, Signal, SpeedLimit, Track, Structure,
        Sound, Beacon, Section, Include, Other
    }

    [Serializable]
    public sealed class BveRouteEvent
    {
        public double DistanceMeters;
        public string Command;
        public string Arguments;
        public string SourceFile;
        public int SourceLine;
        public BveCommandCategory Category;
    }

    [Serializable]
    public sealed class BveStructureAsset
    {
        public string Key;
        public string AssetPath;
        public string ListFile;
        public bool AssetExists;
    }

    [Serializable]
    public sealed class BveStructurePlacement
    {
        public double DistanceMeters;
        public string StructureKey;
        public string TrackKey;
        public double X, Y, Z, RotationX, RotationY, RotationZ;
        public int Tilt;
        public double Span;
        public string SourceFile;
        public int SourceLine;
    }

    [Serializable]
    public sealed class BveRepeaterSegment
    {
        public string RepeaterKey;
        public string TrackKey;
        public double StartMeters, EndMeters;
        public double X, Y, Z, RotationX, RotationY, RotationZ;
        public int Tilt;
        public double Span, Interval;
        public string[] StructureKeys;
        public string SourceFile;
        public int SourceLine;
    }

    public sealed class BveRouteDocument
    {
        public string Title;
        public string ScenarioPath;
        public string VehicleFilePath;
        public readonly List<string> MapFiles = new List<string>();
        public readonly List<BveRouteEvent> Events = new List<BveRouteEvent>();
        public readonly List<BveStructureAsset> StructureAssets = new List<BveStructureAsset>();
        public readonly List<BveStructurePlacement> StructurePlacements = new List<BveStructurePlacement>();
        public readonly List<BveRepeaterSegment> RepeaterSegments = new List<BveRepeaterSegment>();
        public readonly List<string> Diagnostics = new List<string>();
        public double LengthMeters;

        public IEnumerable<BveRouteEvent> EventsBetween(double fromMeters, double toMeters)
        {
            foreach (var item in Events)
                if (item.DistanceMeters >= fromMeters && item.DistanceMeters <= toMeters)
                    yield return item;
        }
    }
}
