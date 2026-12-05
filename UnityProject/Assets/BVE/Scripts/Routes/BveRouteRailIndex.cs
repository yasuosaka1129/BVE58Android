using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// One syntactically recognized Rail(index) expression.
/// This records the index token only; it does not claim to implement BVE rail
/// selection state or the meaning of any chained command.
/// </summary>
[Serializable]
public sealed class BveRouteRailIndexOccurrence
{
    public int RailIndex;
    public double TrackPosition;
    public int LineNumber;
    public string RawStatement;
    public string Suffix;
}

/// <summary>
/// An index and all source locations where it appeared.
/// </summary>
[Serializable]
public sealed class BveRouteRailIndexEntry
{
    public int RailIndex;
    public double FirstTrackPosition;
    public double LastTrackPosition;
    public int OccurrenceCount
    {
        get { return Occurrences != null ? Occurrences.Count : 0; }
    }
    public List<BveRouteRailIndexOccurrence> Occurrences =
        new List<BveRouteRailIndexOccurrence>();
}

/// <summary>
/// Conservative index of integer Rail(index) syntax in a route timeline.
/// Unknown forms are retained in the timeline and reported, never discarded.
/// </summary>
[Serializable]
public sealed class BveRouteRailIndex
{
    public string SourcePath;
    public List<BveRouteRailIndexEntry> Rails = new List<BveRouteRailIndexEntry>();
    public List<string> Diagnostics = new List<string>();

    public bool ContainsRail(int index)
    {
        for (int i = 0; i < Rails.Count; i++)
            if (Rails[i].RailIndex == index) return true;
        return false;
    }

    public BveRouteRailIndexEntry FindRail(int index)
    {
        for (int i = 0; i < Rails.Count; i++)
            if (Rails[i].RailIndex == index) return Rails[i];
        return null;
    }
}

public static class BveRouteRailIndexBuilder
{
    public static BveRouteRailIndex Build(BveRouteTimeline timeline)
    {
        var result = new BveRouteRailIndex
        {
            SourcePath = timeline != null ? timeline.SourcePath : string.Empty
        };

        if (timeline == null || timeline.Positions == null)
        {
            result.Diagnostics.Add("路線タイムラインがありません。");
            return result;
        }

        var entries = new Dictionary<int, BveRouteRailIndexEntry>();
        var orderedIndexes = new List<int>();

        for (int p = 0; p < timeline.Positions.Count; p++)
        {
            BveRoutePositionGroup group = timeline.Positions[p];
            if (group == null || group.Commands == null) continue;

            for (int c = 0; c < group.Commands.Count; c++)
            {
                BveRouteCommand command = group.Commands[c];
                if (command == null ||
                    !string.Equals(command.CommandName, "Rail",
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                int railIndex;
                if (!command.HasParentheses || command.Arguments == null ||
                    command.Arguments.Count != 1 ||
                    !int.TryParse(command.Arguments[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out railIndex) ||
                    railIndex < 0)
                {
                    result.Diagnostics.Add("Rail の番号を整数として認識できません（行 " +
                        command.LineNumber.ToString(CultureInfo.InvariantCulture) + "）。");
                    continue;
                }

                BveRouteRailIndexEntry entry;
                if (!entries.TryGetValue(railIndex, out entry))
                {
                    entry = new BveRouteRailIndexEntry { RailIndex = railIndex };
                    entries.Add(railIndex, entry);
                    orderedIndexes.Add(railIndex);
                }

                if (entry.Occurrences.Count == 0)
                    entry.FirstTrackPosition = command.TrackPosition;

                entry.LastTrackPosition = command.TrackPosition;
                entry.Occurrences.Add(new BveRouteRailIndexOccurrence
                {
                    RailIndex = railIndex,
                    TrackPosition = command.TrackPosition,
                    LineNumber = command.LineNumber,
                    RawStatement = command.RawStatement,
                    Suffix = command.CommandSuffix
                });
            }
        }

        orderedIndexes.Sort();
        for (int i = 0; i < orderedIndexes.Count; i++)
            result.Rails.Add(entries[orderedIndexes[i]]);

        if (result.Rails.Count == 0)
            result.Diagnostics.Add("整数形式の Rail(index) は見つかりませんでした。");

        return result;
    }
}
