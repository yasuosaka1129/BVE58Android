using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// A parsed Train[key].Stop event. These values are retained for the
/// separate other-train runtime; they are not geometry commands.
/// </summary>
[Serializable]
public sealed class BveRouteTrainStopEvent
{
    public string TrainKey;
    public double TrackPosition;
    public double DecelerationKmPerHourPerSecond;
    public double StopTimeSeconds;
    public double AccelerationKmPerHourPerSecond;
    public double SpeedKmPerHour;
    public string SourcePath;
    public int LineNumber;
}

/// <summary>
/// Result of interpreting the currently supported geometry-related subset
/// of a route timeline: player-rail curve/gradient state and named-track
/// position, interpolation, gauge and cant state. Unsupported commands are
/// retained as diagnostics and are not executed.
/// </summary>
[Serializable]
public sealed class BveRouteTrackStateResult
{
    public string SourcePath;
    public Dictionary<int, List<BveRailState>> RailStates =
        new Dictionary<int, List<BveRailState>>();
    public Dictionary<string, int> TrackKeyToRailIndex =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    public List<string> Diagnostics = new List<string>();
    public List<BveRouteTrainStopEvent> TrainStopEvents =
        new List<BveRouteTrainStopEvent>();
    public int SuppressedDiagnosticCount;
}

