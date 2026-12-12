using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>One Background.Change command at an absolute route distance.</summary>
[Serializable]
public sealed class BveBackgroundChange
{
    public string StructureKey;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
    public int SourceOrder;
}

[Serializable]
public sealed class BveBackgroundChangeCatalog
{
    public readonly List<BveBackgroundChange> Changes =
        new List<BveBackgroundChange>();
    public readonly List<string> Diagnostics = new List<string>();
}

/// <summary>Parses BVE 5.8 Background.Change(structureKey) map commands.</summary>
public static class BveBackgroundChangeParser
{
    public static BveBackgroundChangeCatalog ParseDocument(BveRouteDocument document)
    {
        var result = new BveBackgroundChangeCatalog();
        if (document == null || document.Commands == null)
        {
            result.Diagnostics.Add("Background.Change を解析する路線ドキュメントがありません。");
            return result;
        }

        for (int i = 0; i < document.Commands.Count; i++)
        {
            BveRouteCommand command = document.Commands[i];
            if (command == null || !string.Equals(
                command.CommandName, "Background.Change",
                StringComparison.OrdinalIgnoreCase))
                continue;

            if (!command.HasParentheses || command.Arguments == null ||
                command.Arguments.Count != 1)
            {
                result.Diagnostics.Add(Source(command) +
                    " Background.Change は structureKey を1個指定してください。");
                continue;
            }

            string key = ReadKey(command.Arguments[0]);
            if (key.Length == 0 || key.Length > 256)
            {
                result.Diagnostics.Add(Source(command) +
                    " Background.Change の structureKey が空、または長すぎます。");
                continue;
            }
            if (double.IsNaN(command.TrackPosition) ||
                double.IsInfinity(command.TrackPosition) ||
                command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) +
                    " Background.Change の距離程が不正です。");
                continue;
            }

            result.Changes.Add(new BveBackgroundChange
            {
                StructureKey = key,
                TrackPosition = command.TrackPosition,
                SourcePath = command.SourcePath ?? document.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber,
                SourceOrder = i
            });
        }

        return result;
    }

    private static string ReadKey(string value)
    {
        string key = value == null ? string.Empty : value.Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\''))
            )
            key = key.Substring(1, key.Length - 2);
        return key.Trim();
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" +
            command.TrackPosition.ToString("0.###", CultureInfo.InvariantCulture) +
            "m]";
    }
}
