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
    /// <summary>Handle notch requested on the previous step.</summary>
    public int LastRequestedNotch;
    public bool HasRequestedNotch;
    /// <summary>Seconds since the handle notch last went to zero.</summary>
    public double CoastTimeSeconds;
    /// <summary>Curve index held when coasting began.</summary>
    public int CurveIndexAtCoastStart;
    /// <summary>Regulated force per motor car on the last powered step.</summary>
    public double LastRegulatedForcePerMotorcarN;
    /// <summary>Applied current / force captured when coasting began,
    /// for the CurrentReducingTime decay.</summary>
    public double CoastStartCurrentA;
    public double CoastStartForcePerMotorcarN;
    /// <summary>Remaining BreakerDelay_On after a re-application.</summary>
    public double BreakerDelayRemainingSeconds;

    public BveVehicleStepControlState Clone()
    {
        return new BveVehicleStepControlState
        {
            CurveIndex = CurveIndex,
            PendingDirection = PendingDirection,
            PendingTimeSeconds = PendingTimeSeconds,
            AppliedCurrentA = AppliedCurrentA,
            HasAppliedCurrent = HasAppliedCurrent,
            LastRequestedNotch = LastRequestedNotch,
            HasRequestedNotch = HasRequestedNotch,
            CoastTimeSeconds = CoastTimeSeconds,
            CurveIndexAtCoastStart = CurveIndexAtCoastStart,
            LastRegulatedForcePerMotorcarN = LastRegulatedForcePerMotorcarN,
            CoastStartCurrentA = CoastStartCurrentA,
            CoastStartForcePerMotorcarN = CoastStartForcePerMotorcarN,
            BreakerDelayRemainingSeconds = BreakerDelayRemainingSeconds
        };
    }
}

/// <summary>
/// Extra conditions for one step-advance evaluation, all sourced from
/// the scenario files. A zero <see cref="CurrentLimitA"/> disables
/// current-limit gating: CurrentLimitingValue = 0 in Params.csv means
/// no authored limit, and no estimated limit is substituted
/// (2026-12-28 instruction).
/// </summary>
public sealed class BveVehicleStepAdvanceContext
{
    /// <summary>Motor current [A] sampled on the currently selected curve.</summary>
    public double CurrentA;
    public bool HasCurrent;
    /// <summary>Step up only while CurrentA is at or below this limit [A].</summary>
    public double CurrentLimitA;
    /// <summary>
    /// Internal-notch ceiling from FWCHParam.txt Step.* for the present
    /// handle notch; -1 when no plugin configuration applies, in which
    /// case RequiredNotch thresholds compare against the handle notch
    /// exactly as authored (RC_*.csv authors them in handle units).
    /// </summary>
    public int InternalNotchCeiling = -1;
    /// <summary>
    /// Step-delay override [s] from FWCHParam.txt
    /// TimeConstant.StepUp; negative uses the authored StepDelay row.
    /// </summary>
    public double StepDelayOverrideSeconds = -1.0;
}

