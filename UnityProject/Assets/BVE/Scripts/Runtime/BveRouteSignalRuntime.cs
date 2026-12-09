using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>
/// Calculated state for one BVE block section at the current train position.
/// AspectIndex addresses the single Signal Aspects List loaded for this route.
/// </summary>
[Serializable]
public sealed class BveRouteSignalState
{
    public int SectionIndex;
    public double StartTrackPosition;
    public int OccupiedBlocksAhead;
    public int AspectIndex;
    public string AspectKey;
    public double? SpeedLimitKph;
}

/// <summary>
/// Interprets Section.Begin and Section.SetSpeedLimit for a single train.
/// This is a route-level occupancy approximation: the train is represented by
/// its reference track position, not the full consist length or multiple trains.
/// </summary>
public sealed class BveRouteSignalRuntime
{
    private sealed class SectionDefinition
    {
        public int Index;
        public double StartPosition;
        public List<int> AspectIndexes = new List<int>();
        public List<double?> SpeedLimits = new List<double?>();
    }

    private readonly List<SectionDefinition> sections =
        new List<SectionDefinition>();
    private readonly BveSignalAspectListDocument aspectList;
    private readonly List<string> diagnostics = new List<string>();
    private readonly List<BveRouteSignalState> states =
        new List<BveRouteSignalState>();
    private readonly ReadOnlyCollection<BveRouteSignalState> readOnlyStates;
    private readonly ReadOnlyCollection<string> readOnlyDiagnostics;
    private bool topologyValid = true;
    private bool hasCachedOccupancy;
    private int cachedFirstOccupiedSection = int.MinValue;
    private int cachedLastOccupiedSection = int.MinValue;

    public IList<BveRouteSignalState> States { get { return readOnlyStates; } }
    public IList<string> Diagnostics { get { return readOnlyDiagnostics; } }
    public int SectionCount { get { return sections.Count; } }
    /// <summary>Increments only when the calculated signal state set changes.</summary>
    public int StateRevision { get; private set; }

    public BveRouteSignalRuntime(
        BveRouteSafetyEventCatalog events,
        BveSignalAspectLoadResult signalAspects)
    {
        readOnlyStates = states.AsReadOnly();
        readOnlyDiagnostics = diagnostics.AsReadOnly();
        if (signalAspects == null || signalAspects.Lists == null ||
            signalAspects.Lists.Count != 1 || signalAspects.Lists[0] == null)
        {
            diagnostics.Add("閉そく区間の現示計算には Signal.Load が1つ必要です。");
            return;
        }

        aspectList = signalAspects.Lists[0];
        if (aspectList.Aspects == null || aspectList.Aspects.Count == 0)
        {
            diagnostics.Add("信号現示リストに現示がありません。");
            return;
        }
        if (events == null || events.Events == null)
        {
            diagnostics.Add("Section.Begin を含む路線イベントがありません。");
            return;
        }

        SectionDefinition current = null;
        for (int i = 0; i < events.Events.Count; i++)
        {
            BveRouteSafetyEvent routeEvent = events.Events[i];
            if (routeEvent == null) continue;

            if (routeEvent.CommandName == "Section.Begin" ||
                routeEvent.CommandName == "Section.BeginNew")
            {
                if (routeEvent.SignalAspectIndexes == null ||
                    routeEvent.SignalAspectIndexes.Count == 0)
                {
                    diagnostics.Add(Source(routeEvent) +
                        " Section.Begin に信号現示インデックスがありません。");
                    current = null;
                    continue;
                }

                if (!IsFinite(routeEvent.TrackPosition) || routeEvent.TrackPosition < 0.0)
                {
                    topologyValid = false;
                    diagnostics.Add(Source(routeEvent) +
                        " Section.Begin の距離が不正です。閉そく現示を無効にします。");
                    current = null;
                    continue;
                }

                current = new SectionDefinition
                {
                    Index = sections.Count,
                    StartPosition = routeEvent.TrackPosition,
                    AspectIndexes = new List<int>(routeEvent.SignalAspectIndexes)
                };
                for (int speedIndex = 0;
                    speedIndex < aspectList.Aspects.Count; speedIndex++)
                    current.SpeedLimits.Add(null);
                sections.Add(current);

                for (int aspectIndex = 0;
                    aspectIndex < current.AspectIndexes.Count; aspectIndex++)
                {
                    int value = current.AspectIndexes[aspectIndex];
                    if (value < 0 || value >= aspectList.Aspects.Count)
                        diagnostics.Add(Source(routeEvent) +
                            " Section.Begin の現示インデックスが範囲外です: " + value);
                }
            }
            else if (routeEvent.CommandName == "Section.SetSpeedLimit" ||
                routeEvent.CommandName == "Signal.SpeedLimit")
            {
                if (current == null)
                {
                    diagnostics.Add(Source(routeEvent) +
                        " Section.SetSpeedLimit の前に Section.Begin がありません。");
                    continue;
                }
                if (routeEvent.SignalSpeedLimitsKph == null ||
                    routeEvent.SignalSpeedLimitsKph.Count != aspectList.Aspects.Count)
                {
                    diagnostics.Add(Source(routeEvent) +
                        " Section.SetSpeedLimit の値の数が現示リストと一致しません。");
                    continue;
                }
                current.SpeedLimits = new List<double?>(
                    routeEvent.SignalSpeedLimitsKph);
            }
        }

        for (int i = 0; i < sections.Count; i++)
        {
            if (i > 0 && sections[i].StartPosition <
                sections[i - 1].StartPosition)
            {
                topologyValid = false;
                diagnostics.Add("Section.Begin の距離が昇順ではありません。閉そく現示を無効にします。");
            }
            if (i > 0 && Math.Abs(sections[i].StartPosition -
                sections[i - 1].StartPosition) < 1e-7)
            {
                topologyValid = false;
                diagnostics.Add("同じ距離に複数の Section.Begin があります。閉そく現示を無効にします。");
            }
        }
    }

