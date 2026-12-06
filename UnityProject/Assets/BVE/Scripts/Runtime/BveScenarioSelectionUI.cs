using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// First in-game scenario and vehicle selection screen. The screen is attached
/// to the runtime world automatically; a platform folder-picker can attach its
/// persisted IBveScenarioTree through AttachScenarioTree/AttachPersistedTreeUri.
/// </summary>
public sealed class BveScenarioSelectionUI : MonoBehaviour
{
    private readonly BveScenarioSession session = new BveScenarioSession();
    private readonly BveScenarioListModel scenarioList = new BveScenarioListModel();
    private BveWorldRuntime world;
    private int selectedScenarioIndex = -1;
    private int selectedRouteIndex;
    private int selectedVehicleIndex;
    private string searchText = string.Empty;
    private string vehicleSearchText = string.Empty;
    private string selectedVehiclePath = string.Empty;
    private string statusMessage = "Scenarios フォルダーを接続してください。";
    private bool driving;

    public BveScenarioSession Session { get { return session; } }
    public bool IsDriving { get { return driving; } }
    public string StatusMessage { get { return statusMessage; } }

    public void AttachScenarioTree(IBveScenarioTree tree)
    {
        try
        {
            session.AttachTree(tree);
            RefreshCatalog();
        }
        catch (Exception ex)
        {
            statusMessage = "フォルダーを読み込めません: " + ex.Message;
        }
    }

    /// <summary>
    /// Called after Android's document picker has returned a URI and the app
    /// has persisted read permission for that exact tree.
    /// </summary>
    public void AttachPersistedTreeUri(string treeUri)
    {
        try
        {
            session.AttachPersistedAndroidTreeUri(treeUri);
            RefreshCatalog();
        }
        catch (Exception ex)
        {
            statusMessage = "Scenarios フォルダーを接続できません: " + ex.Message;
        }
    }

    public void RefreshCatalog()
    {
        try
        {
            List<BveScenarioInfo> found = session.RefreshCatalog();
            scenarioList.SetScenarios(found);
            selectedScenarioIndex = scenarioList.SelectedIndex;
            selectedRouteIndex = 0;
            selectedVehicleIndex = session.VehiclePicker.SelectedIndex;
            selectedVehiclePath = session.VehiclePicker.SelectedEntry == null
                ? string.Empty : session.VehiclePicker.SelectedEntry.RelativePath;
            statusMessage = found.Count == 0
                ? "BVE Scenario ファイルが見つかりません。"
                : found.Count + " 件のシナリオを読み込みました。";
        }
        catch (Exception ex)
        {
            statusMessage = "一覧を更新できません: " + ex.Message;
        }
    }

