using System;
using System.Collections.Generic;

namespace BVE.Unity.Simulation
{
    /// <summary>
    /// Immutable-by-convention snapshot of one registered traffic train.
    /// Distances are metres and speeds are metres per second.
    /// </summary>
    public sealed class BveTrafficTrainState
    {
        public string TrainId;
        public double FrontChainageMeters;
        public double LengthMeters;
        public double SpeedMetersPerSecond;
        public bool IsAutonomous;
        public bool IsTerminal;
        public bool HasTimetableClock;
        public int TimetableStartSeconds;
        public double TimetableElapsedSeconds;
        public double DwellRemainingSeconds;
        public int NextStationIndex;
    }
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
            public int NextStationIndex;
            public double DwellRemainingSeconds;
            public bool HasTimetableClock;
            public int TimetableStartSeconds;
            public double TimetableElapsedSeconds;
            public bool IsTerminal;
        }

        private readonly BveRouteRuntimeProfile profile;
        private readonly IList<BveRouteBlockSectionInfo> blockSections;
        private readonly IList<BveStationStopInfo> stationStops;
        private readonly Dictionary<string, TrafficTrain> trains =
            new Dictionary<string, TrafficTrain>(StringComparer.OrdinalIgnoreCase);
        // Retain a small bounded backlog when a rendered frame exceeds the per-frame
        // simulation budget, rather than permanently dropping that elapsed time.
        private double pendingSimulationSeconds;

        public int TrafficTrainCount { get { return trains.Count; } }

        public BveRouteTrafficRuntime(BveRouteRuntimeProfile routeProfile)
        {
            profile = routeProfile ?? throw new ArgumentNullException(nameof(routeProfile));
            blockSections = profile.GetBlockSections();
            stationStops = profile.GetStationStops();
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
            train.NextStationIndex = FindNextStoppingStation(frontChainageMeters);
            return true;
        }

        /// <summary>
        /// Enables a one-day timetable clock for an autonomous traffic train.
        /// The supplied start time is seconds since midnight; scheduled station
        /// departures then hold an early train at the platform until that time.
        /// Call after SetTrainMotion. Existing trains remain unscheduled by default.
        /// </summary>
        public bool SetTrainTimetableStartTime(string trainId, int startSecondsSinceMidnight)
        {
            if (String.IsNullOrWhiteSpace(trainId) ||
                startSecondsSinceMidnight < 0 || startSecondsSinceMidnight >= 86400)
                return false;

            TrafficTrain train;
            if (!trains.TryGetValue(trainId.Trim(), out train) || train == null ||
                !train.HasAutonomousMotion)
                return false;

            train.HasTimetableClock = true;
            train.TimetableStartSeconds = startSecondsSinceMidnight;
            train.TimetableElapsedSeconds = 0.0;
            return true;
        }

        /// <summary>
        /// Advances autonomous traffic trains. They stop at parsed non-pass stations,
        /// dwell for at least the station-list stoppage duration, and can wait for a
        /// configured timetable departure. Timetable clocks are opt-in per train.
        /// </summary>
        public void Step(float deltaTime, double routeLengthMeters)
        {
            if (Single.IsNaN(deltaTime) || Single.IsInfinity(deltaTime) ||
                Double.IsNaN(routeLengthMeters) || Double.IsInfinity(routeLengthMeters) ||
                routeLengthMeters <= 0.0)
                return;

            if (deltaTime <= 0f) return;

            // Use bounded fixed substeps. Retain up to one second of backlog so a
            // single slow frame does not permanently discard the remaining time.
            // At most 250 ms is simulated per rendered frame to protect mobile CPUs.
            pendingSimulationSeconds = Math.Min(1.0,
                pendingSimulationSeconds + Math.Min(1.0, deltaTime));
            double simulationRemaining = Math.Min(0.25, pendingSimulationSeconds);
            pendingSimulationSeconds -= simulationRemaining;
            while (simulationRemaining > 1e-9)
            {
                double dt = Math.Min(0.05, simulationRemaining);
                foreach (TrafficTrain train in trains.Values)
                {
                if (train == null || !train.HasAutonomousMotion || train.IsTerminal) continue;
                if (train.HasTimetableClock)
                    train.TimetableElapsedSeconds += dt;
                if (train.DwellRemainingSeconds > 0.0)
                {
                    train.DwellRemainingSeconds = Math.Max(0.0, train.DwellRemainingSeconds - dt);
                    train.SpeedMetersPerSecond = 0.0;
                    continue;
                }

                BveStationStopInfo station = GetNextStoppingStation(train);
                double targetSpeed = train.MaximumSpeedMetersPerSecond;

                // Apply the route's active speed limit (BVE values are km/h,
                // while the traffic dynamics use metres per second).
                float currentLimitKmh = profile.GetSpeedLimitKmh(
                    train.FrontChainageMeters,
                    (float)(train.MaximumSpeedMetersPerSecond * 3.6));
                targetSpeed = Math.Min(targetSpeed, currentLimitKmh / 3.6);

                // Begin braking for a lower upcoming limit instead of waiting
                // until the train reaches the limit marker.
                double nextLimitDistance;
                float nextLimitKmh;
                if (profile.TryGetNextLowerSpeedLimit(
                    train.FrontChainageMeters, currentLimitKmh,
                    out nextLimitDistance, out nextLimitKmh))
                {
                    const double speedLimitBrakingMps2 = 1.0;
                    const double speedLimitSafetyDistanceMeters = 1.0;
                    double distanceToLimit = Math.Max(0.0,
                        nextLimitDistance - train.FrontChainageMeters -
                        speedLimitSafetyDistanceMeters);
                    double permittedApproachSpeed = Math.Sqrt(
                        Math.Pow(nextLimitKmh / 3.6, 2.0) +
                        2.0 * speedLimitBrakingMps2 * distanceToLimit);
                    targetSpeed = Math.Min(targetSpeed, permittedApproachSpeed);
                }

                // Keep autonomous and externally positioned traffic separated.
                // The leader's rear is the relevant boundary because its full length
                // occupies the route behind its front chainage.
                double leaderGap = FindGapToNearestTrainAhead(train);
                const double followingSafetyMarginMeters = 5.0;
                if (!Double.IsPositiveInfinity(leaderGap))
                {
                    const double followingDecelerationMps2 = 1.0;
                    double usableGap = Math.Max(0.0,
                        leaderGap - followingSafetyMarginMeters);
                    double followingSpeed = Math.Sqrt(
                        2.0 * followingDecelerationMps2 * usableGap);
                    targetSpeed = Math.Min(targetSpeed, followingSpeed);

                    // If a large frame step or a pre-existing high speed exceeds the
                    // braking model, the positional limit below remains the final
                    // guard against advancing into the leader's occupied interval.
                    if (leaderGap <= followingSafetyMarginMeters)
                        targetSpeed = 0.0;
                }

                if (station != null)
                {
                    double stationRemaining = station.DistanceMeters - train.FrontChainageMeters;
                    if (stationRemaining <= 0.0)
                    {
                        // A train may be registered just beyond a stop point. Do not
                        // teleport it backwards to the platform marker; hold its current
                        // chainage and complete the station dwell there.
                        train.SpeedMetersPerSecond = 0.0;
                        train.NextStationIndex++;
                        train.DwellRemainingSeconds = GetStationDwellSeconds(train, station);
                        train.IsTerminal = station.ParsedDepartureTime.Kind == BveStationTimeKind.Terminal;
                        continue;
                    }
                    const double stationBrakingMps2 = 1.0;
                    targetSpeed = Math.Min(targetSpeed,
                        Math.Sqrt(2.0 * stationBrakingMps2 * Math.Max(0.0, stationRemaining - 0.1)));
                }

                double oldSpeed = train.SpeedMetersPerSecond;
                if (oldSpeed < targetSpeed)
                    train.SpeedMetersPerSecond = Math.Min(targetSpeed,
                        oldSpeed + train.AccelerationMetersPerSecondSquared * dt);
                else if (oldSpeed > targetSpeed)
                    train.SpeedMetersPerSecond = Math.Max(targetSpeed, oldSpeed - 1.0 * dt);

                double averageSpeed = (oldSpeed + train.SpeedMetersPerSecond) * 0.5;
                double nextFrontChainage = train.FrontChainageMeters + averageSpeed * dt;
                if (!Double.IsPositiveInfinity(leaderGap))
                {
                    double maximumSafeFront = train.FrontChainageMeters +
                        Math.Max(0.0, leaderGap - followingSafetyMarginMeters);
                    nextFrontChainage = Math.Min(nextFrontChainage, maximumSafeFront);
                    if (nextFrontChainage <= train.FrontChainageMeters + 1e-9 &&
                        leaderGap <= followingSafetyMarginMeters)
                        train.SpeedMetersPerSecond = 0.0;
                }
                // Integrate to the exact station marker when this frame crosses it.
                // Without this clamp, the next frame's pre-step check would snap the
                // train backwards after a small discrete-time overshoot.
                if (station != null &&
                    nextFrontChainage >= station.DistanceMeters)
                {
                    train.FrontChainageMeters = station.DistanceMeters;
                    train.SpeedMetersPerSecond = 0.0;
                    train.NextStationIndex++;
                    train.DwellRemainingSeconds = GetStationDwellSeconds(train, station);
                    train.IsTerminal = station.ParsedDepartureTime.Kind == BveStationTimeKind.Terminal;
                    continue;
                }

                train.FrontChainageMeters = Math.Min(routeLengthMeters, nextFrontChainage);
                if (train.FrontChainageMeters >= routeLengthMeters)
                {
                    train.SpeedMetersPerSecond = 0.0;
                    train.IsTerminal = true;
                }
                }
                simulationRemaining -= dt;
            }
        }

        private static double GetStationDwellSeconds(TrafficTrain train,
            BveStationStopInfo station)
        {
            double dwellSeconds = station == null
                ? 0.0 : Math.Max(0.0, station.StoppageSeconds);
            if (train == null || station == null || !train.HasTimetableClock)
                return dwellSeconds;

            // Share the same validated midnight-aware clock conversion used by
            // the route timetable API. Non-clock entries leave the base dwell intact.
            int departureOffset;
            if (!station.ParsedDepartureTime.TryGetOffsetSeconds(
                train.TimetableStartSeconds, out departureOffset))
                return dwellSeconds;
            if (train.TimetableElapsedSeconds >= departureOffset)
                return dwellSeconds;

            double waitUntilDeparture = departureOffset - train.TimetableElapsedSeconds;
            return Math.Max(dwellSeconds, waitUntilDeparture);
        }

        private double FindGapToNearestTrainAhead(TrafficTrain follower)
        {
            double nearestGap = Double.PositiveInfinity;
            double followerRear = Math.Max(0.0,
                follower.FrontChainageMeters - follower.LengthMeters);
            foreach (TrafficTrain other in trains.Values)
            {
                if (other == null || Object.ReferenceEquals(other, follower))
                    continue;

                double otherRear = Math.Max(0.0,
                    other.FrontChainageMeters - other.LengthMeters);

                // Treat already-overlapping occupied intervals (including trains
                // with identical front positions) as a zero-gap obstruction. Looking
                // only at the other train's front would miss these cases entirely.
                bool intervalsOverlap =
                    other.FrontChainageMeters > followerRear &&
                    otherRear < follower.FrontChainageMeters;
                if (intervalsOverlap)
                    return 0.0;

                // A train entirely behind the follower is not its forward leader.
                if (otherRear < follower.FrontChainageMeters)
                    continue;

                double gap = otherRear - follower.FrontChainageMeters;
                if (gap < nearestGap) nearestGap = gap;
            }
            return nearestGap;
        }

        private int FindNextStoppingStation(double chainageMeters)
        {
            if (stationStops == null) return 0;
            for (int i = 0; i < stationStops.Count; i++)
            {
                BveStationStopInfo station = stationStops[i];
                if (station == null || station.DistanceMeters <= chainageMeters) continue;
                if (station.ParsedArrivalTime.Kind == BveStationTimeKind.Pass) continue;
                return i;
            }
            return stationStops.Count;
        }

        private BveStationStopInfo GetNextStoppingStation(TrafficTrain train)
        {
            if (stationStops == null) return null;
            while (train.NextStationIndex < stationStops.Count)
            {
                BveStationStopInfo station = stationStops[train.NextStationIndex];
                if (station == null || station.DistanceMeters < train.FrontChainageMeters - 0.75 ||
                    station.ParsedArrivalTime.Kind == BveStationTimeKind.Pass)
                {
                    train.NextStationIndex++;
                    continue;
                }
                return station;
            }
            return null;
        }


        /// <summary>
        /// Returns a stable, case-insensitively sorted snapshot of all registered trains.
        /// The returned records are copies and cannot mutate the live simulation.
        /// </summary>
        public IList<BveTrafficTrainState> GetTrainStates()
        {
            var snapshot = new List<BveTrafficTrainState>(trains.Count);
            foreach (KeyValuePair<string, TrafficTrain> pair in trains)
            {
                TrafficTrain train = pair.Value;
                if (train == null) continue;
                snapshot.Add(new BveTrafficTrainState
                {
                    TrainId = pair.Key,
                    FrontChainageMeters = train.FrontChainageMeters,
                    LengthMeters = train.LengthMeters,
                    SpeedMetersPerSecond = train.SpeedMetersPerSecond,
                    IsAutonomous = train.HasAutonomousMotion,
                    IsTerminal = train.IsTerminal,
                    HasTimetableClock = train.HasTimetableClock,
                    TimetableStartSeconds = train.TimetableStartSeconds,
                    TimetableElapsedSeconds = train.TimetableElapsedSeconds,
                    DwellRemainingSeconds = train.DwellRemainingSeconds,
                    NextStationIndex = train.NextStationIndex
                });
            }
            snapshot.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(
                a.TrainId, b.TrainId));
            return snapshot.AsReadOnly();
        }
        /// <summary>
        /// Reads the current runtime state of a registered traffic train.
        /// Values are returned in route metres and metres per second so HUD,
        /// diagnostics and later train-control systems can share one source of truth.
        /// </summary>
        public bool TryGetTrainState(string trainId, out double frontChainageMeters,
            out double trainLengthMeters, out double speedMetersPerSecond,
            out bool isAutonomous, out bool isTerminal)
        {
            frontChainageMeters = 0.0;
            trainLengthMeters = 0.0;
            speedMetersPerSecond = 0.0;
            isAutonomous = false;
            isTerminal = false;

            if (String.IsNullOrWhiteSpace(trainId)) return false;
            TrafficTrain train;
            if (!trains.TryGetValue(trainId.Trim(), out train) || train == null)
                return false;

            frontChainageMeters = train.FrontChainageMeters;
            trainLengthMeters = train.LengthMeters;
            speedMetersPerSecond = train.SpeedMetersPerSecond;
            isAutonomous = train.HasAutonomousMotion;
            isTerminal = train.IsTerminal;
            return true;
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
            // Section.Begin starts the block at its own chainage. Therefore
            // the section containing the signal is the first section ahead (index 0);
            // the following section is index 1. Subtracting one here collapsed both
            // blocks onto the same signal aspect and delayed restrictive indications.
            occupiedSectionsAhead = Math.Max(0,
                nearestOccupiedSection - signalSectionIndex);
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

        /// <summary>
        /// Resolves the displayed signal structure from current traffic occupancy.
        /// When no registered train occupies a section ahead, the route's clear-ahead
        /// signal index is used. SectionOffset remains metadata-only until its exact
        /// BVE placement semantics are verified against reference routes.
        /// </summary>
        public bool TryGetSignalStructureKeys(BveRouteSignalPlacementInfo placement,
            out int signalIndex, out string structureKey, out string glareStructureKey)
        {
            signalIndex = -1;
            structureKey = String.Empty;
            glareStructureKey = String.Empty;
            if (placement == null || placement.AspectDefinition == null)
                return false;

            BveRouteBlockSectionInfo section;
            if (!profile.TryGetCurrentBlockSection(placement.DistanceMeters, out section) ||
                section == null)
                return false;

            int occupiedSectionsAhead;
            if (TryGetOccupiedSectionsAhead(placement.DistanceMeters,
                out occupiedSectionsAhead))
            {
                signalIndex = section.GetSignalIndexForPrecedingTrain(
                    occupiedSectionsAhead);
            }
            else
            {
                signalIndex = section.GetClearSignalIndex();
            }

            return profile.TryGetSignalStructureKeys(placement, signalIndex,
                out structureKey, out glareStructureKey);
        }

    }
}