/// <summary>
/// Advances one performance curve when the requested notch satisfies
/// RequiredNotch_Up/Down for the active curve for the authored
/// StepDelay, gated by the authored current limit (限流進段).
///
/// The previous proportional handle-to-internal-notch mapping, minimum
/// 0.33 s step interval, plugin-step brake ceiling and estimated
/// current limits are removed: where a plugin owned those values, its
/// configuration file (RC_*.csv/ini, FWCHParam.txt) is read instead,
/// and where no configuration can be read the Params.csv values are
/// used exactly as authored.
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
        return TryAdvance(parameters, state, requestedHandleNotch,
            deltaTimeSeconds, null, out next, out diagnostic);
    }

    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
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
                 context.CurrentLimitA < 0.0 ||
                 !IsFinite(context.StepDelayOverrideSeconds))))
        {
            diagnostic = "進段制御の入力または状態が不正です。";
            return false;
        }

        int effectiveNotch = context != null &&
                context.InternalNotchCeiling >= 0
            ? context.InternalNotchCeiling : requestedHandleNotch;

        int direction = 0;
        string delayName = null;
        if (state.CurveIndex < parameters.CurveCount - 1 &&
            MeetsThreshold(parameters, "RequiredNotch_Up",
                state.CurveIndex, effectiveNotch) &&
            CurrentAllowsStepUp(context))
        {
            direction = 1;
            delayName = "StepDelay_Up";
        }
        else if (state.CurveIndex > 0 &&
            MeetsDownThreshold(parameters, state.CurveIndex, effectiveNotch))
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
        if (context != null && context.StepDelayOverrideSeconds >= 0.0 &&
            direction > 0)
        {
            delay = context.StepDelayOverrideSeconds;
        }
        else if (!TryGetValue(parameters, delayName, state.CurveIndex,
                out delay))
        {
            // A missing StepDelay row means the pack authors no delay;
            // step without one instead of inventing a pacing value.
            delay = 0.0;
        }
        if (delay < 0.0)
        {
            diagnostic = delayName + " に負の値は指定できません。";
            return false;
        }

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
    /// Highest curve reachable with the given effective notch: stepping
    /// up from curve c requires RequiredNotch_Up[c] &lt;= notch, so the
    /// ceiling is the first curve whose requirement exceeds it (or the
    /// last curve).
    /// </summary>
    public static int ResolveInternalNotchCeiling(
        BveVehicleStepParameterTable parameters, int effectiveNotch)
    {
        if (parameters == null || parameters.CurveCount < 1)
            return 0;
        for (int curve = 0; curve < parameters.CurveCount; curve++)
        {
            double required;
            if (TryGetValue(parameters, "RequiredNotch_Up", curve,
                    out required) && required > effectiveNotch)
                return curve;
        }
        return parameters.CurveCount - 1;
    }

    /// <summary>
    /// Resolves the authored current limit [A] for a curve:
    /// CurrentLimitingValue_Empty/Full (alias CutOffCurrent_*) from
    /// Params.csv or the RC plugin table, interpolated by load ratio.
    /// Returns 0 when the file authors no limit; 0 means unlimited and
    /// is never replaced by an estimate.
    /// </summary>
    public static double ResolveCurrentLimitA(
        BveVehicleStepParameterTable parameters,
        int curveIndex,
        double loadCompensationRatio)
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
        if (!hasEmpty && !hasFull)
            return 0.0;
        if (!hasEmpty) empty = full;
        if (!hasFull) full = empty;
        return empty + (full - empty) * ratio;
    }

    /// <summary>
    /// Force per motor car [N] at a given current, linearly
    /// interpolated between the authored Force/Current curve points at
    /// this speed. Used only when the selected curve authors the
    /// sentinel force (see BveVehicleCurrentRegulator): the sentinel
    /// itself is never applied as a force, and the value at the
    /// authored current limit is taken from the table's own
    /// force-current relation. Returns 0 when it cannot be bracketed.
    /// </summary>
    public static double ForceAtCurrentA(
        BveVehiclePerformanceTable forceTable,
        BveVehiclePerformanceTable currentTable,
        double speedKph,
        double currentA)
    {
        if (forceTable == null || currentTable == null ||
            forceTable.CurveCount < 1 ||
            forceTable.CurveCount != currentTable.CurveCount ||
            !(currentA > 0.0) || !IsFinite(speedKph))
            return 0.0;
        double bestBelowCurrent = -1.0;
        double bestBelowForce = 0.0;
        double bestAboveCurrent = double.MaxValue;
        double bestAboveForce = 0.0;
        for (int curve = 0; curve < forceTable.CurveCount; curve++)
        {
            double force, current;
            string ignored;
            if (!forceTable.TrySample(speedKph, curve, out force, out ignored) ||
                !currentTable.TrySample(speedKph, curve, out current, out ignored))
                continue;
            if (!IsFinite(force) || !IsFinite(current) ||
                force < 0.0 || force >= BveVehicleCurrentRegulator.SentinelForceN ||
                current <= 0.0)
                continue;
            if (current <= currentA && current > bestBelowCurrent)
            {
                bestBelowCurrent = current;
                bestBelowForce = force;
            }
            if (current >= currentA && current < bestAboveCurrent)
            {
                bestAboveCurrent = current;
                bestAboveForce = force;
            }
        }
        if (bestBelowCurrent < 0.0)
            return 0.0;
        if (bestAboveCurrent == double.MaxValue ||
            bestAboveCurrent <= bestBelowCurrent)
            return bestBelowForce;
        double ratio = (currentA - bestBelowCurrent) /
            (bestAboveCurrent - bestBelowCurrent);
        return bestBelowForce + (bestAboveForce - bestBelowForce) * ratio;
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
        // curve has fallen to the authored limit. No authored limit
        // (0) means no gating.
        return context == null || !context.HasCurrent ||
            context.CurrentLimitA <= 0.0 ||
            context.CurrentA <= context.CurrentLimitA;
    }

    private static BveVehicleStepControlState CopyState(
        BveVehicleStepControlState state, int curveIndex)
    {
        BveVehicleStepControlState copy = state.Clone();
        copy.CurveIndex = curveIndex;
        copy.PendingDirection = 0;
        copy.PendingTimeSeconds = 0.0;
        return copy;
    }

    /// <summary>
    /// Reads one step-parameter value (ResetTime, BreakerDelay_On,
    /// CurrentReducingTime, ...) for a curve. Returns false when the row
    /// is absent, which real packs do for parameters they leave at the
    /// BVE default.
    /// </summary>
    public static bool TryGetStepParameterValue(
        BveVehicleStepParameterTable parameters,
        string name,
        int curveIndex,
        out double value)
    {
        value = 0.0;
        return parameters != null &&
            TryGetValue(parameters, name, curveIndex, out value);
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
/// proportionality applies an authored current limit capping the
/// effective current.
///
/// Table forces at or above <see cref="SentinelForceN"/> are an
/// "unlimited" sentinel authored for plugin-side limiting. The sentinel
/// is never applied as a force (that would run away, and replacing it
/// with an adhesion estimate is equally invented): the caller passes
/// the force at the authored current limit interpolated from the
/// table's own force-current relation
/// (BveVehicleStepController.ForceAtCurrentA), or 0 when no authored
/// limit exists, in which case the sentinel curve contributes no force.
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
        double sentinelForceAtLimitN,
        double deltaTimeSeconds)
    {
        if (sample == null || state == null) return 0.0;
        double force = sample.AppliedForceN;
        if (!IsFinite(force) || force < 0.0) return 0.0;
        bool sentinel = force >= SentinelForceN;
        if (sentinel)
        {
            if (!(sentinelForceAtLimitN > 0.0) ||
                !IsFinite(sentinelForceAtLimitN))
                return 0.0;
            force = sentinelForceAtLimitN;
        }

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
        if (!sentinel && currentLimitA > 0.0 && targetCurrent > currentLimitA)
        {
            double span = targetCurrent - noLoadCurrent;
            double limitedSpan = Math.Max(0.0, currentLimitA - noLoadCurrent);
            force *= limitedSpan / span;
            effectiveTarget = Math.Max(noLoadCurrent, currentLimitA);
        }
        else if (sentinel && currentLimitA > 0.0)
        {
            // Force is already the table value at the limit current.
            effectiveTarget = Math.Max(noLoadCurrent,
                Math.Min(targetCurrent, currentLimitA));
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