    private void OnGUI()
    {
        if (driving) return;

        float margin = Mathf.Max(12f, Screen.width * 0.025f);
        float width = (float)Math.Min(Screen.width - margin * 2f, 760f);
        float left = (Screen.width - width) * 0.5f;
        float y = margin;
        float rowHeight = Mathf.Max(34f, Screen.height * 0.065f);

        GUI.Box(new Rect(left, y, width, Screen.height - margin * 2f),
            "BVE 5.8 Android  |  路線・車両選択");
        y += rowHeight;

        GUI.Label(new Rect(left + 12f, y, width - 24f, 28f),
            "Scenarios フォルダー: " +
            (session.IsAttached ? "接続済み" : "未接続"));
        y += 30f;

        if (!session.IsAttached)
        {
            GUI.Label(new Rect(left + 12f, y, width - 24f, 54f),
                "フォルダー接続機能はAndroidのSAF選択画面との接続が必要です。");
            y += 58f;
        }
        else
        {
            if (GUI.Button(new Rect(left + 12f, y, 150f, 32f), "一覧を再読み込み"))
                RefreshCatalog();
            y += 38f;

            GUI.Label(new Rect(left + 12f, y, width - 24f, 24f), "シナリオ検索");
            y += 24f;
            string nextSearch = GUI.TextField(
                new Rect(left + 12f, y, width - 24f, 32f), searchText);
            if (nextSearch != searchText)
            {
                searchText = nextSearch;
                scenarioList.SetFilter(searchText);
                selectedScenarioIndex = scenarioList.SelectedIndex;
                selectedRouteIndex = 0;
            }
            y += 38f;

            GUI.Label(new Rect(left + 12f, y, width - 24f, 24f), "路線（シナリオ）");
            y += 24f;
            DrawScenarioRows(left + 12f, ref y, width - 24f, rowHeight);

            BveScenarioInfo selected = scenarioList.SelectedScenario;
            if (selected != null)
            {
                GUI.Label(new Rect(left + 12f, y, width - 24f, 24f), "Route ファイル");
                y += 24f;
                DrawRouteRows(selected, left + 12f, ref y, width - 24f, rowHeight);

                GUI.Label(new Rect(left + 12f, y, width - 24f, 24f), "Vehicle.txt（車両）");
                y += 24f;
                vehicleSearchText = GUI.TextField(
                    new Rect(left + 12f, y, width - 24f, 30f), vehicleSearchText);
                session.VehiclePicker.SetFilter(vehicleSearchText);
                BveVehicleCatalogEntry filteredSelection = session.VehiclePicker.SelectedEntry;
                if (filteredSelection != null)
                {
                    selectedVehiclePath = filteredSelection.RelativePath;
                    selectedVehicleIndex = FindVehicleFileIndex(selectedVehiclePath);
                }
                else
                {
                    selectedVehiclePath = string.Empty;
                    selectedVehicleIndex = -1;
                }
                y += 34f;
                DrawVehicleRows(left + 12f, ref y, width - 24f, rowHeight);
            }

            float buttonY = Screen.height - margin - 48f;
            if (GUI.Button(new Rect(left + 12f, buttonY, width - 24f, 38f),
                "選択した路線・車両で運転開始"))
                StartSelectedRoute();
        }

        GUI.Label(new Rect(left + 12f, Screen.height - margin - 78f,
            width - 24f, 28f), statusMessage);
    }

    private void DrawScenarioRows(float x, ref float y, float width, float rowHeight)
    {
        IList<BveScenarioInfo> entries = scenarioList.VisibleScenarios;
        int visible = Math.Min(entries.Count, 4);
        for (int i = 0; i < visible && y < Screen.height - 190f; i++)
        {
            BveScenarioInfo info = entries[i];
            string title = string.IsNullOrWhiteSpace(info.Title)
                ? info.SourceName : info.Title;
            if (GUI.Button(new Rect(x, y, width, rowHeight - 3f),
                (i == scenarioList.SelectedIndex ? "▶ " : "") + title))
            {
                scenarioList.Select(i);
                selectedScenarioIndex = i;
                selectedRouteIndex = 0;
            }
            y += rowHeight;
        }
        if (entries.Count == 0)
        {
            GUI.Label(new Rect(x, y, width, 28f), "該当するシナリオがありません。");
            y += 30f;
        }
    }

    private void DrawRouteRows(
        BveScenarioInfo scenario, float x, ref float y, float width, float rowHeight)
    {
        IList<BveResolvedReference> routes = scenario.ResolvedRoutes;
        int visible = Math.Min(routes == null ? 0 : routes.Count, 2);
        for (int i = 0; i < visible && y < Screen.height - 150f; i++)
        {
            BveResolvedReference route = routes[i];
            string label = route == null ? "不明なRoute" :
                route.ResolvedPath + (route.Exists ? "" : "（見つかりません）");
            if (GUI.Button(new Rect(x, y, width, rowHeight - 3f),
                (i == selectedRouteIndex ? "▶ " : "") + label))
                selectedRouteIndex = i;
            y += rowHeight;
        }
        if (visible == 0)
        {
            GUI.Label(new Rect(x, y, width, 26f), "Route がありません。");
            y += 28f;
        }
    }

