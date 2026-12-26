using System;

/// <summary>
/// Stateful selector for the performance-curve step described by a BVE
/// step-parameter table. It only selects a curve; force/current regulation
/// lives in <see cref="BveVehicleCurrentRegulator"/>.
/// </summary>
[Serializable]
public sealed class BveVehicleStepControlState
{
    public int CurveIndex;
    public int PendingDirection;
    public double PendingTimeSeconds;
    /// <summary>
    /// Jerk-regulated motor current [A] carried between steps. Kept in the
    /// step state so a rejected runtime step does not commit a half-updated
    /// current ramp.
    /// </summary>
    public double AppliedCurrentA;
    public bool HasAppliedCurrent;
}

/// <summary>
/// Extra conditions for one step-advance evaluation. A zero
/// <see cref="CurrentLimitA"/> disables current-limit gating (the BVE core
/// semantics for CurrentLimitingValue = 0 when no plugin estimate applies).
/// </summary>
public sealed class BveVehicleStepAdvanceContext
{
    /// <summary>Motor current [A] sampled on the currently selected curve.</summary>
    public double CurrentA;
    public bool HasCurrent;
    /// <summary>Step up only while CurrentA is at or below this limit [A].</summary>
    public double CurrentLimitA;
}

/// <summary>
/// Advances one performance curve when the requested handle notch satisfies
/// RequiredNotch_Up/Down for the active curve for the configured StepDelay.
///
/// Two table shapes exist in real packs:
///  - VVVF/inverter tables have roughly one curve per handle notch and
///    RequiredNotch_Up values only slightly beyond the handle count (the
///    extra values address plugin-only turbo/full-load curves). The handle
///    notch is used raw, exactly as the BVE core does; proportionally
///    mapping it (the previous behaviour) selected the turbo curve at full
///    handle and made acceleration roughly 15% too strong.
///  - Resistance / field-chopper tables have one curve per control step
///    (dozens) and RequiredNotch_Up running far beyond the handle because
///    an ATS plugin was expected to drive the internal notch. Without the
///    plugin we approximate it: the handle notch maps proportionally to an
///    internal-notch ceiling, but stepping up is additionally gated by the
///    motor current falling to the current limit (限流進段) and paced by a
///    minimum step interval, instead of racing to the top curve in ~3 s
///    regardless of speed.
/// </summary>
public static class BveVehicleStepController
{
    /// <summary>
    /// Minimum interval between resistance/chopper control steps when the
    /// table's StepDelay_Up is smaller. Camshaft/chopper steppers advance
    /// roughly every 0.3 s (the 7300-series plugin data uses a 330 ms
    /// step-up time constant); StepDelay = 0 tables relied on the plugin
    /// for pacing.
    /// </summary>
    public const double MinimumManyStepIntervalSeconds = 0.33;

