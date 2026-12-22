using System;

/// <summary>
/// Stateful selector for the performance-curve step described by a BVE
/// step-parameter table. It only selects a curve; it does not calculate force.
/// </summary>
[Serializable]
public sealed class BveVehicleStepControlState
{
    public int CurveIndex;
    public int PendingDirection;
    public double PendingTimeSeconds;
}

/// <summary>
/// Advances one performance curve when the requested handle notch satisfies
/// RequiredNotch_Up/Down for the active curve for the configured StepDelay.
/// </summary>
public static class BveVehicleStepController
{
    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
        double deltaTimeSeconds,
        out BveVehicleStepControlState next,
        out string diagnostic)
    {
        return TryAdvance(parameters, state, requestedHandleNotch, 0,
            deltaTimeSeconds, out next, out diagnostic);
    }

    /// <summary>
    /// Advances with knowledge of the driving handle's notch count. Some
    /// vehicles ship RequiredNotch_Up values far beyond the handle (for
    /// example 2..36 with a 5-notch handle) because an ATS plugin was
    /// expected to drive the steps; without the plugin the train would
    /// stall on an early curve around 40 km/h. When the table's maximum
    /// required notch exceeds the handle count, the handle notch is
    /// mapped proportionally so full handle reaches the maximum required
    /// notch. A minimum up-step interval keeps StepDelay=0 tables from
    /// jumping to full force instantly at departure.
    /// </summary>
    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
        int handleNotchCount,
        double deltaTimeSeconds,
        out BveVehicleStepControlState next,
        out string diagnostic)
    {
        next = null;
        diagnostic = string.Empty;
        if (parameters == null || state == null ||
            parameters.CurveCount < 1 ||
            state.CurveIndex < 0 || state.CurveIndex >= parameters.CurveCount ||
            state.PendingDirection < -1 || state.PendingDirection > 1 ||
            !IsFinite(state.PendingTimeSeconds) || state.PendingTimeSeconds < 0.0 ||
            requestedHandleNotch < 0 ||
            !IsFinite(deltaTimeSeconds) || deltaTimeSeconds < 0.0 ||
            deltaTimeSeconds > 1.0)
        {
            diagnostic = "進段制御の入力または状態が不正です。";
            return false;
        }

        bool pluginOrientedMapping = false;
        if (handleNotchCount > 0)
        {
            double maximumRequiredNotch =
                MaximumRequiredNotchUp(parameters);
            if (maximumRequiredNotch > handleNotchCount)
            {
                pluginOrientedMapping = true;
                requestedHandleNotch = (int)Math.Round(
                    requestedHandleNotch * maximumRequiredNotch /
                    handleNotchCount);
            }
        }

        int direction = 0;
        string delayName = null;
        if (state.CurveIndex < parameters.CurveCount - 1 &&
            MeetsThreshold(parameters, "RequiredNotch_Up",
                state.CurveIndex, requestedHandleNotch))
        {
            direction = 1;
            delayName = "StepDelay_Up";
        }
        else if (state.CurveIndex > 0 &&
            MeetsDownThreshold(parameters, state.CurveIndex, requestedHandleNotch))
        {
            direction = -1;
            delayName = "StepDelay_Down";
        }

        if (direction == 0)
        {
            next = new BveVehicleStepControlState { CurveIndex = state.CurveIndex };
            return true;
        }

        double delay;
        if (!TryGetValue(parameters, delayName, state.CurveIndex, out delay))
        {
            diagnostic = delayName + " が現在の特性曲線に定義されていません。";
            return false;
        }
        if (delay < 0.0)
        {
            diagnostic = delayName + " に負の値は指定できません。";
            return false;
        }

        if (pluginOrientedMapping && direction > 0 && delay < 0.1)
            delay = 0.1;
        double elapsed = state.PendingDirection == direction
            ? state.PendingTimeSeconds : 0.0;
        elapsed += deltaTimeSeconds;
        if (delay <= elapsed + 1e-9)
        {
            next = new BveVehicleStepControlState
            {
                CurveIndex = state.CurveIndex + direction
            };
            return true;
        }

        next = new BveVehicleStepControlState
        {
            CurveIndex = state.CurveIndex,
            PendingDirection = direction,
            PendingTimeSeconds = elapsed
        };
        return true;
    }

    private static double MaximumRequiredNotchUp(
        BveVehicleStepParameterTable table)
    {
        BveVehicleStepParameterRow row;
        if (table == null ||
            !table.Rows.TryGetValue("RequiredNotch_Up", out row) ||
            row.Values == null)
            return 0.0;
        double maximum = 0.0;
        for (int i = 0; i < row.Values.Length; i++)
            if (IsFinite(row.Values[i]) && row.Values[i] > maximum)
                maximum = row.Values[i];
        return maximum;
    }

    private static bool MeetsThreshold(
        BveVehicleStepParameterTable table, string name, int curve, int notch)
    {
        double threshold;
        return TryGetValue(table, name, curve, out threshold) && notch >= threshold;
    }

    private static bool MeetsDownThreshold(
        BveVehicleStepParameterTable table, int curve, int notch)
    {
        double threshold;
        if (!TryGetValue(table, "RequiredNotch_Down", curve, out threshold))
            return false;
        // -1 explicitly means that coasting must not force a return to step 0.
        return threshold >= 0.0 && notch <= threshold;
    }

    private static bool TryGetValue(
        BveVehicleStepParameterTable table, string name, int curve, out double value)
    {
        value = 0.0;
        BveVehicleStepParameterRow row;
        if (!table.Rows.TryGetValue(name, out row) || row.Values == null ||
            curve < 0 || curve >= row.Values.Length)
            return false;
        value = row.Values[curve];
        return IsFinite(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
