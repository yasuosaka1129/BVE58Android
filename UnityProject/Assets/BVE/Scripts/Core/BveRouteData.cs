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

    public sealed class BveRouteDocument
    {
        public string Title;
        public string ScenarioPath;
        public readonly List<string> MapFiles = new List<string>();
        public readonly List<BveRouteEvent> Events = new List<BveRouteEvent>();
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