    /// <summary>
    /// True when the table is a many-step resistance/chopper table whose
    /// internal notch was plugin-driven, as opposed to a VVVF table with
    /// about one curve per handle notch.
    /// </summary>
    public static bool IsManyStepTable(
        BveVehicleStepParameterTable parameters, int handleNotchCount)
    {
        if (parameters == null || handleNotchCount <= 0) return false;
        return parameters.CurveCount > handleNotchCount + 3 &&
            MaximumRequiredNotchUp(parameters) > handleNotchCount + 2;
    }

    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
        double deltaTimeSeconds,
        out BveVehicleStepControlState next,
        out string diagnostic)
    {
        return TryAdvance(parameters, state, requestedHandleNotch, 0,
            deltaTimeSeconds, null, out next, out diagnostic);
    }

    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
        int handleNotchCount,
        double deltaTimeSeconds,
        out BveVehicleStepControlState next,
        out string diagnostic)
    {
        return TryAdvance(parameters, state, requestedHandleNotch,
            handleNotchCount, deltaTimeSeconds, null,
            out next, out diagnostic);
    }

    /// <summary>
    /// Advances with knowledge of the driving handle's notch count and,
    /// for many-step tables, the present motor current and current limit.
    /// </summary>
    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
        int handleNotchCount,
        double deltaTimeSeconds,
        BveVehicleStepAdvanceContext context,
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
            deltaTimeSeconds > 1.0 ||
            (context != null &&
                ((context.HasCurrent && !IsFinite(context.CurrentA)) ||
                 !IsFinite(context.CurrentLimitA) ||
                 context.CurrentLimitA < 0.0)))
        {
            diagnostic = "進段制御の入力または状態が不正です。";
            return false;
        }

        bool manyStep = IsManyStepTable(parameters, handleNotchCount);
        int internalNotch = requestedHandleNotch;
        if (manyStep)
        {
            double maximumRequiredNotch =
                MaximumRequiredNotchUp(parameters);
            internalNotch = (int)Math.Round(
                requestedHandleNotch * maximumRequiredNotch /
                handleNotchCount);
        }

        int direction = 0;
        string delayName = null;
        if (state.CurveIndex < parameters.CurveCount - 1 &&
            MeetsThreshold(parameters, "RequiredNotch_Up",
                state.CurveIndex, internalNotch) &&
            CurrentAllowsStepUp(context))
        {
            direction = 1;
            delayName = "StepDelay_Up";
        }
        else if (state.CurveIndex > 0 &&
            MeetsDownThreshold(parameters, state.CurveIndex, internalNotch))
        {
            direction = -1;
            delayName = "StepDelay_Down";
        }

        if (direction == 0)
        {
            next = CopyState(state, state.CurveIndex);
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

        if (manyStep && direction > 0 &&
            delay < MinimumManyStepIntervalSeconds)
            delay = MinimumManyStepIntervalSeconds;
        double elapsed = state.PendingDirection == direction
            ? state.PendingTimeSeconds : 0.0;
        elapsed += deltaTimeSeconds;
        if (delay <= elapsed + 1e-9)
        {
            next = CopyState(state, state.CurveIndex + direction);
            return true;
        }

        next = CopyState(state, state.CurveIndex);
        next.PendingDirection = direction;
        next.PendingTimeSeconds = elapsed;
        return true;
    }

    /// <summary>
    /// Resolves the current limit [A] for step-up gating and force
    /// limiting. Authored CurrentLimitingValue_Empty/Full (alias
    /// CutOffCurrent_Empty/Full) wins and is interpolated by load ratio.
    /// When the table leaves it at zero on a many-step power table, the
    /// plugin that owned the limit is absent, so estimate it from the
    /// highest curve's current plateau (the weak-field chopper limit in
    /// the 7300-series data): the plugin's own empty/load limits sit at
    /// roughly 0.66/0.77 of that plateau, and 0.70 (empty) reproduces
    /// the nominal 2.6 km/h/s starting acceleration in simulation.
    /// Returns 0 when no limit applies.
    /// </summary>
    public static double ResolveCurrentLimitA(
        BveVehicleStepParameterTable parameters,
        BveVehiclePerformanceTable currentTable,
        int curveIndex,
        int handleNotchCount,
        double loadCompensationRatio,
        bool estimateWhenUnset)
    {
        if (parameters == null || curveIndex < 0 ||
            curveIndex >= parameters.CurveCount ||
            !IsFinite(loadCompensationRatio))
            return 0.0;
        double ratio = loadCompensationRatio < 0.0 ? 0.0 :
            (loadCompensationRatio > 1.0 ? 1.0 : loadCompensationRatio);

        double empty;
        double full;
        bool hasEmpty = TryGetLimitValue(parameters,
            "CurrentLimitingValue_Empty", "CutOffCurrent_Empty",
            curveIndex, out empty);
        bool hasFull = TryGetLimitValue(parameters,
            "CurrentLimitingValue_Full", "CutOffCurrent_Full",
            curveIndex, out full);
        if (hasEmpty || hasFull)
        {
            if (!hasEmpty) empty = full;
            if (!hasFull) full = empty;
            return empty + (full - empty) * ratio;
        }

        if (!estimateWhenUnset ||
            !IsManyStepTable(parameters, handleNotchCount) ||
            currentTable == null || currentTable.CurveCount < 1 ||
            currentTable.Rows.Count == 0)
            return 0.0;

        int topCurve = currentTable.CurveCount - 1;
        double plateau = 0.0;
        for (int speed = 0; speed <= 90; speed += 5)
        {
            double value;
            string ignored;
            if (currentTable.TrySample(speed, topCurve,
                    out value, out ignored) &&
                IsFinite(value) && value > plateau && value < 900.0)
                plateau = value;
        }
        if (plateau <= 0.0) return 0.0;
        return plateau * (0.70 + 0.08 * ratio);
    }

    private static bool TryGetLimitValue(
        BveVehicleStepParameterTable parameters,
        string name, string alias, int curveIndex, out double value)
    {
        if (TryGetValue(parameters, name, curveIndex, out value) &&
            value > 0.0)
            return true;
        if (TryGetValue(parameters, alias, curveIndex, out value) &&
            value > 0.0)
            return true;
        value = 0.0;
        return false;
    }

    private static bool CurrentAllowsStepUp(
        BveVehicleStepAdvanceContext context)
    {
        // 限流進段: advance only once the motor current on the present
        // curve has fallen to the limit. Without current information
        // (legacy callers) the notch condition alone decides.
        return context == null || !context.HasCurrent ||
            context.CurrentLimitA <= 0.0 ||
            context.CurrentA <= context.CurrentLimitA;
    }

    private static BveVehicleStepControlState CopyState(
        BveVehicleStepControlState state, int curveIndex)
    {
        return new BveVehicleStepControlState
        {
            CurveIndex = curveIndex,
            AppliedCurrentA = state.AppliedCurrentA,
            HasAppliedCurrent = state.HasAppliedCurrent
        };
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

/// <summary>
/// Applies current limiting and jerk regulation to one sampled
/// performance-table force. BVE defines JerkRegulation_Up/Down as the
/// motor-current rate limit [A/s] (0 = unregulated) and the force during
/// jerk control as proportional to (current - no-load current); the same
/// proportionality approximates a chopper/VVVF current limit capping the
/// effective current. Table forces at or above
/// <see cref="SentinelForceN"/> are an "unlimited" sentinel authored for
/// plugin-side limiting, so they are first replaced by the caller's
/// adhesion-cap force per motor car.
/// </summary>
public static class BveVehicleCurrentRegulator
{
    public const double SentinelForceN = 999999.0;

    /// <summary>
    /// Returns the regulated force per motor car [N] and updates the
    /// jerk-ramp current carried in <paramref name="state"/>.
    /// <paramref name="currentLimitA"/> of 0 disables current limiting
    /// (jerk regulation still applies). The state is mutated only through
    /// its AppliedCurrent fields; callers pass the not-yet-committed next
    /// step state.
    /// </summary>
    public static double RegulateForceN(
        BveVehiclePerformanceSample sample,
        BveVehicleStepControlState state,
        double currentLimitA,
        double sentinelReplacementForceN,
        double deltaTimeSeconds)
    {
        if (sample == null || state == null) return 0.0;
        double force = sample.AppliedForceN;
        if (!IsFinite(force) || force < 0.0) return 0.0;
        if (force >= SentinelForceN)
            force = Math.Max(0.0, sentinelReplacementForceN);

        double targetCurrent = sample.AppliedCurrentA;
        double noLoadCurrent = sample.HasNoLoadCurrent
            ? sample.NoLoadCurrentA : 0.0;
        if (!IsFinite(targetCurrent) || !IsFinite(noLoadCurrent) ||
            targetCurrent <= noLoadCurrent)
        {
            // No usable current span (e.g. zero-force operating point):
            // keep the table force and park the ramp at the target.
            state.AppliedCurrentA = IsFinite(targetCurrent)
                ? targetCurrent : noLoadCurrent;
            state.HasAppliedCurrent = true;
            return force;
        }

        double effectiveTarget = targetCurrent;
        if (currentLimitA > 0.0 && targetCurrent > currentLimitA)
        {
            double span = targetCurrent - noLoadCurrent;
            double limitedSpan = Math.Max(0.0, currentLimitA - noLoadCurrent);
            force *= limitedSpan / span;
            effectiveTarget = Math.Max(noLoadCurrent, currentLimitA);
        }

        double jerkUp;
        if (!sample.TryGetStepParameter("JerkRegulation_Up", out jerkUp) &&
            !sample.TryGetStepParameter("JarkRegulation_Up", out jerkUp))
            jerkUp = 0.0;
        double jerkDown;
        if (!sample.TryGetStepParameter("JerkRegulation_Down", out jerkDown) &&
            !sample.TryGetStepParameter("JarkRegulation_Down", out jerkDown))
            jerkDown = 0.0;

        double applied = state.HasAppliedCurrent &&
                IsFinite(state.AppliedCurrentA)
            ? state.AppliedCurrentA : noLoadCurrent;
        if (effectiveTarget > applied)
        {
            applied = jerkUp > 0.0
                ? Math.Min(effectiveTarget,
                    applied + jerkUp * deltaTimeSeconds)
                : effectiveTarget;
        }
        else if (effectiveTarget < applied)
        {
            applied = jerkDown > 0.0
                ? Math.Max(effectiveTarget,
                    applied - jerkDown * deltaTimeSeconds)
                : effectiveTarget;
        }
        state.AppliedCurrentA = applied;
        state.HasAppliedCurrent = true;

        if (effectiveTarget <= noLoadCurrent) return 0.0;
        double ratio = (applied - noLoadCurrent) /
            (effectiveTarget - noLoadCurrent);
        if (ratio < 0.0) ratio = 0.0;
        if (ratio > 1.0) ratio = 1.0;
        return force * ratio;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
