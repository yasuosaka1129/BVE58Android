using System;

/// <summary>
/// A sampled set of BVE performance values at one speed and one explicitly
/// selected curve. Curve selection remains the responsibility of step control.
/// </summary>
public sealed class BveVehiclePerformanceSample
{
    public string Section;
    public double SpeedKph;
    public int CurveIndex;
    public double TractiveOrBrakeForceN;
    public double AppliedForceN;
    public double MotorCurrentA;
    public bool HasMaximumForce;
    public double MaximumForceN;
    public bool HasMaximumCurrent;
    public double MaximumCurrentA;
    public bool HasNoLoadCurrent;
    public double NoLoadCurrentA;
    public BveVehicleStepParameterTable StepParameters;

    public bool TryGetStepParameter(string name, out double value)
    {
        value = 0.0;
        if (StepParameters == null || string.IsNullOrEmpty(name)) return false;
        BveVehicleStepParameterRow row;
        if (!StepParameters.Rows.TryGetValue(name, out row) ||
            row.Values == null || CurveIndex < 0 || CurveIndex >= row.Values.Length)
            return false;
        value = row.Values[CurveIndex];
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

/// <summary>
/// Samples parsed BVE force/current tables at a requested speed. The caller
/// supplies the selected curve index; this class does not guess notch mapping.
/// </summary>
public static class BveVehiclePerformanceEvaluator
{
    public static bool TryEvaluate(
        BveVehiclePerformanceLoader.Result performance,
        string section,
        double speedKph,
        int curveIndex,
        out BveVehiclePerformanceSample sample,
        out string diagnostic)
    {
        sample = null;
        diagnostic = string.Empty;
        if (performance == null ||
            (!string.Equals(section, "Power", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(section, "Brake", StringComparison.OrdinalIgnoreCase)) ||
            double.IsNaN(speedKph) || double.IsInfinity(speedKph) ||
            speedKph < 0.0 || curveIndex < 0)
        {
            diagnostic = "車両性能の評価条件が不正です。";
            return false;
        }

        string normalizedSection = section.Equals("Power", StringComparison.OrdinalIgnoreCase)
            ? "Power" : "Brake";
        BveVehiclePerformanceTable force;
        BveVehiclePerformanceTable current;
        if (!performance.Tables.TryGetValue(normalizedSection + ".Force", out force) ||
            !performance.Tables.TryGetValue(normalizedSection + ".Current", out current))
        {
            diagnostic = "[" + normalizedSection + "] Force または Current テーブルがありません。";
            return false;
        }
        if (force.CurveCount != current.CurveCount || curveIndex >= force.CurveCount)
        {
            diagnostic = "[" + normalizedSection + "] 特性曲線の番号または列数が不正です。";
            return false;
        }

        double forceValue;
        double currentValue;
        string tableDiagnostic = string.Empty;
        if (!force.TrySample(speedKph, curveIndex, out forceValue, out tableDiagnostic))
        {
            diagnostic = "Force: " + tableDiagnostic;
            return false;
        }
        if (!current.TrySample(speedKph, curveIndex, out currentValue, out tableDiagnostic))
        {
            diagnostic = "Current: " + tableDiagnostic;
            return false;
        }

        var value = new BveVehiclePerformanceSample
        {
            Section = normalizedSection,
            SpeedKph = speedKph,
            CurveIndex = curveIndex,
            TractiveOrBrakeForceN = forceValue,
            AppliedForceN = forceValue,
            MotorCurrentA = currentValue
        };

        BveVehiclePerformanceTable optional;
        if (performance.Tables.TryGetValue(normalizedSection + ".MaxForce", out optional))
        {
            if (optional.CurveCount != force.CurveCount)
            {
                diagnostic = "MaxForce の特性曲線数が一致しません。";
                return false;
            }
            if (!optional.TrySample(speedKph, curveIndex, out value.MaximumForceN, out tableDiagnostic))
            {
                diagnostic = "MaxForce: " + tableDiagnostic;
                return false;
            }
            if (value.MaximumForceN < 0.0)
            {
                diagnostic = "MaxForce に負の値が含まれています。";
                return false;
            }
            value.HasMaximumForce = true;
            // MaxForce is an upper bound; preserve the source Force sample
            // separately for diagnostics and apply the bounded value to motion.
            value.AppliedForceN = Math.Min(value.TractiveOrBrakeForceN,
                value.MaximumForceN);
        }
        if (performance.Tables.TryGetValue(normalizedSection + ".MaxCurrent", out optional))
        {
            if (optional.CurveCount != force.CurveCount)
            {
                diagnostic = "MaxCurrent の特性曲線数が一致しません。";
                return false;
            }
            if (!optional.TrySample(speedKph, curveIndex, out value.MaximumCurrentA, out tableDiagnostic))
            {
                diagnostic = "MaxCurrent: " + tableDiagnostic;
                return false;
            }
            value.HasMaximumCurrent = true;
        }
        if (performance.Tables.TryGetValue(normalizedSection + ".NoLoadCurrent", out optional))
        {
            if (optional.CurveCount != force.CurveCount)
            {
                diagnostic = "NoLoadCurrent の特性曲線数が一致しません。";
                return false;
            }
            if (!optional.TrySample(speedKph, curveIndex, out value.NoLoadCurrentA, out tableDiagnostic))
            {
                diagnostic = "NoLoadCurrent: " + tableDiagnostic;
                return false;
            }
            value.HasNoLoadCurrent = true;
        }

        performance.StepParameters.TryGetValue(
            normalizedSection + ".Params", out value.StepParameters);
        if (value.StepParameters != null &&
            value.StepParameters.CurveCount != force.CurveCount)
        {
            diagnostic = "Params と Force の特性曲線数が一致しません。";
            return false;
        }

        sample = value;
        return true;
    }
}