    private void DrawVehicleRows(float x, ref float y, float width, float rowHeight)
    {
        IList<BveVehicleCatalogEntry> entries = session.VehiclePicker.VisibleEntries;
        int visible = Math.Min(entries.Count, 3);
        for (int i = 0; i < visible && y < Screen.height - 110f; i++)
        {
            BveVehicleCatalogEntry entry = entries[i];
            string label = entry.DisplayName + "  [" + entry.ReadinessLabel + "]";
            if (GUI.Button(new Rect(x, y, width, rowHeight - 3f),
                (entry.RelativePath == selectedVehiclePath ? "▶ " : "") + label))
            {
                session.VehiclePicker.Select(i);
                selectedVehiclePath = entry.RelativePath;
                selectedVehicleIndex = FindVehicleFileIndex(selectedVehiclePath);
            }
            y += rowHeight;
        }
        if (visible == 0)
        {
            string message = session.VehicleFiles.Count == 0
                ? "Vehicle.txt がありません。簡易車両での走行を試します。"
                : "検索条件に一致する Vehicle.txt がありません。";
            GUI.Label(new Rect(x, y, width, 28f), message);
            y += 30f;
        }
    }

    private int FindVehicleFileIndex(string relativePath)
    {
        for (int i = 0; i < session.VehicleFiles.Count; i++)
            if (string.Equals(session.VehicleFiles[i].RelativePath, relativePath,
                StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    private void StartSelectedRoute()
    {
        BveScenarioInfo scenario = scenarioList.SelectedScenario;
        if (scenario == null)
        {
            statusMessage = "先にシナリオを選択してください。";
            return;
        }
        if (world == null) world = BveWorldRuntime.Active;
        if (world == null)
        {
            statusMessage = "3Dワールドがまだ初期化されていません。";
            return;
        }

        BveScenarioWorldLoadResult loaded;
        if (session.VehicleFiles.Count > 0)
        {
            if (selectedVehicleIndex < 0 ||
                selectedVehicleIndex >= session.VehicleFiles.Count)
            {
                statusMessage = "使用する Vehicle.txt を選択してください。";
                return;
            }
            loaded = session.OpenScenarioWithVehicleFile(
                FindScenarioIndex(scenario), selectedRouteIndex,
                selectedVehicleIndex, world);
        }
        else
        {
            loaded = session.OpenScenario(
                FindScenarioIndex(scenario), selectedRouteIndex, -1, world);
        }

        if (loaded == null || !loaded.Success)
        {
            statusMessage = loaded == null ? "路線を読み込めませんでした。" :
                JoinDiagnostics(loaded.Diagnostics);
            return;
        }

        string driveDiagnostic;
        if (!world.TryStartDriving(loaded, GetAttachedTree(), out driveDiagnostic))
        {
            statusMessage = "運転開始できません: " + driveDiagnostic;
            return;
        }

        driving = true;
        statusMessage = "運転を開始しました。";
    }

    private int FindScenarioIndex(BveScenarioInfo selected)
    {
        for (int i = 0; i < session.Scenarios.Count; i++)
            if (object.ReferenceEquals(session.Scenarios[i], selected))
                return i;
        return -1;
    }

    private IBveScenarioTree GetAttachedTree()
    {
        // The session deliberately owns the tree; this helper is replaced by
        // the session accessor so launch and runtime asset loading share it.
        return session.AttachedTree;
    }

    private static string JoinDiagnostics(IList<string> diagnostics)
    {
        if (diagnostics == null || diagnostics.Count == 0)
            return "路線を読み込めませんでした。";
        int count = Math.Min(diagnostics.Count, 3);
        string result = string.Empty;
        for (int i = 0; i < count; i++)
            result += (i == 0 ? "" : " / ") + diagnostics[i];
        return result;
    }
}
