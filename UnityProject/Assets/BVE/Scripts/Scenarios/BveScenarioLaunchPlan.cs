using System;
using System.Collections.Generic;

/// <summary>
/// A validated description of which scenario files should be handed to the
/// future route/vehicle loaders. Creating this object does not load or execute
/// any BVE data.
/// </summary>
[Serializable]
public sealed class BveScenarioLaunchPlan
{
    public string ScenarioPath;
    public string ScenarioTitle;
    public string RoutePath;
    public float RouteWeight;
    public string VehiclePath;
    public float VehicleWeight;
    public string PreviewImagePath;

    public bool HasVehicle
    {
        get { return !string.IsNullOrEmpty(VehiclePath); }
    }
}

/// <summary>
/// Result from BveScenarioLaunchPlanBuilder.
/// Success means a valid route candidate was selected; vehicle loading may
/// still be pending when the scenario has no vehicle candidate.
/// </summary>
public sealed class BveScenarioLaunchPlanResult
{
    public BveScenarioLaunchPlan Plan;
    public List<string> Diagnostics = new List<string>();

    public bool Success
    {
        get { return Plan != null && !string.IsNullOrEmpty(Plan.RoutePath); }
    }
}

/// <summary>
/// Builds a safe, explicit launch plan from catalog-resolved paths.
/// Candidate indexes refer to ResolvedRoutes and ResolvedVehicles respectively.
/// The builder performs no file I/O and does not parse route or vehicle formats.
/// </summary>
public static class BveScenarioLaunchPlanBuilder
{
    /// <summary>Returns a selectable Route candidate for UI availability checks.</summary>
    public static int GetDefaultRouteIndex(BveScenarioInfo scenario)
    {
        if (scenario == null || scenario.ResolvedRoutes == null)
            return -1;
        for (int i = 0; i < scenario.ResolvedRoutes.Count; i++)
        {
            BveResolvedReference route = scenario.ResolvedRoutes[i];
            if (route != null && route.Exists &&
                !string.IsNullOrWhiteSpace(route.ResolvedPath) &&
                IsSelectableWeight(route.Weight))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Returns the first usable Vehicle candidate for automatic scenario-card
    /// launch, skipping missing or invalid candidates. Returns -1 only when
    /// no usable candidate exists, allowing manual selection or route-only launch.
    /// </summary>
    public static int GetDefaultVehicleIndex(BveScenarioInfo scenario)
    {
        if (scenario == null || scenario.ResolvedVehicles == null)
            return -1;

        for (int i = 0; i < scenario.ResolvedVehicles.Count; i++)
        {
            BveResolvedReference vehicle = scenario.ResolvedVehicles[i];
            if (vehicle != null && vehicle.Exists &&
                !string.IsNullOrWhiteSpace(vehicle.ResolvedPath) &&
                IsSelectableWeight(vehicle.Weight))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Selects one available candidate using the BVE Scenario weighted-random rule.
    /// Every candidate is resolved and validated before this method is called;
    /// zero-weight entries are never selected.
    /// </summary>
    public static int GetWeightedRandomRouteIndex(BveScenarioInfo scenario, Random random)
    {
        return GetWeightedRandomIndex(
            scenario == null ? null : scenario.ResolvedRoutes, random);
    }

    public static int GetWeightedRandomVehicleIndex(BveScenarioInfo scenario, Random random)
    {
        return GetWeightedRandomIndex(
            scenario == null ? null : scenario.ResolvedVehicles, random);
    }

    /// <summary>
    /// Pure weighted selection helper. sample must be in [0, 1); this overload
    /// makes the probability boundaries straightforward to validate.
    /// </summary>
    public static int GetWeightedIndex(
        IList<BveResolvedReference> candidates, double sample)
    {
        if (candidates == null || double.IsNaN(sample) ||
            double.IsInfinity(sample) || sample < 0.0 || sample >= 1.0)
            return -1;

        double maxWeight = 0.0;
        for (int i = 0; i < candidates.Count; i++)
        {
            BveResolvedReference candidate = candidates[i];
            if (IsSelectable(candidate) && candidate.Weight > maxWeight)
                maxWeight = candidate.Weight;
        }
        if (maxWeight <= 0.0) return -1;

        double total = 0.0;
        for (int i = 0; i < candidates.Count; i++)
        {
            BveResolvedReference candidate = candidates[i];
            if (IsSelectable(candidate))
                total += candidate.Weight / maxWeight;
        }
        if (total <= 0.0 || double.IsNaN(total) || double.IsInfinity(total))
            return -1;

        double target = sample * total;
        double cumulative = 0.0;
        int lastPositive = -1;
        for (int i = 0; i < candidates.Count; i++)
        {
            BveResolvedReference candidate = candidates[i];
            if (!IsSelectable(candidate) || candidate.Weight <= 0f) continue;
            lastPositive = i;
            cumulative += candidate.Weight / maxWeight;
            if (target < cumulative) return i;
        }
        return lastPositive;
    }

    private static int GetWeightedRandomIndex(
        IList<BveResolvedReference> candidates, Random random)
    {
        if (random == null) return -1;
        return GetWeightedIndex(candidates, random.NextDouble());
    }

    private static bool IsSelectable(BveResolvedReference candidate)
    {
        return candidate != null && candidate.Exists &&
            !string.IsNullOrWhiteSpace(candidate.ResolvedPath) &&
            IsValidWeight(candidate.Weight);
    }

    private static bool IsSelectableWeight(float weight)
    {
        return !float.IsNaN(weight) && !float.IsInfinity(weight) && weight > 0f;
    }

    /// <param name="scenario">Scenario selected in the scenario list.</param>
    /// <param name="routeIndex">Selected route candidate index.</param>
    /// <param name="vehicleIndex">
    /// Selected vehicle candidate index, or -1 when no vehicle is selected.
    /// </param>
    public static BveScenarioLaunchPlanResult Build(
        BveScenarioInfo scenario, int routeIndex, int vehicleIndex)
    {
        var result = new BveScenarioLaunchPlanResult();

        if (scenario == null)
        {
            result.Diagnostics.Add("シナリオが選択されていません。");
            return result;
        }

        if (scenario.ResolvedRoutes == null ||
            routeIndex < 0 || routeIndex >= scenario.ResolvedRoutes.Count)
        {
            result.Diagnostics.Add("読み込む Route が選択されていないか、候補番号が不正です。");
            return result;
        }

        BveResolvedReference route = scenario.ResolvedRoutes[routeIndex];
        if (route == null || !route.Exists || string.IsNullOrWhiteSpace(route.ResolvedPath))
        {
            result.Diagnostics.Add(route != null && !string.IsNullOrEmpty(route.Diagnostic)
                ? route.Diagnostic
                : "選択した Route の参照先が存在しません。");
            return result;
        }
        if (!IsSelectableWeight(route.Weight))
        {
            result.Diagnostics.Add("選択した Route の重みが不正です。");
            return result;
        }

        if (vehicleIndex < -1)
        {
            result.Diagnostics.Add("Vehicle の候補番号が不正です。");
            return result;
        }

        BveResolvedReference vehicle = null;
        if (vehicleIndex >= 0)
        {
            if (scenario.ResolvedVehicles == null ||
                vehicleIndex >= scenario.ResolvedVehicles.Count)
            {
                result.Diagnostics.Add("Vehicle の候補番号が不正です。");
                return result;
            }

            vehicle = scenario.ResolvedVehicles[vehicleIndex];
            if (vehicle == null || !vehicle.Exists ||
                string.IsNullOrWhiteSpace(vehicle.ResolvedPath))
            {
                result.Diagnostics.Add(vehicle != null && !string.IsNullOrEmpty(vehicle.Diagnostic)
                    ? vehicle.Diagnostic
                    : "選択した Vehicle の参照先が存在しません。");
                return result;
            }
            if (!IsSelectableWeight(vehicle.Weight))
            {
                result.Diagnostics.Add("選択した Vehicle の重みが不正です。");
                return result;
            }
        }
        else if (scenario.ResolvedVehicles != null && scenario.ResolvedVehicles.Count > 0)
        {
            result.Diagnostics.Add("Vehicle は未選択です。Route の読み込み準備のみ完了しています。");
        }
        else
        {
            result.Diagnostics.Add("シナリオに Vehicle 候補がありません。車両を別途選択する必要があります。");
        }

        result.Plan = new BveScenarioLaunchPlan
        {
            ScenarioPath = scenario.SourceName ?? string.Empty,
            ScenarioTitle = string.IsNullOrWhiteSpace(scenario.Title)
                ? scenario.SourceName ?? string.Empty
                : scenario.Title,
            RoutePath = route.ResolvedPath,
            RouteWeight = route.Weight,
            VehiclePath = vehicle == null ? string.Empty : vehicle.ResolvedPath,
            VehicleWeight = vehicle == null ? 0f : vehicle.Weight,
            PreviewImagePath = scenario.ResolvedImagePath ?? string.Empty
        };

        return result;
    }

    private static bool IsValidWeight(float weight)
    {
        return !float.IsNaN(weight) && !float.IsInfinity(weight) && weight >= 0f;
    }
}
