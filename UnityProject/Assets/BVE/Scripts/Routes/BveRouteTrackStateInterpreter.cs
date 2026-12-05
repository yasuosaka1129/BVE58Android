using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Result of interpreting the geometry-related subset of a route timeline.
/// Only Rail(index), Curve(radius), and Gradient(per-mille) are interpreted.
/// Other commands are retained as diagnostics and are not executed.
/// </summary>
[Serializable]
public sealed class BveRouteTrackStateResult
{
    public string SourcePath;
    public Dictionary<int, List<BveRailState>> RailStates =
        new Dictionary<int, List<BveRailState>>();
    public List<string> Diagnostics = new List<string>();
}

/// <summary>
/// Converts a syntax-only route timeline into independent, piecewise-constant
/// state streams for each selected rail. This is a deliberately limited
/// interpreter, not a complete implementation of BVE route semantics.
/// </summary>
public static class BveRouteTrackStateInterpreter
{
    public static BveRouteTrackStateResult Interpret(BveRouteTimeline timeline)
    {
        var result = new BveRouteTrackStateResult
        {
            SourcePath = timeline != null ? timeline.SourcePath : string.Empty
        };

        if (timeline == null || timeline.Positions == null)
        {
            result.Diagnostics.Add("路線タイムラインがありません。");
            return result;
        }

        int selectedRail = 0;
        var activeStates = new Dictionary<int, BveRailState>();
        bool railWasExplicitlySelected = false;

        for (int p = 0; p < timeline.Positions.Count; p++)
        {
            BveRoutePositionGroup group = timeline.Positions[p];
            if (group == null || group.Commands == null) continue;

            for (int c = 0; c < group.Commands.Count; c++)
            {
                BveRouteCommand command = group.Commands[c];
                if (command == null) continue;

                string name = command.CommandName ?? string.Empty;
                if (string.Equals(name, "Rail", StringComparison.OrdinalIgnoreCase))
                {
                    int rail;
                    if (!TryReadSingleInt(command, out rail) || rail < 0)
                    {
                        AddDiagnostic(result, command, "Rail の番号が不正です。");
                        continue;
                    }

                    selectedRail = rail;
                    railWasExplicitlySelected = true;
                    BveRailState selectedState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    AppendState(result, selectedRail, command.TrackPosition, selectedState);
                    continue;
                }

                if (string.Equals(name, "Curve", StringComparison.OrdinalIgnoreCase))
                {
                    double radius;
                    if (command.Arguments == null || command.Arguments.Count < 1 ||
                        command.Arguments.Count > 2 ||
                        !TryParseFinite(command.Arguments[0], out radius))
                    {
                        AddDiagnostic(result, command,
                            "Curve は Curve(radius[, cant]) の数値形式のみ対応します。");
                        continue;
                    }

                    BveRailState curveState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    curveState.CurveRadius = radius;
                    AppendState(result, selectedRail, command.TrackPosition, curveState);
                    if (command.Arguments.Count == 2)
                        AddDiagnostic(result, command,
                            "Curve のカント引数はまだ geometry に反映していません。");
                    continue;
                }

                if (string.Equals(name, "Gradient", StringComparison.OrdinalIgnoreCase))
                {
                    double perMille;
                    if (!TryReadSingleDouble(command, out perMille))
                    {
                        AddDiagnostic(result, command,
                            "Gradient は Gradient(per-mille) の数値形式のみ対応します。");
                        continue;
                    }

                    double gradient = perMille / 1000.0;
                    if (!IsFinite(gradient))
                    {
                        AddDiagnostic(result, command, "Gradient の値が範囲外です。");
                        continue;
                    }

                    BveRailState gradientState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    gradientState.Gradient = gradient;
                    AppendState(result, selectedRail, command.TrackPosition, gradientState);
                    continue;
                }

                if (string.Equals(name, "RailStart", StringComparison.OrdinalIgnoreCase))
                {
                    AddDiagnostic(result, command,
                        "RailStart は開始位置・接続 semantics が未実装のため保留しました。");
                }
            }
        }

        if (!railWasExplicitlySelected && result.RailStates.Count == 0)
            result.Diagnostics.Add("Rail/Curve/Gradient の有効な geometry 指定がありません。");

        return result;
    }

    private static BveRailState GetOrCreateActiveState(
        Dictionary<int, BveRailState> activeStates,
        int railIndex,
        double position)
    {
        BveRailState state;
        if (!activeStates.TryGetValue(railIndex, out state))
        {
            state = new BveRailState
            {
                TrackPosition = position,
                CurveRadius = 0.0,
                Gradient = 0.0
            };
            activeStates.Add(railIndex, state);
        }
        return state;
    }

    private static void AppendState(
        BveRouteTrackStateResult result,
        int railIndex,
        double position,
        BveRailState activeState)
    {
        List<BveRailState> states;
        if (!result.RailStates.TryGetValue(railIndex, out states))
        {
            states = new List<BveRailState>();
            result.RailStates.Add(railIndex, states);
        }

        var snapshot = new BveRailState
        {
            TrackPosition = position,
            LateralOffset = activeState.LateralOffset,
            VerticalOffset = activeState.VerticalOffset,
            CurveRadius = activeState.CurveRadius,
            Gradient = activeState.Gradient
        };

        // Several commands can change the same rail at the same distance.
        // Replace the snapshot so the last command at that position wins.
        if (states.Count > 0 &&
            Math.Abs(states[states.Count - 1].TrackPosition - position) < 1e-9)
            states[states.Count - 1] = snapshot;
        else if (states.Count == 0 || position > states[states.Count - 1].TrackPosition)
            states.Add(snapshot);
        else
            result.Diagnostics.Add("距離順でない geometry state をスキップしました。");
    }

    private static bool TryReadSingleInt(BveRouteCommand command, out int value)
    {
        value = 0;
        return command.HasParentheses && command.Arguments != null &&
            command.Arguments.Count == 1 &&
            int.TryParse(command.Arguments[0], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
    }

    private static bool TryReadSingleDouble(BveRouteCommand command, out double value)
    {
        value = 0.0;
        return command.HasParentheses && command.Arguments != null &&
            command.Arguments.Count == 1 &&
            TryParseFinite(command.Arguments[0], out value);
    }

    private static bool TryParseFinite(string text, out double value)
    {
        return double.TryParse(text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out value) && IsFinite(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static void AddDiagnostic(
        BveRouteTrackStateResult result,
        BveRouteCommand command,
        string message)
    {
        result.Diagnostics.Add("行 " +
            command.LineNumber.ToString(CultureInfo.InvariantCulture) + ": " + message);
    }
}
