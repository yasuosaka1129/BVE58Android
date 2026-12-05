using System;

/// <summary>
/// Result of reading and tokenizing the route selected by a launch plan.
/// A successful result means text statements were extracted, not that the
/// route is fully supported or renderable.
/// </summary>
public sealed class BveRouteLoadResult
{
    public BveRouteDocument Document;
    public BveRouteTimeline Timeline;
    public BveRouteRailIndex RailIndex;
    public string Error;

    public bool Success
    {
        get { return Document != null && string.IsNullOrEmpty(Error); }
    }
}

/// <summary>
/// Connects the scenario launch plan to the route text parser through the
/// platform-neutral Scenarios tree interface. No Unity APIs are required.
/// </summary>
public static class BveRouteLoader
{
    public static BveRouteLoadResult Load(BveScenarioLaunchPlan plan, IBveScenarioTree tree)
    {
        var result = new BveRouteLoadResult();

        if (plan == null || string.IsNullOrWhiteSpace(plan.RoutePath))
        {
            result.Error = "読み込む Route が指定されていません。";
            return result;
        }

        if (tree == null)
        {
            result.Error = "Scenarios フォルダーへの読み込み元がありません。";
            return result;
        }

        try
        {
            byte[] bytes = tree.ReadAllBytes(plan.RoutePath);
            if (bytes == null)
            {
                result.Error = "Route ファイルの読み込み結果が null です。";
                return result;
            }

            result.Document = BveRouteTextParser.ParseBytes(plan.RoutePath, bytes);
            result.Timeline = BveRouteTimelineBuilder.Build(result.Document);
            result.RailIndex = BveRouteRailIndexBuilder.Build(result.Timeline);
            if (result.Document.Diagnostics.Count > 0 &&
                result.Document.Commands.Count == 0)
            {
                result.Error = "Route のコマンドを解析できませんでした。";
            }
        }
        catch (Exception ex)
        {
            result.Error = "Route ファイルを読み込めません: " + ex.Message;
        }

        return result;
    }
}
