using System;
using System.Collections.Generic;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

/// <summary>
/// Application-level session for browsing Scenarios and opening a selected
/// scenario in the Unity world. UI code supplies the selected indexes; this
/// class owns the catalog/tree/launch sequence so Android and test adapters
/// follow the same path.
/// </summary>
public sealed class BveScenarioSession
{
    private IBveScenarioTree scenarioTree;
    private readonly List<BveScenarioInfo> scenarios = new List<BveScenarioInfo>();
    private readonly List<BveVehicleCatalogEntry> vehicleFiles =
        new List<BveVehicleCatalogEntry>();
    private readonly List<string> scenarioCatalogDiagnostics =
        new List<string>();
    private readonly List<string> vehicleCatalogDiagnostics =
        new List<string>();
    private readonly BveVehiclePickerModel vehiclePicker =
        new BveVehiclePickerModel();

    /// <summary>Vehicle.txt files available for manual selection.</summary>
    public IList<BveVehicleCatalogEntry> VehicleFiles
    {
        get { return vehicleFiles.AsReadOnly(); }
    }

    /// <summary>Selection and filtering state ready for a Unity vehicle picker UI.</summary>
    public BveVehiclePickerModel VehiclePicker
    {
        get { return vehiclePicker; }
    }

    public IList<string> ScenarioCatalogDiagnostics
    {
        get { return scenarioCatalogDiagnostics.AsReadOnly(); }
    }

    public IList<string> VehicleCatalogDiagnostics
    {
        get { return vehicleCatalogDiagnostics.AsReadOnly(); }
    }

    public IList<BveScenarioInfo> Scenarios
    {
        get { return scenarios.AsReadOnly(); }
    }

    public bool IsAttached
    {
        get { return scenarioTree != null; }
    }

    /// <summary>Read-only tree used by the selected route and vehicle loaders.</summary>
    public IBveScenarioTree AttachedTree
    {
        get { return scenarioTree; }
    }

    public void AttachTree(IBveScenarioTree tree)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        scenarioTree = tree;
        scenarios.Clear();
        vehicleFiles.Clear();
        scenarioCatalogDiagnostics.Clear();
        vehicleCatalogDiagnostics.Clear();
        vehiclePicker.SetEntries(null);
    }


    /// <summary>
    /// Attaches a SAF tree URI only when Android confirms that this app already
    /// holds persisted read permission for that exact URI. The folder-picker
    /// flow must call takePersistableUriPermission before invoking this method.
    /// </summary>
    public void AttachPersistedAndroidTreeUri(string treeUriString)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (string.IsNullOrWhiteSpace(treeUriString))
            throw new ArgumentException("SAF Tree URI が空です。", nameof(treeUriString));

        AndroidJavaObject activity = null;
        AndroidJavaObject resolver = null;
        AndroidJavaObject permissions = null;
        AndroidJavaClass uriClass = null;
        AndroidJavaObject requestedUri = null;
        try
        {
            activity = GetCurrentActivity();
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            permissions = resolver.Call<AndroidJavaObject>("getPersistedUriPermissions");
            uriClass = new AndroidJavaClass("android.net.Uri");
            requestedUri = uriClass.CallStatic<AndroidJavaObject>("parse", treeUriString);

            bool found = false;
            int count = permissions.Call<int>("size");
            for (int i = 0; i < count; i++)
            {
                AndroidJavaObject permission = null;
                AndroidJavaObject grantedUri = null;
                try
                {
                    permission = permissions.Call<AndroidJavaObject>("get", i);
                    if (permission == null ||
                        !permission.Call<bool>("isReadPermission"))
                        continue;

                    grantedUri = permission.Call<AndroidJavaObject>("getUri");
                    if (grantedUri == null) continue;
                    bool sameUri = requestedUri.Call<bool>("equals", grantedUri);
                    if (sameUri)
                    {
                        found = true;
                        break;
                    }
                }
                finally
                {
                    if (grantedUri != null) grantedUri.Dispose();
                    if (permission != null) permission.Dispose();
                }
            }

            if (!found)
                throw new UnauthorizedAccessException(
                    "この Scenarios フォルダーへの永続的な読み取り権限がありません。フォルダーを選び直してください。");

            AttachTree(new BveAndroidSafScenarioTree(treeUriString));
        }
        catch (AndroidJavaException ex)
        {
            throw new InvalidOperationException(
                "Android の Scenarios フォルダー権限を確認できませんでした。", ex);
        }
        finally
        {
            if (requestedUri != null) requestedUri.Dispose();
            if (uriClass != null) uriClass.Dispose();
            if (permissions != null) permissions.Dispose();
            if (resolver != null) resolver.Dispose();
            if (activity != null) activity.Dispose();
        }