    /// <summary>
    /// Recalculates all signal states for the train's reference position.
    /// The train occupies one block at a time; consist-length occupancy is a
    /// later extension. Returns the number of signal states produced.
    /// </summary>
    public int Update(double trainTrackPosition)
    {
        return Update(trainTrackPosition, trainTrackPosition);
    }

    /// <summary>
    /// Recalculates signal states using the full occupied interval of the
    /// consist. Blocks intersected by any part of the train are considered
    /// occupied; a signal selects the aspect for the nearest occupied block
    /// at or ahead of its associated section.
    /// </summary>
    public int Update(double trainFrontTrackPosition, double trainRearTrackPosition)
    {
        if (!topologyValid || sections.Count == 0 ||
            double.IsNaN(trainFrontTrackPosition) ||
            double.IsInfinity(trainFrontTrackPosition) ||
            double.IsNaN(trainRearTrackPosition) ||
            double.IsInfinity(trainRearTrackPosition))
        {
            if (states.Count > 0)
            {
                states.Clear();
                StateRevision++;
            }
            hasCachedOccupancy = false;
            return 0;
        }

        double low = Math.Min(trainFrontTrackPosition, trainRearTrackPosition);
        double high = Math.Max(trainFrontTrackPosition, trainRearTrackPosition);
        const double tolerance = 1e-7;
        bool isPointTrain = high - low <= tolerance;
        int firstOccupiedSection;
        int lastOccupiedSection;

        if (isPointTrain)
        {
            // A point train occupies exactly one half-open block. Binary
            // search avoids scanning every block on every simulation frame.
            firstOccupiedSection = UpperBoundSectionStart(low + tolerance) - 1;
            if (firstOccupiedSection < 0 ||
                low < sections[firstOccupiedSection].StartPosition - tolerance ||
                (firstOccupiedSection + 1 < sections.Count &&
                 low >= sections[firstOccupiedSection + 1].StartPosition - tolerance))
            {
                firstOccupiedSection = -1;
                lastOccupiedSection = -1;
            }
            else
            {
                lastOccupiedSection = firstOccupiedSection;
            }
        }
        else
        {
            // A consist occupies a contiguous interval of blocks. Find its
            // first and last occupied blocks with two binary searches rather
            // than allocating/scanning temporary arrays every frame.
            firstOccupiedSection = UpperBoundSectionStart(low + tolerance) - 1;
            if (firstOccupiedSection < 0)
                firstOccupiedSection = 0;
            lastOccupiedSection = LowerBoundSectionStart(high - tolerance) - 1;
            if (lastOccupiedSection < 0 ||
                high <= sections[0].StartPosition + tolerance ||
                firstOccupiedSection >= sections.Count ||
                firstOccupiedSection > lastOccupiedSection)
            {
                firstOccupiedSection = -1;
                lastOccupiedSection = -1;
            }
        }

        if (hasCachedOccupancy &&
            firstOccupiedSection == cachedFirstOccupiedSection &&
            lastOccupiedSection == cachedLastOccupiedSection)
            return states.Count;

        states.Clear();
        cachedFirstOccupiedSection = firstOccupiedSection;
        cachedLastOccupiedSection = lastOccupiedSection;
        hasCachedOccupancy = true;

        int nearestOccupiedSection;
        for (int i = 0; i < sections.Count; i++)
        {
            SectionDefinition section = sections[i];
            nearestOccupiedSection = i <= lastOccupiedSection
                ? Math.Max(i, firstOccupiedSection) : -1;
            int blockOffset = nearestOccupiedSection >= i
                ? nearestOccupiedSection - i : -1;
            int occupiedAhead = Math.Max(0, blockOffset);
            int slot = blockOffset < 0
                ? section.AspectIndexes.Count - 1
                : Math.Min(blockOffset, section.AspectIndexes.Count - 1);
            int aspectIndex = section.AspectIndexes[slot];
            if (aspectIndex < 0 || aspectIndex >= aspectList.Aspects.Count)
                continue;

            double? speedLimit = aspectIndex < section.SpeedLimits.Count
                ? section.SpeedLimits[aspectIndex] : (double?)null;
            states.Add(new BveRouteSignalState
            {
                SectionIndex = section.Index,
                StartTrackPosition = section.StartPosition,
                OccupiedBlocksAhead = occupiedAhead,
                AspectIndex = aspectIndex,
                AspectKey = aspectList.Aspects[aspectIndex].Key,
                SpeedLimitKph = speedLimit
            });
        }
        StateRevision++;
        return states.Count;
    }

