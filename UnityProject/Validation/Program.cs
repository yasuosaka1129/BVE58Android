using System;
using System.Collections.Generic;

internal static class Program
{
    private static int Main()
    {
        try
        {
            TestCommandChainAndArguments();
            TestRouteParseAndTimeline();
            TestScenarioReferenceSafety();
            Console.WriteLine("Unity C# source validation passed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void TestCommandChainAndArguments()
    {
        List<string> segments;
        string diagnostic;
        Assert(BveRouteCommandChainTokenizer.TrySplit(
            ".Rail(0).RailStart()", out segments, out diagnostic),
            "valid command chain was rejected");
        Assert(segments.Count == 2, "command chain was not split into two commands");

        BveRouteCommandArguments parsed = BveRouteCommandTokenizer.Tokenize(
            ".Structure.Load(0, \"a,b\"\"c\")");
        Assert(string.IsNullOrEmpty(parsed.Diagnostic), "quoted argument parse failed");
        Assert(parsed.Values.Count == 2, "quoted comma split an argument");
        Assert(parsed.Values[1] == "a,b\"c", "doubled quote was not decoded");

        parsed = BveRouteCommandTokenizer.Tokenize(".Rail(0)unexpected");
        Assert(!string.IsNullOrEmpty(parsed.Diagnostic), "trailing command text was accepted");
    }

    private static void TestRouteParseAndTimeline()
    {
        BveRouteDocument document = BveRouteTextParser.Parse(
            "test.map",
            "BveTs Map 2.02:utf-8\n0; .Rail(0).RailStart()\n100; .Rail(1)\n");
        Assert(document.Commands.Count == 3, "route parser lost a command");

        BveRouteTimeline timeline = BveRouteTimelineBuilder.Build(document);
        Assert(timeline.Positions.Count == 2, "timeline did not group track positions");
        Assert(timeline.CommandCount == 3, "timeline command count is incorrect");
        Assert(timeline.Positions[0].Commands[0].CommandName == "Rail",
            "same-position command order changed");
    }

    private static void TestScenarioReferenceSafety()
    {
        BveScenarioInfo scenario = BveScenarioParser.Parse(
            "scenario.txt",
            "BveTs Scenario\nTitle = Test\nRoute = route.map * invalid\n");
        Assert(scenario.Routes.Count == 0, "invalid weighted reference was retained");

        var references = new List<BveScenarioReference>
        {
            new BveScenarioReference { Path = "route.map", Weight = 1f }
        };
        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "route.map"
        };
        List<BveResolvedReference> resolved = BveScenarioReferenceResolver.Resolve(
            "../outside/scenario.txt", references, available);
        Assert(resolved.Count == 1 && !resolved[0].Exists &&
            !string.IsNullOrEmpty(resolved[0].Diagnostic),
            "invalid scenario path was treated as the Scenarios root");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
