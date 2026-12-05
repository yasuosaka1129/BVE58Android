using System;
using System.Collections.Generic;

/// <summary>
/// A group of route statements that share one track position.
/// Commands remain in their original source order.
/// </summary>
[Serializable]
public sealed class BveRoutePositionGroup
{
    public double TrackPosition;
    public List<BveRouteCommand> Commands = new List<BveRouteCommand>();
}

/// <summary>
/// Position-ordered, syntax-only view of a parsed route.
/// This model deliberately does not infer Rail, RailStart, geometry, or
/// rendering semantics; it preserves every command for later interpreters.
/// </summary>
[Serializable]
public sealed class BveRouteTimeline
{
    public string SourcePath;
    public List<BveRoutePositionGroup> Positions = new List<BveRoutePositionGroup>();
    public List<string> Diagnostics = new List<string>();

    public int CommandCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Positions.Count; i++)
                count += Positions[i].Commands.Count;
            return count;
        }
    }
}

/// <summary>
/// Builds a stable distance index from BveRouteTextParser output.
/// Multiple commands at the same distance are kept together and retain
/// their input order, which is required before multi-rail interpretation.
/// </summary>
public static class BveRouteTimelineBuilder
{
    public static BveRouteTimeline Build(BveRouteDocument document)
    {
        var timeline = new BveRouteTimeline
        {
            SourcePath = document != null ? document.SourcePath : string.Empty
        };

        if (document == null)
        {
            timeline.Diagnostics.Add("路線ドキュメントが null です。");
            return timeline;
        }

        if (document.Commands == null || document.Commands.Count == 0)
        {
            timeline.Diagnostics.Add("タイムライン化できる路線コマンドがありません。");
            return timeline;
        }

        var groupsByPosition = new Dictionary<double, BveRoutePositionGroup>();
        var positions = new List<double>();

        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null)
            {
                timeline.Diagnostics.Add("null の路線コマンドをスキップしました（項目 " +
                    i.ToString() + "）。");
                continue;
            }

            double position = command.TrackPosition;
            if (double.IsNaN(position) || double.IsInfinity(position) || position < 0.0)
            {
                timeline.Diagnostics.Add("不正な距離のコマンドをスキップしました（行 " +
                    command.LineNumber.ToString() + "）。");
                continue;
            }

            BveRoutePositionGroup group;
            if (!groupsByPosition.TryGetValue(position, out group))
            {
                group = new BveRoutePositionGroup { TrackPosition = position };
                groupsByPosition.Add(position, group);
                positions.Add(position);
            }

            group.Commands.Add(command);
        }

        positions.Sort();
        for (int i = 0; i < positions.Count; i++)
            timeline.Positions.Add(groupsByPosition[positions[i]]);

        if (timeline.CommandCount == 0)
            timeline.Diagnostics.Add("有効な路線コマンドがありません。");

        return timeline;
    }

    public static bool TryGetPosition(
        BveRouteTimeline timeline,
        int positionIndex,
        out BveRoutePositionGroup group)
    {
        group = null;
        if (timeline == null || timeline.Positions == null ||
            positionIndex < 0 || positionIndex >= timeline.Positions.Count)
            return false;

        group = timeline.Positions[positionIndex];
        return group != null;
    }
}