    /// <summary>
    /// Resolves Signal.Put's section argument, which is relative to the block
    /// containing the placement's route distance, into an absolute block index.
    /// </summary>
    public bool TryResolveSectionIndex(
        double placementTrackPosition,
        int relativeSectionIndex,
        out int absoluteSectionIndex)
    {
        absoluteSectionIndex = -1;
        if (!topologyValid || sections.Count == 0 || double.IsNaN(placementTrackPosition) ||
            double.IsInfinity(placementTrackPosition))
            return false;

        int baseSection =
            UpperBoundSectionStart(placementTrackPosition + 1e-7) - 1;
        if (baseSection < 0) return false;

        long resolved = (long)baseSection + relativeSectionIndex;
        if (resolved < 0 || resolved >= sections.Count)
            return false;
        absoluteSectionIndex = (int)resolved;
        return true;
    }

    public bool TryGetSectionState(
        int sectionIndex, out BveRouteSignalState state)
    {
        // States are emitted in section order. Binary search keeps repeated
        // signal-head lookups logarithmic on routes with thousands of blocks.
        int low = 0;
        int high = states.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            BveRouteSignalState candidate = states[middle];
            if (candidate.SectionIndex == sectionIndex)
            {
                state = candidate;
                return true;
            }
            if (candidate.SectionIndex < sectionIndex)
                low = middle + 1;
            else
                high = middle - 1;
        }
        state = null;
        return false;
    }

    private int LowerBoundSectionStart(double value)
    {
        int low = 0;
        int high = sections.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (sections[middle].StartPosition < value)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private int UpperBoundSectionStart(double value)
    {
        int low = 0;
        int high = sections.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (sections[middle].StartPosition <= value)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static string Source(BveRouteSafetyEvent routeEvent)
    {
        return "[" + (routeEvent.SourcePath ?? string.Empty) + ":" +
            routeEvent.LineNumber + " @" + routeEvent.TrackPosition + "m]";
    }
}
