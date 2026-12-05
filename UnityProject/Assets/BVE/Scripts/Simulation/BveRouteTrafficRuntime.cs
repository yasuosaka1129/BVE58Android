using System;
using System.Collections.Generic;

namespace BVE.Unity.Simulation
{
    /// <summary>
    /// Route-local occupancy model for externally supplied forward traffic.
    /// It uses parsed Section.Begin boundaries and never invents signal indices.
    /// Traffic train positions are front chainage; train length extends backward.
    /// </summary>
    public sealed class BveRouteTrafficRuntime
    {
        private sealed class TrafficTrain
        {
            public double FrontChainageMeters;
            public double LengthMeters;
            public double SpeedMetersPerSecond;
            public double MaximumSpeedMetersPerSecond;
            public double AccelerationMetersPerSecondSquared;
            public bool HasAutonomousMotion;
        }

        private readonly BveRouteRuntimeProfile profile;
        private readonly IList<BveRouteBlockSectionInfo> blockSections;
        private readonly Dictionary<string, TrafficTrain> trains =
            new Dictionary<string, TrafficTrain>(StringComparer.OrdinalIgnoreCase);

        public int TrafficTrainCount { get { return trains.Count; } }

        public BveRouteTrafficRuntime(BveRouteRuntimeProfile routeProfile)
        {
            profile = routeProfile ?? throw new ArgumentNullException(nameof(routeProfile));
            blockSections = profile.GetBlockSections();
        }

        /// <summary>
        /// Registers or updates a forward-moving train. The supplied chainage is
        /// the front of the train; its occupied interval extends backward by length.
        /// Invalid IDs, non-finite values and negative chainage are rejected.
        /// </summary>
        public bool SetTrainPosition(string trainId, double frontChainageMeters,
            double trainLengthMeters)
        {
            if (String.IsNullOrWhiteSpace(trainId) ||
                Double.IsNaN(frontChainageMeters) || Double.IsInfinity(frontChainageMeters) ||
                frontChainageMeters < 0.0 ||
                Double.IsNaN(trainLengthMeters) || Double.IsInfinity(trainLengthMeters) ||
                trainLengthMeters <= 0.0 || trainLengthMeters > 1000.0)
                return false;

            trains[trainId.Trim()] = new TrafficTrain
            {
                FrontChainageMeters = frontChainageMeters,
                LengthMeters = trainLengthMeters,
                HasAutonomousMotion = false
            };
            return true;
        }

        /// <summary>
        /// Registers a simple forward-running traffic train. This is a motion
        /// foundation for later timetable/AI integration, not a BVE schedule parser.
        /// Speeds are metres per second and acceleration is metres per second squared.
        /// </summary>
        public bool SetTrainMotion(string trainId, double frontChainageMeters,
            double trainLengthMeters, double initialSpeedMetersPerSecond,
            double maximumSpeedMetersPerSecond, double accelerationMetersPerSecondSquared)
        {
            if (Double.IsNaN(initialSpeedMetersPerSecond) ||
                Double.IsInfinity(initialSpeedMetersPerSecond) || initialSpeedMetersPerSecond < 0.0 ||
                Double.IsNaN(maximumSpeedMetersPerSecond) ||
                Double.IsInfinity(maximumSpeedMetersPerSecond) || maximumSpeedMetersPerSecond <= 0.0 ||
                maximumSpeedMetersPerSecond > 100.0 || initialSpeedMetersPerSecond > maximumSpeedMetersPerSecond ||
                Double.IsNaN(accelerationMetersPerSecondSquared) ||
                Double.IsInfinity(accelerationMetersPerSecondSquared) ||
                accelerationMetersPerSecondSquared <= 0.0 || accelerationMetersPerSecondSquared > 5.0 ||
                !SetTrainPosition(trainId, frontChainageMeters, trainLengthMeters))
                return false;

            TrafficTrain train = trains[trainId.Trim()];
            train.SpeedMetersPerSecond = initialSpeedMetersPerSecond;
            train.MaximumSpeedMetersPerSecond = maximumSpeedMetersPerSecond;
            train.AccelerationMetersPerSecondSquared = accelerationMetersPerSecondSquared;
            train.HasAutonomousMotion = true;
            return true;
        }

