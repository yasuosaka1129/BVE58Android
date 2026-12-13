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
        public bool IsBetweenTracks;
        public string SecondTrackKey;
        public int BetweenTracksFlag;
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

    [Serializable]
    public sealed class BveStationListEntry
    {
        public string StationKey;
        public string DisplayName;
        public string ArrivalTime;
        public string DepartureTime;
        public BveStationTime ParsedArrivalTime;
        public BveStationTime ParsedDepartureTime;
        public double StoppageSeconds;
        public string DefaultTime;
        public bool SignalFlag;
        public double AlightingSeconds;
        public double PassengerRatio;
        public string ArrivalSoundKey;
        public string DepartureSoundKey;
        public double DoorReopenProbability;
        public double StuckInDoorSeconds;
    }

    [Serializable]
    public sealed class BveSignalAspectDefinition
    {
        public string Key;
        public readonly List<string> StructureKeys = new List<string>();
        public readonly List<string> GlareStructureKeys = new List<string>();
        public string SourceFile;
        public int SourceLine;

        /// <summary>Gets the structure key mapped to a non-negative signal index.</summary>
        public string GetStructureKey(int signalIndex)
        {
            return signalIndex >= 0 && signalIndex < StructureKeys.Count
                ? StructureKeys[signalIndex] : String.Empty;
        }

        /// <summary>Gets the optional glare structure key mapped to a signal index.</summary>
        public string GetGlareStructureKey(int signalIndex)
        {
            return signalIndex >= 0 && signalIndex < GlareStructureKeys.Count
                ? GlareStructureKeys[signalIndex] : String.Empty;
        }
    }

    public sealed class BveRouteDocument
    {
        public string Title;
        public string ScenarioPath;
        // Root directory of an imported route package. Empty for legacy/manual loads.
        public string PackageRootDirectory;
        public string VehicleFilePath;
        public readonly List<string> MapFiles = new List<string>();
        public readonly Dictionary<string, BveStationListEntry> Stations =
            new Dictionary<string, BveStationListEntry>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> StationListFiles = new List<string>();
        public readonly List<BveRouteEvent> Events = new List<BveRouteEvent>();
        public readonly List<string> SignalAspectListFiles = new List<string>();
        public readonly Dictionary<string, BveSignalAspectDefinition> SignalAspects =
            new Dictionary<string, BveSignalAspectDefinition>(StringComparer.OrdinalIgnoreCase);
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