/// <summary>
/// Converts a syntax-only route timeline into independent state streams
/// for the player rail and supported named tracks. Position and cant transitions
/// are retained for geometry sampling. This is not a complete implementation
/// of BVE route semantics.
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
        var unsupportedCommandCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var activeStates = new Dictionary<int, BveRailState>();
        var namedTrackIndexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // Explicit Track[key] position commands already accepted, keyed by
        // rail index then route distance, as an axis mask (1 = X, 2 = Y).
        // BVE keeps the first position specification at a given distance,
        // but that rule applies per axis and only to genuine position
        // commands: a curve/gradient snapshot copied at the same distance
        // (which inherits HasTrackPosition from the active state) must not
        // cause the authored Position at that distance to be discarded.
        // The previous check did exactly that and dropped 299 authored
        // positions on each Hankyu map, pulling buildings onto the track.
        var acceptedPositionAxes =
            new Dictionary<int, Dictionary<double, int>>();
        // First authored offset per rail/axis, for holding the first value
        // constant back to distance zero (see the backfill after the loop).
        var firstAuthoredOffset = new Dictionary<int, double[]>();
        var firstAuthoredDistance = new Dictionary<int, double[]>();
        // Reserve every explicit legacy Rail(index) before assigning internal
        // indexes to Track[key] streams, regardless of command order.
        int maximumExplicitRailIndex = 0;
        for (int positionIndex = 0; positionIndex < timeline.Positions.Count; positionIndex++)
        {
            BveRoutePositionGroup positionGroup = timeline.Positions[positionIndex];
            if (positionGroup == null || positionGroup.Commands == null)
                continue;
            for (int commandIndex = 0; commandIndex < positionGroup.Commands.Count; commandIndex++)
            {
                BveRouteCommand candidate = positionGroup.Commands[commandIndex];
                int explicitRail;
                if (candidate != null &&
                    string.Equals(candidate.CommandName, "Rail",
                        StringComparison.OrdinalIgnoreCase) &&
                    TryReadSingleInt(candidate, out explicitRail) &&
                    explicitRail >= 0)
                    maximumExplicitRailIndex = Math.Max(
                        maximumExplicitRailIndex, explicitRail);
            }
        }
        if (maximumExplicitRailIndex == int.MaxValue)
        {
            result.Diagnostics.Add("Rail 番号が大きすぎるため Track[key] の内部番号を割り当てられません。");
            return result;
        }
        int nextNamedTrackIndex = maximumExplicitRailIndex + 1;
        bool railWasExplicitlySelected = false;
        int curveInterpolationFunction = 0;

        for (int p = 0; p < timeline.Positions.Count; p++)
        {
            BveRoutePositionGroup group = timeline.Positions[p];
            if (group == null || group.Commands == null) continue;

            for (int c = 0; c < group.Commands.Count; c++)
            {
                BveRouteCommand command = group.Commands[c];
                if (command == null) continue;

                string name = command.CommandName ?? string.Empty;

                string trackKey;
                string trackCommand;
                if (TryParseNamedTrackCommand(name, out trackKey, out trackCommand))
                {
                    int namedRailIndex;
                    if (!namedTrackIndexes.TryGetValue(trackKey, out namedRailIndex))
                    {
                        namedRailIndex = nextNamedTrackIndex++;
                        namedTrackIndexes.Add(trackKey, namedRailIndex);
                    }

                    EnsureNamedTrackInitialized(
                        result, activeStates, namedRailIndex, command.TrackPosition);
                    BveRailState namedState = GetOrCreateActiveState(
                        activeStates, namedRailIndex, command.TrackPosition);
                    BveRailState playerState = GetOrCreateActiveState(
                        activeStates, 0, command.TrackPosition);
                    namedState.CurveRadius = playerState.CurveRadius;
                    namedState.Gradient = playerState.Gradient;
                    namedState.CurveTransitionToNext = playerState.CurveTransitionToNext;
                    namedState.GradientTransitionToNext = playerState.GradientTransitionToNext;
                    // Cant and the curve interpolation function are NOT
                    // copied from the player rail: another track's cant
                    // comes only from its own Track[key].Cant timeline
                    // (default 0). Propagating the player's cant into
                    // other tracks (Curve / Curve.End below) overwrote
                    // authored cant on 361k sampled points in the
                    // 40-route scan.

                    if (string.Equals(trackCommand, "SetFunction",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        int function;
                        if (!TryReadSingleInt(command, out function) ||
                            (function != 0 && function != 1))
                        {
                            AddDiagnostic(result, command,
                                "Track[key].SetFunction は 0（半正弦波）または 1（線形）が必要です。");
                            continue;
                        }
                        MarkLastStateForTrackPositionInterpolation(
                            result, namedRailIndex, command.TrackPosition);
                        namedState.TrackPositionInterpolationFunction = function;
                        AppendState(result, namedRailIndex, command.TrackPosition, namedState);
                    }
                    else if (string.Equals(trackCommand, "Cant.SetFunction",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        int function;
                        if (!TryReadSingleInt(command, out function) ||
                            (function != 0 && function != 1))
                        {
                            AddDiagnostic(result, command,
                                "Track[key].Cant.SetFunction は 0（半正弦波）または 1（線形）が必要です。");
                            continue;
                        }
                        namedState.CantInterpolationFunction = function;
                        AppendState(result, namedRailIndex, command.TrackPosition, namedState);
                    }
                    else if (string.Equals(trackCommand, "Cant.SetGauge",
                        StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trackCommand, "Gauge",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        double gauge;
                        if (!TryReadSingleDouble(command, out gauge) || gauge <= 0.0)
                        {
                            AddDiagnostic(result, command,
                                "Track[key].Cant.SetGauge は正の軌間値（メートル）が必要です。");
                            continue;
                        }
                        namedState.Gauge = gauge;
                        AppendState(result, namedRailIndex, command.TrackPosition, namedState);
                    }
                    else if (string.Equals(trackCommand, "Cant.SetCenter",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        double center;
                        if (!TryReadSingleDouble(command, out center))
                        {
                            AddDiagnostic(result, command,
                                "Track[key].Cant.SetCenter は有限の X 座標が必要です。");
                            continue;
                        }
                        namedState.CantCenter = center;
                        AppendState(result, namedRailIndex, command.TrackPosition, namedState);
                    }
                    else if (string.Equals(trackCommand, "Cant.BeginTransition",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        if (!command.HasParentheses || command.Arguments == null ||
                            command.Arguments.Count != 0)
                        {
                            AddDiagnostic(result, command,
                                "Track[key].Cant.BeginTransition は引数なしで指定してください。");
                            continue;
                        }
                        // The transition begins here; preserve the current cant
                        // as a new anchor for the following Cant.Begin/Interpolate.
                        AppendState(result, namedRailIndex, command.TrackPosition, namedState);
                    }
                    else if (string.Equals(trackCommand, "Cant.Begin",
                        StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trackCommand, "Cant.End",
                            StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trackCommand, "Cant.Interpolate",
                            StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trackCommand, "Cant",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        bool isBegin = string.Equals(trackCommand, "Cant.Begin",
                            StringComparison.OrdinalIgnoreCase);
                        bool isEnd = string.Equals(trackCommand, "Cant.End",
                            StringComparison.OrdinalIgnoreCase);
                        bool isInterpolate = string.Equals(trackCommand, "Cant.Interpolate",
                            StringComparison.OrdinalIgnoreCase);
                        bool isLegacyCant = string.Equals(trackCommand, "Cant",
                            StringComparison.OrdinalIgnoreCase);
                        if (!command.HasParentheses || command.Arguments == null ||
                            command.Arguments.Count > 1 ||
                            (isBegin && command.Arguments.Count != 1) ||
                            (isEnd && command.Arguments.Count != 0) ||
                            (isLegacyCant && command.Arguments.Count != 1))
                        {
                            AddDiagnostic(result, command,
                                "Cant.Begin と旧 Cant は1個、Cant.End は0個、Cant.Interpolate は0～1個の引数が必要です。");
                            continue;
                        }

                        double cant = isEnd ? 0.0 : namedState.Cant;
                        if (isBegin || isLegacyCant ||
                            (isInterpolate && command.Arguments.Count == 1))
                        {
                            if (!TryReadArgument(command, 0, out cant))
                            {
                                AddDiagnostic(result, command,
                                    "Track[key].Cant の値が不正です。");
                                continue;
                            }
                        }
                        else if (isInterpolate && command.Arguments.Count == 0)
                        {
                            cant = namedState.HasLastCantInterpolationValue
                                ? namedState.LastCantInterpolationValue : 0.0;
                        }

                        MarkLastStateForCantInterpolation(
                            result, namedRailIndex, command.TrackPosition);
                        namedState.Cant = cant;
                        namedState.CantTransitionToNext = false;
                        if (isInterpolate)
                        {
                            namedState.LastCantInterpolationValue = cant;
                            namedState.HasLastCantInterpolationValue = true;
                        }
                        AppendState(result, namedRailIndex, command.TrackPosition, namedState);
                    }
                    else if (string.Equals(trackCommand, "Position",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        if (!command.HasParentheses || command.Arguments == null ||
                            command.Arguments.Count > 4)
                        {
                            AddDiagnostic(result, command,
                                "Track[key].Position は X, Y, RadiusH, RadiusV の0～4引数が必要です。");
                            continue;
                        }
                        int acceptedAxes = AcceptedPositionAxes(
                            acceptedPositionAxes, namedRailIndex,
                            command.TrackPosition);
                        if (acceptedAxes == 3)
                        {
                            AddDiagnostic(result, command,
                                "同じ距離に複数の Track[key] 位置指定があります。BVE仕様に従い最初の指定を採用しました。");
                            continue;
                        }

                        double x = 0.0, y = 0.0, relativeRadius = 0.0, relativePitch = 0.0;
                        if (!TryReadOptionalArgument(command, 0, 0.0, out x) ||
                            !TryReadOptionalArgument(command, 1, 0.0, out y) ||
                            !TryReadOptionalArgument(command, 2, 0.0, out relativeRadius) ||
                            !TryReadOptionalArgument(command, 3, 0.0, out relativePitch))
                        {
                            AddDiagnostic(result, command,
                                "Track[key].Position の引数が不正です。");
                            continue;
                        }

                        // First specification wins per axis: an axis already
                        // authored at this distance (for example by an
                        // X.Interpolate just before this Position) keeps its
                        // value and relative radius.
                        int appliedAxes = 0;
                        MarkLastStateForTrackPositionInterpolation(
                            result, namedRailIndex, command.TrackPosition);
                        if ((acceptedAxes & 1) == 0)
                        {
                            namedState.LateralOffset = x;
                            namedState.RelativeHorizontalRadius = relativeRadius;
                            appliedAxes |= 1;
                            RecordFirstAuthoredOffset(firstAuthoredOffset,
                                firstAuthoredDistance, namedRailIndex, 0,
                                command.TrackPosition, x);
                        }
                        if ((acceptedAxes & 2) == 0)
                        {
                            namedState.VerticalOffset = y;
                            namedState.RelativeVerticalRadius = relativePitch;
                            appliedAxes |= 2;
                            RecordFirstAuthoredOffset(firstAuthoredOffset,
                                firstAuthoredDistance, namedRailIndex, 1,
                                command.TrackPosition, y);
                        }
                        RecordAcceptedPositionAxes(acceptedPositionAxes,
                            namedRailIndex, command.TrackPosition, appliedAxes);
                        namedState.HasTrackPosition = true;
                        namedState.TrackPositionTransitionToNext = false;
                        AppendState(result, namedRailIndex,
                            command.TrackPosition, namedState, appliedAxes);
                    }
                    else if (string.Equals(trackCommand, "X.Interpolate",
                        StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trackCommand, "Y.Interpolate",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        if (!command.HasParentheses || command.Arguments == null ||
                            command.Arguments.Count > 2)
                        {
                            AddDiagnostic(result, command,
                                "Track[key].X/Y.Interpolate は位置と相対半径の0～2引数が必要です。");
                            continue;
                        }
                        bool isXInterpolate = trackCommand.StartsWith(
                            "X.", StringComparison.OrdinalIgnoreCase);
                        int axisMask = isXInterpolate ? 1 : 2;
                        if ((AcceptedPositionAxes(acceptedPositionAxes,
                                namedRailIndex, command.TrackPosition) &
                                axisMask) != 0)
                        {
                            AddDiagnostic(result, command,
                                "同じ距離に複数の Track[key] 位置指定があります。BVE仕様に従い最初の指定を採用しました。");
                            continue;
                        }
                        // BVE5 reuses the previous explicit value for this axis
                        // when an X/Y.Interpolate argument is omitted.
                        double offset = isXInterpolate
                            ? namedState.LateralOffset : namedState.VerticalOffset;
                        double relativeRadius = 0.0;
                        if (!TryReadOptionalArgument(command, 0, offset, out offset) ||
                            !TryReadOptionalArgument(command, 1, 0.0, out relativeRadius))
                        {
                            AddDiagnostic(result, command,
                                "Track[key].X/Y.Interpolate の引数が不正です。");
                            continue;
                        }
                        MarkLastStateForTrackPositionInterpolation(
                            result, namedRailIndex, command.TrackPosition);
                        if (isXInterpolate)
                        {
                            namedState.LateralOffset = offset;
                            namedState.RelativeHorizontalRadius = relativeRadius;
                        }
                        else
                        {
                            namedState.VerticalOffset = offset;
                            namedState.RelativeVerticalRadius = relativeRadius;
                        }
                        RecordFirstAuthoredOffset(firstAuthoredOffset,
                            firstAuthoredDistance, namedRailIndex,
                            isXInterpolate ? 0 : 1,
                            command.TrackPosition, offset);
                        RecordAcceptedPositionAxes(acceptedPositionAxes,
                            namedRailIndex, command.TrackPosition, axisMask);
                        namedState.HasTrackPosition = true;
                        namedState.TrackPositionTransitionToNext = false;
                        AppendState(result, namedRailIndex,
                            command.TrackPosition, namedState, axisMask);
                    }
                    else
                    {
                        AddDiagnostic(result, command,
                            "Track[key]." + trackCommand + " はまだ未対応です。");
                    }
                    continue;
                }

                if (name.StartsWith("Track[", StringComparison.OrdinalIgnoreCase))
                {
                    AddDiagnostic(result, command,
                        "Track[key] のセレクター形式が不正です。閉じ括弧 ']' と命令区切り '.'、空でないキーを確認してください。");
                    continue;
                }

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
                    BveRailState playerRailState = GetOrCreateActiveState(
                        activeStates, 0, command.TrackPosition);
                    BveRailState selectedState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    if (selectedRail != 0)
                    {
                        // Newly selected rails inherit the player's shared
                        // alignment and transition state at this route
                        // position, but not its cant or curve
                        // interpolation function: those belong to the
                        // other track's own timeline (default cant 0).
                        selectedState.CurveRadius = playerRailState.CurveRadius;
                        selectedState.Gradient = playerRailState.Gradient;
                        selectedState.Gauge = playerRailState.Gauge;
                        selectedState.CurveTransitionToNext =
                            playerRailState.CurveTransitionToNext;
                        selectedState.GradientTransitionToNext =
                            playerRailState.GradientTransitionToNext;
                    }
                    AppendState(result, selectedRail, command.TrackPosition, selectedState);
                    continue;
                }

                if (string.Equals(name, "Curve.SetCenter",
                    StringComparison.OrdinalIgnoreCase))
                {
                    double center;
                    if (!TryReadSingleDouble(command, out center))
                    {
                        AddDiagnostic(result, command,
                            "Curve.SetCenter は有限の X 座標が1個必要です。");
                        continue;
                    }

                    BveRailState centerState = GetOrCreateActiveState(
                        activeStates, 0, command.TrackPosition);
                    centerState.CantCenter = center;
                    AppendState(result, 0, command.TrackPosition, centerState);
                    continue;
                }

                if (string.Equals(name, "Curve.SetFunction",
                    StringComparison.OrdinalIgnoreCase))
                {
                    int function;
                    if (!TryReadSingleInt(command, out function) ||
                        (function != 0 && function != 1))
                    {
                        AddDiagnostic(result, command,
                            "Curve.SetFunction は 0（半正弦波）または 1（線形）が必要です。");
                        continue;
                    }
                    curveInterpolationFunction = function;
                    BveRailState playerFunctionState = GetOrCreateActiveState(
                        activeStates, 0, command.TrackPosition);
                    playerFunctionState.CurveInterpolationFunction = function;
                    // Player rail only: other tracks keep their own
                    // interpolation function instead of being overwritten
                    // by every Curve.SetFunction on the player rail.
                    AppendState(result, 0, command.TrackPosition,
                        playerFunctionState);
                    continue;
                }

                if (IsCommand(name, "Curve.Gauge", "Curve.SetGauge"))
                {
                    double gauge;
                    if (!TryReadSingleDouble(command, out gauge) || gauge <= 0.0)
                    {
                        AddDiagnostic(result, command, "Curve.Gauge は正の軌間値（メートル）が必要です。");
                        continue;
                    }

                    // Curve.Gauge changes the player's rail gauge only.
                    // Named rails have independent gauges configured through
                    // Track[key].Cant.SetGauge / Gauge.
                    BveRailState playerGaugeState = GetOrCreateActiveState(
                        activeStates, 0, command.TrackPosition);
                    playerGaugeState.Gauge = gauge;
                    AppendState(result, 0, command.TrackPosition, playerGaugeState);
                    continue;
                }

                // Curve.BeginCircular is the legacy name of Curve.Begin
                // (same radius/cant arguments); real routes still use it
                // for the circular part between two transitions.
                if (IsCommand(name, "Curve", "Curve.Begin", "Curve.Change",
                    "Curve.BeginCircular",
                    "Curve.Interpolate", "Legacy.Curve"))
                {
                    bool isInterpolate = string.Equals(
                        name, "Curve.Interpolate", StringComparison.OrdinalIgnoreCase);
                    BveRailState curveState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    double radius = curveState.CurveRadius;
                    double cant = curveState.Cant;
                    bool hasTarget = command.Arguments != null &&
                        command.Arguments.Count > 0;

                    if ((!isInterpolate && !TryReadFirstDouble(command, out radius)) ||
                        (isInterpolate && command.Arguments != null &&
                            command.Arguments.Count > 2))
                    {
                        AddDiagnostic(result, command,
                            "Curve は半径・カントの0～2引数（Interpolate以外は半径必須）が必要です。");
                        continue;
                    }
                    if (hasTarget &&
                        (!TryReadArgument(command, 0, out radius) ||
                         (command.Arguments.Count > 1 &&
                            !TryReadArgument(command, 1, out cant))))
                    {
                        AddDiagnostic(result, command, "Curve の半径またはカント値が不正です。");
                        continue;
                    }

                    // Curve.Interpolate is a destination command: it marks the
                    // preceding curve state as the start of the interpolation.
                    // This is separate from BeginTransition(), which marks the
                    // current state before a later Begin/Change command.
                    if (isInterpolate)
                        MarkLastStateForCurveInterpolation(
                            result, selectedRail, command.TrackPosition);

                    curveState.CurveRadius = radius;
                    curveState.Cant = cant;
                    curveState.CurveInterpolationFunction = curveInterpolationFunction;
                    curveState.CurveTransitionToNext = false;
                    if (selectedRail == 0)
                    {
                        // Rails declared with Rail(index) and Track[key] are
                        // positioned relative to the player's alignment. Keep
                        // their own offsets/cant/gauge, but snapshot the new
                        // shared curve at this exact route distance. Without
                        // this snapshot a named track created earlier would
                        // continue along the old curve until its next command.
                        foreach (KeyValuePair<int, BveRailState> pair in activeStates)
                        {
                            if (pair.Key == 0) continue;
                            pair.Value.CurveRadius = radius;
                            // Cant / interpolation function stay on the
                            // other track's own timeline (see above).
                            pair.Value.CurveTransitionToNext = false;
                            AppendState(result, pair.Key, command.TrackPosition, pair.Value);
                        }
                    }
                    AppendState(result, selectedRail, command.TrackPosition, curveState);
                    continue;
                }

                if (IsCommand(name, "Curve.End", "Curve.End()"))
                {
                    if (!HasNoArguments(command))
                    {
                        AddDiagnostic(result, command,
                            "Curve.End は括弧付きの引数なしコマンドとして指定してください。");
                        continue;
                    }
                    BveRailState curveState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    curveState.CurveTransitionToNext = false;
                    curveState.CurveRadius = 0.0;
                    curveState.Cant = 0.0;
                    AppendState(result, selectedRail, command.TrackPosition, curveState);
                    if (selectedRail == 0)
                    {
                        foreach (KeyValuePair<int, BveRailState> pair in activeStates)
                        {
                            if (pair.Key == 0) continue;
                            pair.Value.CurveTransitionToNext = false;
                            pair.Value.CurveRadius = 0.0;
                            // The other track's cant is not ended by the
                            // player rail's Curve.End; only its own
                            // Cant.End / Curve commands change it.
                            AppendState(result, pair.Key, command.TrackPosition, pair.Value);
                        }
                    }
                    continue;
                }

                if (string.Equals(name, "Curve.BeginTransition",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (!HasNoArguments(command))
                    {
                        AddDiagnostic(result, command,
                            "Curve.BeginTransition は括弧付きの引数なしコマンドとして指定してください。");
                        continue;
                    }
                    BveRailState transitionState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    transitionState.CurveTransitionToNext = true;
                    AppendState(result, selectedRail, command.TrackPosition, transitionState);
                    if (selectedRail == 0)
                    {
                        foreach (KeyValuePair<int, BveRailState> pair in activeStates)
                        {
                            if (pair.Key == 0) continue;
                            pair.Value.CurveTransitionToNext = true;
                            AppendState(result, pair.Key, command.TrackPosition, pair.Value);
                        }
                    }
                    continue;
                }

                if (string.Equals(name, "Gradient.BeginTransition",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (!HasNoArguments(command))
                    {
                        AddDiagnostic(result, command,
                            "Gradient.BeginTransition は括弧付きの引数なしコマンドとして指定してください。");
                        continue;
                    }
                    MarkLastStateForGradientInterpolation(
                        result, selectedRail, command.TrackPosition);
                    BveRailState transitionState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    transitionState.GradientTransitionToNext = true;
                    AppendState(result, selectedRail, command.TrackPosition, transitionState);
                    foreach (KeyValuePair<int, BveRailState> pair in activeStates)
                    {
                        if (pair.Key == selectedRail) continue;
                        MarkLastStateForGradientInterpolation(
                            result, pair.Key, command.TrackPosition);
                        pair.Value.GradientTransitionToNext = true;
                        AppendState(result, pair.Key, command.TrackPosition, pair.Value);
                    }
                    continue;
                }

                if (IsCommand(name, "Gradient", "Gradient.Begin",
                    "Gradient.BeginConst", "Gradient.Interpolate"))
                {
                    bool isInterpolate = string.Equals(
                        name, "Gradient.Interpolate", StringComparison.OrdinalIgnoreCase);
                    double perMille;
                    BveRailState gradientState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    double currentGradient = gradientState.Gradient;
                    double gradient = currentGradient;
                    bool hasTarget = command.Arguments != null &&
                        command.Arguments.Count > 0;
                    if ((!isInterpolate && !TryReadFirstDouble(command, out perMille)) ||
                        (isInterpolate && command.Arguments != null &&
                            command.Arguments.Count > 1))
                    {
                        AddDiagnostic(result, command,
                            "Gradient は1個の数値引数が必要です（Interpolate は省略可能）。");
                        continue;
                    }
                    if (hasTarget)
                    {
                        if (!TryReadArgument(command, 0, out perMille))
                        {
                            AddDiagnostic(result, command, "Gradient の値が不正です。");
                            continue;
                        }
                        gradient = perMille / 1000.0;
                    }
                    if (!IsFinite(gradient))
                    {
                        AddDiagnostic(result, command, "Gradient の値が範囲外です。");
                        continue;
                    }
                    if (isInterpolate)
                        MarkLastStateForGradientInterpolation(
                            result, selectedRail, command.TrackPosition);
                    gradientState.Gradient = gradient;
                    gradientState.GradientTransitionToNext = false;
                    AppendState(result, selectedRail, command.TrackPosition, gradientState);
                    // BVE5 gradient commands define the base pitch for all rails.
                    bool appliesToAllRails =
                        !string.Equals(name, "Gradient", StringComparison.OrdinalIgnoreCase);
                    if (appliesToAllRails)
                    {
                        foreach (KeyValuePair<int, BveRailState> pair in activeStates)
                        {
                            if (pair.Key == selectedRail) continue;
                            if (isInterpolate)
                                MarkLastStateForGradientInterpolation(
                                    result, pair.Key, command.TrackPosition);
                            pair.Value.Gradient = gradient;
                            pair.Value.GradientTransitionToNext = false;
                            AppendState(result, pair.Key, command.TrackPosition, pair.Value);
                        }
                    }
                    continue;
                }

                if (string.Equals(name, "Gradient.End",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (!HasNoArguments(command))
                    {
                        AddDiagnostic(result, command,
                            "Gradient.End は括弧付きの引数なしコマンドとして指定してください。");
                        continue;
                    }
                    MarkLastStateForGradientInterpolation(
                        result, selectedRail, command.TrackPosition);
                    BveRailState gradientState = GetOrCreateActiveState(
                        activeStates, selectedRail, command.TrackPosition);
                    gradientState.Gradient = 0.0;
                    gradientState.GradientTransitionToNext = false;
                    AppendState(result, selectedRail, command.TrackPosition, gradientState);
                    foreach (KeyValuePair<int, BveRailState> pair in activeStates)
                    {
                        if (pair.Key == selectedRail) continue;
                        MarkLastStateForGradientInterpolation(
                            result, pair.Key, command.TrackPosition);
                        pair.Value.Gradient = 0.0;
                        pair.Value.GradientTransitionToNext = false;
                        AppendState(result, pair.Key, command.TrackPosition, pair.Value);
                    }
                    continue;
                }

                BveRouteTrainStopEvent trainStop;
                string trainStopDiagnostic;
                if (TryParseTrainStop(command, out trainStop, out trainStopDiagnostic))
                {
                    result.TrainStopEvents.Add(trainStop);
                    continue;
                }
                if (!string.IsNullOrEmpty(trainStopDiagnostic))
                {
                    AddDiagnostic(result, command, trainStopDiagnostic);
                    continue;
                }

                if (string.Equals(name, "RailStart", StringComparison.OrdinalIgnoreCase))
                {
                    AddDiagnostic(result, command,
                        "RailStart は開始位置・接続 semantics が未実装のため保留しました。");
                    continue;
                }

                // These commands are consumed by dedicated route subsystems
                // (structure/free-object placement and signal/safety parsing).
                // They are not geometry-interpreter failures and must not be
                // reported as unsupported geometry commands.
                if (IsHandledByDedicatedRouteParser(name))
                    continue;

                // Real routes contain tens of thousands of commands this
                // interpreter does not own. Reporting every occurrence
                // floods the diagnostic list (13k entries on the Hankyu
                // route) and buries the actual start-failure reason, so
                // report each unsupported command family once and count
                // the suppressed repeats.
                string family = UnsupportedCommandFamily(name);
                int suppressed;
                if (unsupportedCommandCounts.TryGetValue(family, out suppressed))
                {
                    unsupportedCommandCounts[family] = suppressed + 1;
                    continue;
                }
                unsupportedCommandCounts[family] = 0;
                AddDiagnostic(result, command,
                    "路線コマンド '" + name + "' は geometry interpreter で未対応のため実行していません。");
            }
        }

        // Hold each axis at its first authored value back to the start of
        // the route. The initial named-track state sits at offset zero, so
        // without this the geometry interpolated from zero to the first
        // Position and early structures leaned onto the player's track.
        foreach (KeyValuePair<int, double[]> pair in firstAuthoredOffset)
        {
            List<BveRailState> states;
            if (!result.RailStates.TryGetValue(pair.Key, out states) ||
                states == null)
                continue;
            double[] firstDistances = firstAuthoredDistance[pair.Key];
            for (int i = 0; i < states.Count; i++)
            {
                BveRailState state = states[i];
                if (state == null) continue;
                if (state.TrackPosition < firstDistances[0] - 1e-9)
                    state.LateralOffset = pair.Value[0];
                if (state.TrackPosition < firstDistances[1] - 1e-9)
                    state.VerticalOffset = pair.Value[1];
            }
        }

        if (result.SuppressedDiagnosticCount > 0)
            result.Diagnostics.Add(
                "geometry interpreter の診断 " +
                result.SuppressedDiagnosticCount + " 件を省略しました。");

        int suppressedUnsupportedTotal = 0;
        foreach (KeyValuePair<string, int> pair in unsupportedCommandCounts)
            suppressedUnsupportedTotal += pair.Value;
        if (suppressedUnsupportedTotal > 0)
            result.Diagnostics.Add(
                "geometry interpreter 未対応コマンドの重複警告 " +
                suppressedUnsupportedTotal + " 件を省略しました（" +
                unsupportedCommandCounts.Count + " 種類）。");

        if (!railWasExplicitlySelected && result.RailStates.Count == 0)
            result.Diagnostics.Add("Rail/Curve/Gradient の有効な geometry 指定がありません。");

        foreach (KeyValuePair<string, int> pair in namedTrackIndexes)
            result.TrackKeyToRailIndex[pair.Key] = pair.Value;

        return result;
    }

    private static bool IsHandledByDedicatedRouteParser(string commandName)
    {
        if (string.IsNullOrEmpty(commandName)) return false;

        // Include is expanded by BveRouteLoader before interpretation.
        // If an Include statement ever reaches this interpreter (for
        // example a route document built without the loader), it is not
        // a geometry failure and must not be reported as one; the loader
        // owns include resolution and its diagnostics.
        if (commandName.StartsWith("Include", StringComparison.OrdinalIgnoreCase))
            return true;

        // Selector commands owned by other subsystems: structure and
        // repeater placement, station placement, other-train definitions
        // and stopping events, and signal placement.
        if (commandName.StartsWith("Structure[",
                StringComparison.OrdinalIgnoreCase) ||
            commandName.StartsWith("Repeater[",
                StringComparison.OrdinalIgnoreCase) ||
            commandName.StartsWith("Station[",
                StringComparison.OrdinalIgnoreCase) ||
            commandName.StartsWith("Train[",
                StringComparison.OrdinalIgnoreCase) ||
            commandName.StartsWith("Signal[",
                StringComparison.OrdinalIgnoreCase))
            return true;

        // Sound['key'].Play() is played by BveMapSoundRuntime; other
        // Sound[...] methods stay visible as unsupported diagnostics.
        string soundKey;
        if (BveMapSoundLoader.TryParsePlayCommand(commandName, out soundKey))
            return true;

        // Non-geometry BVE command families. Some are implemented by
        // dedicated parsers/runtimes (signals, sections, beacons,
        // backgrounds, sounds, other trains); the rest only affect
        // presentation or other-train behaviour and must never block
        // route geometry or be reported as geometry failures.
        string[] handledPrefixes =
        {
            "Structure.", "FreeObj", "Signal.", "Section.", "Beacon.",
            "Background.", "Station.", "Sound.", "Sound3D.",
            "Train.", "PreTrain.", "JointNoise.", "CabIlluminance.",
            "DrawDistance", "Fog.", "Light.", "Weather.", "Time.",
            "Repeater.", "Legacy.", "With", "Distance",
            "Irregularity.", "Adhesion.", "RollingNoise.",
            "FlangeNoise.", "SpeedLimit."
        };
        for (int i = 0; i < handledPrefixes.Length; i++)
            if (commandName.StartsWith(handledPrefixes[i],
                    StringComparison.OrdinalIgnoreCase))
                return true;

        if (string.Equals(commandName, "Structure",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(commandName, "Put", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(commandName, "Put0", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    // Groups unsupported commands by family so repeated occurrences
    // (Structure['key'].Put with thousands of distinct keys, etc.) are
    // reported once. Selector keys are stripped.
    private static string UnsupportedCommandFamily(string commandName)
    {
        if (string.IsNullOrEmpty(commandName)) return string.Empty;
        int bracket = commandName.IndexOf('[');
        if (bracket > 0)
        {
            int close = commandName.IndexOf(']', bracket);
            if (close > bracket)
                return commandName.Substring(0, bracket) + "[]" +
                    commandName.Substring(close + 1);
        }
        return commandName;
    }

    private static bool TryParseTrainStop(
        BveRouteCommand command,
        out BveRouteTrainStopEvent trainStop,
        out string diagnostic)
    {
        trainStop = null;
        diagnostic = null;
        if (command == null || string.IsNullOrEmpty(command.CommandName))
            return false;

        string name = command.CommandName;
        if (!name.StartsWith("Train[", StringComparison.OrdinalIgnoreCase))
            return false;

        int close = name.IndexOf(']');
        if (close <= 6 || close + 6 > name.Length ||
            !name.Substring(close + 1).Equals(".Stop",
                StringComparison.OrdinalIgnoreCase))
            return false;

        string key = name.Substring(6, close - 6).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '\'' && key[key.Length - 1] == '\'') ||
             (key[0] == '"' && key[key.Length - 1] == '"')))
            key = key.Substring(1, key.Length - 2);
        if (key.Length == 0)
        {
            diagnostic = "Train[key].Stop の列車キーが空です。";
            return true;
        }

        if (!command.HasParentheses || command.Arguments == null ||
            command.Arguments.Count != 4)
        {
            diagnostic = "Train[key].Stop は減速度、停車時間、加速度、速度の4引数が必要です。";
            return true;
        }

        double[] values = new double[4];
        for (int i = 0; i < values.Length; i++)
        {
            string argument = command.Arguments[i];
            if (string.IsNullOrWhiteSpace(argument))
            {
                values[i] = 0.0;
                continue;
            }
            if (!double.TryParse(argument, NumberStyles.Float,
                CultureInfo.InvariantCulture, out values[i]) ||
                double.IsNaN(values[i]) || double.IsInfinity(values[i]) ||
                values[i] < 0.0)
            {
                diagnostic = "Train[key].Stop の引数 " + (i + 1) +
                    " は0以上の有限数で指定してください。";
                return true;
            }
        }

        trainStop = new BveRouteTrainStopEvent
        {
            TrainKey = key,
            TrackPosition = command.TrackPosition,
            DecelerationKmPerHourPerSecond = values[0],
            StopTimeSeconds = values[1],
            AccelerationKmPerHourPerSecond = values[2],
            SpeedKmPerHour = values[3],
            SourcePath = command.SourcePath ?? string.Empty,
            LineNumber = command.LineNumber
        };
        return true;
    }

    private static int AcceptedPositionAxes(
        Dictionary<int, Dictionary<double, int>> accepted,
        int railIndex, double position)
    {
        Dictionary<double, int> byDistance;
        int mask;
        return accepted.TryGetValue(railIndex, out byDistance) &&
            byDistance.TryGetValue(position, out mask) ? mask : 0;
    }

    private static void RecordAcceptedPositionAxes(
        Dictionary<int, Dictionary<double, int>> accepted,
        int railIndex, double position, int mask)
    {
        Dictionary<double, int> byDistance;
        if (!accepted.TryGetValue(railIndex, out byDistance))
        {
            byDistance = new Dictionary<double, int>();
            accepted.Add(railIndex, byDistance);
        }
        byDistance[position] =
            AcceptedPositionAxes(accepted, railIndex, position) | mask;
    }

    private static void RecordFirstAuthoredOffset(
        Dictionary<int, double[]> firstOffset,
        Dictionary<int, double[]> firstDistance,
        int railIndex, int axis, double position, double value)
    {
        double[] offsets;
        if (!firstOffset.TryGetValue(railIndex, out offsets))
        {
            offsets = new double[2];
            firstOffset.Add(railIndex, offsets);
            firstDistance.Add(railIndex,
                new[] { double.PositiveInfinity, double.PositiveInfinity });
        }
        if (position < firstDistance[railIndex][axis])
        {
            firstDistance[railIndex][axis] = position;
            offsets[axis] = value;
        }
    }

    // An omitted (missing or empty) argument takes the fallback value;
    // a present argument must still be a finite number.
    private static bool TryReadOptionalArgument(
        BveRouteCommand command, int index, double fallback, out double value)
    {
        value = fallback;
        if (command == null || command.Arguments == null ||
            index < 0 || index >= command.Arguments.Count)
            return true;
        string text = command.Arguments[index];
        if (string.IsNullOrWhiteSpace(text))
            return true;
        return TryParseFinite(text, out value);
    }

    private static void MarkLastStateForTrackPositionInterpolation(
        BveRouteTrackStateResult result, int railIndex, double destinationPosition)
    {
        List<BveRailState> states;
        if (!result.RailStates.TryGetValue(railIndex, out states) ||
            states == null || states.Count == 0)
            return;

        BveRailState previous = states[states.Count - 1];
        if (previous != null &&
            previous.TrackPosition < destinationPosition - 1e-9)
            previous.TrackPositionTransitionToNext = true;
    }

    private static void MarkLastStateForCantInterpolation(
        BveRouteTrackStateResult result, int railIndex, double destinationPosition)
    {
        List<BveRailState> states;
        if (!result.RailStates.TryGetValue(railIndex, out states) ||
            states == null || states.Count == 0)
            return;

        BveRailState previous = states[states.Count - 1];
        if (previous != null &&
            previous.TrackPosition < destinationPosition - 1e-9)
            previous.CantTransitionToNext = true;
    }

    private static void MarkLastStateForGradientInterpolation(
        BveRouteTrackStateResult result, int railIndex, double destinationPosition)
    {
        List<BveRailState> states;
        if (!result.RailStates.TryGetValue(railIndex, out states) ||
            states == null || states.Count == 0)
            return;

        BveRailState previous = states[states.Count - 1];
        if (previous != null &&
            previous.TrackPosition < destinationPosition - 1e-9)
            previous.GradientTransitionToNext = true;
    }

    private static void MarkLastStateForCurveInterpolation(
        BveRouteTrackStateResult result, int railIndex, double destinationPosition)
    {
        List<BveRailState> states;
        if (!result.RailStates.TryGetValue(railIndex, out states) ||
            states == null || states.Count == 0)
            return;

        BveRailState previous = states[states.Count - 1];
        if (previous != null &&
            previous.TrackPosition < destinationPosition - 1e-9)
            previous.CurveTransitionToNext = true;
    }

    private static void EnsureNamedTrackInitialized(
        BveRouteTrackStateResult result,
        Dictionary<int, BveRailState> activeStates,
        int railIndex,
        double firstUsePosition)
    {
        if (activeStates.ContainsKey(railIndex))
            return;

        // A BVE named track exists from route distance zero even when its
        // first explicit Track[key] command occurs much later.
        AppendState(result, railIndex, 0.0, new BveRailState
        {
            TrackPosition = 0.0,
            CurveRadius = 0.0,
            Gradient = 0.0,
            Cant = 0.0,
            Gauge = 1.435
        });

        List<BveRailState> playerHistory;
        if (result.RailStates.TryGetValue(0, out playerHistory) &&
            playerHistory != null)
        {
            for (int i = 0; i < playerHistory.Count; i++)
            {
                BveRailState playerSnapshot = playerHistory[i];
                if (playerSnapshot == null ||
                    playerSnapshot.TrackPosition > firstUsePosition + 1e-9)
                    continue;

                AppendState(result, railIndex, playerSnapshot.TrackPosition,
                    CreateNamedTrackAlignmentState(
                        playerSnapshot, playerSnapshot.TrackPosition));
            }
        }

        BveRailState currentPlayer = GetOrCreateActiveState(
            activeStates, 0, firstUsePosition);
        activeStates.Add(railIndex,
            CreateNamedTrackAlignmentState(currentPlayer, firstUsePosition));
    }

    private static BveRailState CreateNamedTrackAlignmentState(
        BveRailState playerState, double position)
    {
        return new BveRailState
        {
            TrackPosition = position,
            // Named tracks follow the player's horizontal and vertical
            // alignment, but own their position, cant, and gauge settings.
            CurveRadius = playerState != null ? playerState.CurveRadius : 0.0,
            Gradient = playerState != null ? playerState.Gradient : 0.0,
            CurveTransitionToNext = playerState != null &&
                playerState.CurveTransitionToNext,
            GradientTransitionToNext = playerState != null &&
                playerState.GradientTransitionToNext,
            // Own timeline only (see the Curve propagation): the
            // player rail's interpolation function is not inherited.
            CurveInterpolationFunction = 0,
            Cant = 0.0,
            Gauge = 1.435,
            CantCenter = 0.0,
            CantTransitionToNext = false,
            CantInterpolationFunction = 0,
            LastCantInterpolationValue = 0.0,
            HasLastCantInterpolationValue = false,
            LateralOffset = 0.0,
            VerticalOffset = 0.0,
            HasTrackPosition = false,
            TrackPositionTransitionToNext = false,
            TrackPositionInterpolationFunction = 1
        };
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
                Gradient = 0.0,
                Cant = 0.0,
                Gauge = 1.435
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
        AppendState(result, railIndex, position, activeState, 0);
    }

    private static void AppendState(
        BveRouteTrackStateResult result,
        int railIndex,
        double position,
        BveRailState activeState,
        int explicitTrackPositionMask)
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
            RelativeHorizontalRadius = activeState.RelativeHorizontalRadius,
            RelativeVerticalRadius = activeState.RelativeVerticalRadius,
            Gradient = activeState.Gradient,
            Cant = activeState.Cant,
            Gauge = activeState.Gauge,
            CantCenter = activeState.CantCenter,
            CantTransitionToNext = activeState.CantTransitionToNext,
            LastCantInterpolationValue = activeState.LastCantInterpolationValue,
            HasLastCantInterpolationValue = activeState.HasLastCantInterpolationValue,
            CantInterpolationFunction = activeState.CantInterpolationFunction,
            CurveTransitionToNext = activeState.CurveTransitionToNext,
            TrackPositionTransitionToNext = activeState.TrackPositionTransitionToNext,
            HasTrackPosition = activeState.HasTrackPosition,
            TrackPositionInterpolationFunction = activeState.TrackPositionInterpolationFunction,
            GradientTransitionToNext = activeState.GradientTransitionToNext,
            CurveInterpolationFunction = activeState.CurveInterpolationFunction,
            ExplicitTrackPositionMask = explicitTrackPositionMask
        };

        // Several commands can change the same rail at the same distance.
        // Replace the snapshot so the last command at that position wins.
        if (states.Count > 0 &&
            Math.Abs(states[states.Count - 1].TrackPosition - position) < 1e-9)
        {
            // A curve/gradient snapshot at the same distance replaces the
            // position snapshot (and vice versa); keep the authored-axis
            // record from whichever command carried it.
            snapshot.ExplicitTrackPositionMask |=
                states[states.Count - 1].ExplicitTrackPositionMask;
            states[states.Count - 1] = snapshot;
        }
        else if (states.Count == 0 || position > states[states.Count - 1].TrackPosition)
            states.Add(snapshot);
        else
            result.Diagnostics.Add("距離順でない geometry state をスキップしました。");
    }

    private static bool TryParseNamedTrackCommand(
        string name, out string key, out string command)
    {
        key = null;
        command = null;
        if (string.IsNullOrEmpty(name) ||
            !name.StartsWith("Track[", StringComparison.OrdinalIgnoreCase))
            return false;

        int close = name.IndexOf(']');
        if (close <= 6 || close + 2 > name.Length ||
            name[close + 1] != '.')
            return false;

        key = name.Substring(6, close - 6).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '\'' && key[key.Length - 1] == '\'') ||
             (key[0] == '"' && key[key.Length - 1] == '"')))
            key = key.Substring(1, key.Length - 2);
        command = name.Substring(close + 2).Trim();
        return key.Length > 0 && command.Length > 0;
    }

    private static bool HasNoArguments(BveRouteCommand command)
    {
        return command != null && command.HasParentheses &&
            command.Arguments != null && command.Arguments.Count == 0;
    }

    private static bool TryReadArgument(
        BveRouteCommand command, int index, out double value)
    {
        value = 0.0;
        return command != null && command.Arguments != null &&
            index >= 0 && index < command.Arguments.Count &&
            TryParseFinite(command.Arguments[index], out value);
    }

    private static bool TryReadSingleInt(BveRouteCommand command, out int value)
    {
        value = 0;
        return command.HasParentheses && command.Arguments != null &&
            command.Arguments.Count == 1 &&
            int.TryParse(command.Arguments[0], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
    }

    private static bool IsCommand(string name, params string[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
            if (string.Equals(name, candidates[i], StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static bool TryReadFirstDouble(BveRouteCommand command, out double value)
    {
        value = 0.0;
        return command.HasParentheses && command.Arguments != null &&
            command.Arguments.Count >= 1 && command.Arguments.Count <= 2 &&
            TryParseFinite(command.Arguments[0], out value);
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
        // Cap retained diagnostics so a large route cannot flood the
        // launch failure display or memory with repetitive warnings.
        if (result.Diagnostics.Count >= 300)
        {
            result.SuppressedDiagnosticCount++;
            return;
        }
        string sourcePath = string.IsNullOrWhiteSpace(command.SourcePath)
            ? result.SourcePath
            : command.SourcePath;
        string location = string.IsNullOrWhiteSpace(sourcePath)
            ? string.Empty
            : sourcePath + ":";
        result.Diagnostics.Add(location + "行 " +
            command.LineNumber.ToString(CultureInfo.InvariantCulture) + ": " + message);
    }
}