#else
        throw new PlatformNotSupportedException(
            "SAF Tree URI の権限確認は Android Player 上でのみ利用できます。");
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private static AndroidJavaObject GetCurrentActivity()
    {
        using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayerForGameActivity"))
            return unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
    }
#endif

    public void DetachTree()
    {
        scenarioTree = null;
        scenarios.Clear();
        vehicleFiles.Clear();
        scenarioCatalogDiagnostics.Clear();
        vehicleCatalogDiagnostics.Clear();
        vehiclePicker.SetEntries(null);
    }

    public List<BveScenarioInfo> RefreshCatalog()
    {
        if (scenarioTree == null)
            throw new InvalidOperationException("Scenarios フォルダーが選択されていません。");

        scenarioCatalogDiagnostics.Clear();
        List<BveScenarioInfo> scanned =
            BveScenarioCatalog.Scan(scenarioTree, scenarioCatalogDiagnostics);
        scenarios.Clear();
        scenarios.AddRange(scanned);
        RefreshVehicleCatalog();
        FilterSelectableScenarios();
        return new List<BveScenarioInfo>(scenarios);
    }

    /// <summary>Publishes the result of an incremental UI-driven catalog scan.</summary>
    public void ApplyScenarioCatalogResults(
        IList<BveScenarioInfo> scanned, IList<string> diagnostics)
    {
        if (scenarioTree == null)
            throw new InvalidOperationException("Scenarios フォルダーが選択されていません。");
        scenarios.Clear();
        if (scanned != null) scenarios.AddRange(scanned);
        scenarioCatalogDiagnostics.Clear();
        if (diagnostics != null) scenarioCatalogDiagnostics.AddRange(diagnostics);
        vehicleFiles.Clear();
        vehicleCatalogDiagnostics.Clear();
        vehiclePicker.SetEntries(null);
    }

    /// <summary>
    /// Publishes Vehicle validation results after the incremental scan finishes.
    /// </summary>
    public void ApplyVehicleCatalogResults(
        IList<BveVehicleCatalogEntry> scannedVehicles,
        IList<string> diagnostics)
    {
        vehicleFiles.Clear();
        if (scannedVehicles != null) vehicleFiles.AddRange(scannedVehicles);
        vehicleCatalogDiagnostics.Clear();
        if (diagnostics != null) vehicleCatalogDiagnostics.AddRange(diagnostics);
        vehiclePicker.SetEntries(vehicleFiles);

        MarkUnavailableVehicleCandidates();
        FilterSelectableScenarios();
    }

    /// <summary>
    /// Applies already cached scenario and vehicle metadata without walking
    /// the SAF tree. The selected tree is still attached for later route loads.
    /// </summary>
    public void ApplyCachedCatalogResults(
        IList<BveScenarioInfo> cachedScenarios,
        IList<BveVehicleCatalogEntry> cachedVehicles,
        IList<string> diagnostics)
    {
        if (scenarioTree == null)
            throw new InvalidOperationException("Scenarios フォルダーが選択されていません。");
        scenarios.Clear();
        if (cachedScenarios != null) scenarios.AddRange(cachedScenarios);
        scenarioCatalogDiagnostics.Clear();
        if (diagnostics != null) scenarioCatalogDiagnostics.AddRange(diagnostics);
        vehicleFiles.Clear();
        if (cachedVehicles != null) vehicleFiles.AddRange(cachedVehicles);
        vehicleCatalogDiagnostics.Clear();
        vehiclePicker.SetEntries(vehicleFiles);
        MarkUnavailableVehicleCandidates();
    }

    /// <summary>
    /// Applies the BVE 5.8 scenario-selection rule: a scenario is selectable
    /// only when every declared Route and Vehicle reference resolves, and
    /// every referenced Vehicle.txt has a valid BveTs Vehicle header.
    /// This intentionally excludes scenarios that would require a separate
    /// map or vehicle choice.
    /// </summary>
    private void MarkUnavailableVehicleCandidates()
    {
        // Scenario Route/Vehicle lists are weighted alternatives. Keep their
        // original indexes and weights, but make unavailable Vehicle choices
        // ineligible for the weighted selector.
        for (int i = 0; i < scenarios.Count; i++)
        {
            BveScenarioInfo scenario = scenarios[i];
            if (scenario == null || scenario.ResolvedVehicles == null) continue;
            for (int j = 0; j < scenario.ResolvedVehicles.Count; j++)
            {
                BveResolvedReference vehicle = scenario.ResolvedVehicles[j];
                if (vehicle == null || !vehicle.Exists ||
                    string.IsNullOrWhiteSpace(vehicle.ResolvedPath))
                    continue;
                if (!BveVehicleCatalog.ContainsPath(vehicleFiles, vehicle.ResolvedPath))
                {
                    vehicle.Exists = false;
                    vehicle.Diagnostic = "有効な BveTs Vehicle 2.00 形式ではないか、読み込めません: " +
                        vehicle.ResolvedPath;
                }
            }
        }
    }

    private void FilterSelectableScenarios()
    {
        int hiddenCount = 0;
        for (int i = scenarios.Count - 1; i >= 0; i--)
        {
            BveScenarioInfo scenario = scenarios[i];
            string reason = GetScenarioSelectionFailure(scenario);
            if (string.IsNullOrEmpty(reason)) continue;

            if (scenario != null && scenarioCatalogDiagnostics.Count < 32)
                scenarioCatalogDiagnostics.Add(
                    "選択対象外: " + (scenario.SourceName ?? "(不明)") + " / " + reason);
            scenarios.RemoveAt(i);
            hiddenCount++;
        }

        if (hiddenCount > 0)
            UnityEngine.Debug.Log("[BVE Scenario Catalog] BVE 5.8 の参照条件を満たさない " +
                hiddenCount + " 件をシナリオ一覧から除外しました。");
    }

    private string GetScenarioSelectionFailure(BveScenarioInfo scenario)
    {
        if (scenario == null)
            return "シナリオ情報がありません。";

        var failures = new List<string>();
        int usableRoutes = 0;
        if (scenario.Routes != null && scenario.ResolvedRoutes != null &&
            scenario.ResolvedRoutes.Count == scenario.Routes.Count)
        {
            for (int i = 0; i < scenario.ResolvedRoutes.Count; i++)
            {
                BveResolvedReference route = scenario.ResolvedRoutes[i];
                if (route != null && route.Exists &&
                    !string.IsNullOrWhiteSpace(route.ResolvedPath) &&
                    !float.IsNaN(route.Weight) && !float.IsInfinity(route.Weight) &&
                    route.Weight > 0f)
                    usableRoutes++;
            }
        }
        if (usableRoutes == 0)
            failures.Add("利用できる Route 候補がありません。");

        int usableVehicles = 0;
        if (scenario.Vehicles != null && scenario.ResolvedVehicles != null &&
            scenario.ResolvedVehicles.Count == scenario.Vehicles.Count)
        {
            for (int i = 0; i < scenario.ResolvedVehicles.Count; i++)
            {
                BveResolvedReference vehicle = scenario.ResolvedVehicles[i];
                if (vehicle != null && vehicle.Exists &&
                    !string.IsNullOrWhiteSpace(vehicle.ResolvedPath) &&
                    !float.IsNaN(vehicle.Weight) && !float.IsInfinity(vehicle.Weight) &&
                    vehicle.Weight > 0f &&
                    BveVehicleCatalog.ContainsPath(vehicleFiles, vehicle.ResolvedPath))
                    usableVehicles++;
            }
        }
        if (usableVehicles == 0)
        {
            string vehicleFailure = "利用できる BveTs Vehicle 2.00 形式の Vehicle 候補がありません。";
            var details = new List<string>();
            if (scenario.Vehicles != null)
            {
                for (int i = 0; i < scenario.Vehicles.Count && details.Count < 4; i++)
                {
                    BveScenarioReference declared = scenario.Vehicles[i];
                    BveResolvedReference resolved = scenario.ResolvedVehicles != null &&
                        i < scenario.ResolvedVehicles.Count
                        ? scenario.ResolvedVehicles[i] : null;
                    string path = resolved != null && !string.IsNullOrWhiteSpace(resolved.ResolvedPath)
                        ? resolved.ResolvedPath
                        : (declared == null ? "(参照先不明)" : declared.Path);
                    string reason = resolved == null
                        ? "参照結果がありません。"
                        : (!resolved.Exists
                            ? (resolved.Diagnostic ?? "参照先を確認できません。")
                            : "ファイルは見つかりましたが、Vehicle 2.00 として登録されませんでした。");

                    // Include the parser/decoder's concrete diagnostic when available.
                    for (int d = 0; d < vehicleCatalogDiagnostics.Count; d++)
                    {
                        string diagnostic = vehicleCatalogDiagnostics[d];
                        if (!string.IsNullOrEmpty(diagnostic) &&
                            diagnostic.IndexOf(path, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            reason = diagnostic;
                            break;
                        }
                    }
                    details.Add("Vehicle確認: " + path + " / " + reason);
                }
            }
            if (details.Count > 0)
                vehicleFailure += " " + string.Join(" | ", details.ToArray());
            failures.Add(vehicleFailure);
        }

        return failures.Count == 0 ? string.Empty :
            string.Join(" / ", failures.ToArray());
    }

    /// <summary>
    /// Rebuilds the manual Vehicle.txt picker from all folders under the
    /// attached Scenarios root. Call after changing the selected root folder.
    /// </summary>
    public IList<BveVehicleCatalogEntry> RefreshVehicleCatalog()
    {
        if (scenarioTree == null)
            throw new InvalidOperationException("Scenarios フォルダーが選択されていません。");
        vehicleCatalogDiagnostics.Clear();
        vehicleFiles.Clear();
        vehicleFiles.AddRange(BveVehicleCatalog.ScanReferenced(
            scenarioTree, scenarios, vehicleCatalogDiagnostics));
        vehiclePicker.SetEntries(vehicleFiles);
        MarkUnavailableVehicleCandidates();
        return VehicleFiles;
    }

    /// <summary>
    /// Opens a route using a manually selected Vehicle.txt. The index refers
    /// to VehicleFiles, not the scenario's own Vehicle reference list.
    /// </summary>
    public BveScenarioWorldLoadResult OpenScenarioWithVehicleFile(
        int scenarioIndex, int routeIndex, int vehicleFileIndex,
        BveWorldRuntime world)
    {
        var failed = new BveScenarioWorldLoadResult();
        if (scenarioTree == null)
        {
            failed.Diagnostics.Add("Scenarios フォルダーが選択されていません。");
            return failed;
        }
        if (scenarioIndex < 0 || scenarioIndex >= scenarios.Count)
        {
            failed.Diagnostics.Add("シナリオの選択番号が不正です。");
            return failed;
        }
        if (vehicleFileIndex < 0 || vehicleFileIndex >= vehicleFiles.Count ||
            vehicleFiles[vehicleFileIndex] == null)
        {
            failed.Diagnostics.Add("使用する Vehicle.txt を選択してください。");
            return failed;
        }

        return BveScenarioWorldLauncher.Open(
            scenarios[scenarioIndex], routeIndex, -1,
            vehicleFiles[vehicleFileIndex].RelativePath,
            scenarioTree, world);
    }

    public BveScenarioWorldLoadResult OpenScenario(
        int scenarioIndex,
        int routeIndex,
        int vehicleIndex,
        BveWorldRuntime world)
    {
        var result = new BveScenarioWorldLoadResult();
        if (scenarioTree == null)
        {
            result.Diagnostics.Add("Scenarios フォルダーが選択されていません。");
            return result;
        }
        if (scenarioIndex < 0 || scenarioIndex >= scenarios.Count)
        {
            result.Diagnostics.Add("シナリオの選択番号が不正です。");
            return result;
        }

        BveScenarioInfo selected = scenarios[scenarioIndex];
        result = BveScenarioWorldLauncher.Open(
            selected, routeIndex, vehicleIndex, scenarioTree, world);
        return result;
    }
}
