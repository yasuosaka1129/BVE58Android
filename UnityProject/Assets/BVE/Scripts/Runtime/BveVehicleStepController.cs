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
    /// <summary>
    /// A re-application at speed is pending its first powered step, on
    /// which the applied current is re-established promptly instead of
    /// ramping from no-load at the starting jerk rate.
    /// </summary>
    public bool ReapplyBoostPending;
    /// <summary>
    /// The many-step re-application jump to the highest in-limit step
    /// still has to happen. Separate from the boost flag, which stays
    /// set while the step climbs: jumping every step would pin the
    /// curve at the jump target and block further step-up.
    /// </summary>
    public bool ReapplyJumpPending;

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
            BreakerDelayRemainingSeconds = BreakerDelayRemainingSeconds,
            ReapplyBoostPending = ReapplyBoostPending,
            ReapplyJumpPending = ReapplyJumpPending
        };
    }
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

    /// <summary>
    /// True for a chopper / resistance brake table whose curves are
    /// control steps driven by the absent ATS plugin. Unlike the power
    /// tables, RequiredNotch_Up does not reveal them: the Hankyu
    /// 5300-series authors 2 on every one of its 14 brake curves, so
    /// the raw handle notch satisfied every step-up threshold and any
    /// notch from B2 climbed to the top curve (about 7 km/h/s of
    /// electric brake alone on device, 2026-12-27 report). The curve
    /// count far beyond the handle notch count is the reliable sign.
    /// </summary>
    public static bool IsPluginStepBrakeTable(
        BveVehicleStepParameterTable parameters, int handleNotchCount)
    {
        if (parameters == null || handleNotchCount <= 0) return false;
        return parameters.CurveCount > handleNotchCount + 2;
    }

    /// <summary>
    /// Highest curve a brake handle notch may reach on a plugin-step
    /// brake table: the handle maps proportionally across the control
    /// steps, so each notch stages the electric brake instead of every
    /// notch reaching the top curve.
    /// </summary>
    public static int ResolvePluginStepBrakeCeilingCurve(
        int curveCount, int requestedHandleNotch, int handleNotchCount)
    {
        if (curveCount < 1 || handleNotchCount <= 0 ||
            requestedHandleNotch <= 0)
            return 0;
        int notch = Math.Min(requestedHandleNotch, handleNotchCount);
        int ceiling = (int)Math.Round(
            (double)notch / handleNotchCount * (curveCount - 1));
        return Math.Max(0, Math.Min(curveCount - 1, ceiling));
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
        return TryAdvance(parameters, state, requestedHandleNotch,
            handleNotchCount, deltaTimeSeconds, context, false,
            out next, out diagnostic);
    }

    /// <summary>
    /// Advances with the plugin-step brake mapping: RequiredNotch
    /// thresholds are ignored (the plugin owned them) and the curve is
    /// held at or below the handle notch's proportional ceiling,
    /// stepping down toward it when the notch is reduced. Current-limit
    /// gating still applies to step-up.
    /// </summary>
    public static bool TryAdvance(
        BveVehicleStepParameterTable parameters,
        BveVehicleStepControlState state,
        int requestedHandleNotch,
        int handleNotchCount,
        double deltaTimeSeconds,
        BveVehicleStepAdvanceContext context,
        bool pluginStepBrakeMapping,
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
        if (pluginStepBrakeMapping)
        {
            int ceiling = ResolvePluginStepBrakeCeilingCurve(
                parameters.CurveCount, requestedHandleNotch,
                handleNotchCount);
            if (state.CurveIndex < ceiling &&
                CurrentAllowsStepUp(context))
            {
                direction = 1;
                delayName = "StepDelay_Up";
            }
            else if (state.CurveIndex > ceiling)
            {
                direction = -1;
                delayName = "StepDelay_Down";
            }
        }
        else if (state.CurveIndex < parameters.CurveCount - 1 &&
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
            // Plugin-step brake packs may omit a StepDelay row entirely;
            // the plugin paced the steps, so step without delay.
            if (!pluginStepBrakeMapping)
            {
                diagnostic = delayName + " が現在の特性曲線に定義されていません。";
                return false;
            }
            delay = 0.0;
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
    /// Highest internal curve index a handle notch may reach, using the
    /// same proportional mapping TryAdvance applies on many-step tables.
    /// Used to re-apply at speed without overshooting the notch.
    /// </summary>
    public static int ResolveInternalNotchCeiling(
        BveVehicleStepParameterTable parameters,
        int requestedHandleNotch,
        int handleNotchCount)
    {
        if (parameters == null || parameters.CurveCount < 1)
            return 0;
        int internalNotch = requestedHandleNotch;
        if (IsManyStepTable(parameters, handleNotchCount) &&
            handleNotchCount > 0)
        {
            internalNotch = (int)Math.Round(
                requestedHandleNotch * MaximumRequiredNotchUp(parameters) /
                handleNotchCount);
        }
        // The internal notch is compared against RequiredNotch_Up, not
        // used as a curve index: stepping up from curve c requires
        // RequiredNotch_Up[c] <= internalNotch, so the reachable ceiling
        // is the first curve whose requirement exceeds it (or the last
        // curve). Treating the internal notch as a curve index capped
        // re-application several steps low on tables whose requirements
        // start above 1 (Hankyu 7000/8200 series).
        for (int curve = 0; curve < parameters.CurveCount; curve++)
        {
            double required;
            if (TryGetValue(parameters, "RequiredNotch_Up", curve,
                    out required) && required > internalNotch)
                return curve;
        }
        return parameters.CurveCount - 1;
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

    /// <summary>
    /// Nominal starting acceleration [km/h/s] the estimated current
    /// limit is calibrated to. Hankyu many-step stock is rated around
    /// 2.5-2.8 km/h/s; calibrating the limit so the table force at the
    /// limit produces this acceleration (instead of a fixed fraction of
    /// the top curve's current plateau) lands every measured formation
    /// within a few percent of its rating.
    /// </summary>
    public const double EstimatedLimitTargetAccelerationKmhPerSecond = 2.55;

    /// <summary>
    /// Resolves the current limit with the force table and consist mass
    /// available. Authored limits still win. When the table leaves the
    /// limit to the absent plugin, estimate it from the effective-current
    /// force relation: sample every curve at a reference speed, subtract
    /// the no-load current, and find the current at which the per-motorcar
    /// force equals the force needed for the nominal starting
    /// acceleration. The old plateau x 0.70 estimate was only right for
    /// the 7300 series: it left 6000/5300/6300-series acceleration stuck
    /// at the adhesion cap (~3.04 km/h/s) and 7000/8200-series roughly
    /// 25% weak, because the plateau-to-limit ratio depends on the
    /// motorcar ratio and on how each author scaled current against
    /// force. Falls back to the plateau estimate when the force relation
    /// cannot be sampled.
    /// </summary>
    public static double ResolveCurrentLimitA(
        BveVehicleStepParameterTable parameters,
        BveVehiclePerformanceTable currentTable,
        BveVehiclePerformanceTable forceTable,
        BveVehiclePerformanceTable noLoadCurrentTable,
        int curveIndex,
        int handleNotchCount,
        double loadCompensationRatio,
        bool estimateWhenUnset,
        double consistMassKg,
        int motorcarCount)
    {
        double authored = ResolveCurrentLimitA(parameters, currentTable,
            curveIndex, handleNotchCount, loadCompensationRatio, false);
        if (authored > 0.0)
            return authored;
        if (!estimateWhenUnset ||
            !IsManyStepTable(parameters, handleNotchCount) ||
            currentTable == null || forceTable == null ||
            currentTable.CurveCount < 1 ||
            forceTable.CurveCount != currentTable.CurveCount ||
            !(consistMassKg > 0.0) || motorcarCount < 1 ||
            double.IsNaN(consistMassKg) || double.IsInfinity(consistMassKg))
        {
            return ResolveCurrentLimitA(parameters, currentTable,
                curveIndex, handleNotchCount, loadCompensationRatio,
                estimateWhenUnset);
        }

        double ratio = loadCompensationRatio < 0.0 ? 0.0 :
            (loadCompensationRatio > 1.0 ? 1.0 : loadCompensationRatio);
        // Full-load limit sits above the empty limit; the authored
        // 7300-series plugin values scale by roughly 0.77/0.66.
        double loadScale = 1.0 + 0.17 * ratio;
        double neededForcePerMotorcarN =
            EstimatedLimitTargetAccelerationKmhPerSecond / 3.6 *
            consistMassKg / motorcarCount;

        // Force as a function of effective current (current minus
        // no-load) across all curves at a reference speed. Sentinel
        // force/current values authored for plugin limiting are excluded.
        const double referenceSpeedKph = 20.0;
        var points = new System.Collections.Generic.List<double[]>();
        for (int curve = 0; curve < forceTable.CurveCount; curve++)
        {
            double force, current, noLoad = 0.0;
            string ignored;
            if (!forceTable.TrySample(referenceSpeedKph, curve,
                    out force, out ignored) ||
                !currentTable.TrySample(referenceSpeedKph, curve,
                    out current, out ignored))
                continue;
            if (noLoadCurrentTable != null &&
                noLoadCurrentTable.CurveCount == forceTable.CurveCount)
                noLoadCurrentTable.TrySample(referenceSpeedKph, curve,
                    out noLoad, out ignored);
            if (!IsFinite(force) || !IsFinite(current) || !IsFinite(noLoad) ||
                force < 1000.0 || force >= 300000.0 ||
                current <= 0.0 || current >= 900.0 ||
                current - noLoad <= 0.0)
                continue;
            points.Add(new[] { force, current - noLoad, noLoad });
        }
        if (points.Count < 2)
        {
            return ResolveCurrentLimitA(parameters, currentTable,
                curveIndex, handleNotchCount, loadCompensationRatio,
                estimateWhenUnset) * loadScale;
        }
        points.Sort(delegate(double[] a, double[] b)
        {
            return a[0].CompareTo(b[0]);
        });
        for (int i = 1; i < points.Count; i++)
        {
            if (neededForcePerMotorcarN > points[i][0])
                continue;
            double[] a = points[i - 1];
            double[] b = points[i];
            double span = b[0] - a[0];
            double t = span > 0.0
                ? (neededForcePerMotorcarN - a[0]) / span : 0.0;
            t = Math.Max(0.0, Math.Min(1.0, t));
            double effectiveCurrent = a[1] + (b[1] - a[1]) * t;
            double noLoad = a[2] + (b[2] - a[2]) * t;
            return (effectiveCurrent + noLoad) * loadScale;
        }
        // Needed force beyond every sampled curve: use the highest
        // sampled current rather than the plateau fraction.
        double[] last = points[points.Count - 1];
        return (last[1] + last[2]) * loadScale;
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