        /// <summary>Advances autonomous traffic trains without depending on frame rate.</summary>
        public void Step(float deltaTime, double routeLengthMeters)
        {
            if (Single.IsNaN(deltaTime) || Single.IsInfinity(deltaTime) ||
                Double.IsNaN(routeLengthMeters) || Double.IsInfinity(routeLengthMeters) ||
                routeLengthMeters <= 0.0)
                return;

            double dt = Math.Max(0.0, Math.Min(0.05, deltaTime));
            foreach (TrafficTrain train in trains.Values)
            {
                if (train == null || !train.HasAutonomousMotion || dt <= 0.0) continue;
                train.SpeedMetersPerSecond = Math.Min(
                    train.MaximumSpeedMetersPerSecond,
                    train.SpeedMetersPerSecond + train.AccelerationMetersPerSecondSquared * dt);
                train.FrontChainageMeters = Math.Min(routeLengthMeters,
                    train.FrontChainageMeters + train.SpeedMetersPerSecond * dt);
                if (train.FrontChainageMeters >= routeLengthMeters)
                    train.SpeedMetersPerSecond = 0.0;
            }
        }

        public bool RemoveTrain(string trainId)
        {
            return !String.IsNullOrWhiteSpace(trainId) && trains.Remove(trainId.Trim());
        }

        /// <summary>
        /// Finds the nearest occupied block ahead of a signal. Returns false when
        /// no registered train occupies any block ahead; in that case the caller
        /// should use the route's clear-ahead signal index.
        /// SectionOffset is intentionally not applied until its BVE semantics
        /// have been verified against reference routes.
        /// </summary>
        public bool TryGetOccupiedSectionsAhead(double signalChainageMeters,
            out int occupiedSectionsAhead)
        {
            occupiedSectionsAhead = 0;
            if (Double.IsNaN(signalChainageMeters) ||
                Double.IsInfinity(signalChainageMeters) || signalChainageMeters < 0.0 ||
                blockSections == null || blockSections.Count == 0)
                return false;

            int signalSectionIndex = FindSectionIndex(signalChainageMeters);
            if (signalSectionIndex < 0) return false;

            int nearestOccupiedSection = Int32.MaxValue;
            foreach (TrafficTrain train in trains.Values)
            {
                if (train == null || train.FrontChainageMeters <= signalChainageMeters)
                    continue;

                double occupiedStart = Math.Max(0.0,
                    train.FrontChainageMeters - train.LengthMeters);
                double occupiedEnd = train.FrontChainageMeters;
                for (int sectionIndex = signalSectionIndex;
                    sectionIndex < blockSections.Count; sectionIndex++)
                {
                    double sectionStart = blockSections[sectionIndex].DistanceMeters;
                    double sectionEnd = sectionIndex + 1 < blockSections.Count
                        ? blockSections[sectionIndex + 1].DistanceMeters
                        : Double.PositiveInfinity;
                    if (sectionEnd <= sectionStart) continue;
                    bool overlaps = occupiedEnd > sectionStart &&
                        occupiedStart < sectionEnd;
                    if (overlaps && sectionIndex < nearestOccupiedSection)
                        nearestOccupiedSection = sectionIndex;
                }
            }

            if (nearestOccupiedSection == Int32.MaxValue) return false;
            occupiedSectionsAhead = Math.Max(0,
                nearestOccupiedSection - signalSectionIndex - 1);
            return true;
        }

        private int FindSectionIndex(double chainageMeters)
        {
            int low = 0;
            int high = blockSections.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (blockSections[middle].DistanceMeters <= chainageMeters)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low - 1;
        }
    }
}
