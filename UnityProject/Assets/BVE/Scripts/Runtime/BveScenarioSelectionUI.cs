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
    private readonly Dictionary<string, Texture2D> scenarioPreviewCache =
        new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
    private BveWorldRuntime world;
    private int selectedScenarioIndex = -1;
    private int selectedRouteIndex;
    private int selectedVehicleIndex;
    private string searchText = string.Empty;
    private string vehicleSearchText = string.Empty;
    private string selectedVehiclePath = string.Empty;
    private string statusMessage = "Scenarios フォルダーを接続してください。";
    private bool driving;
    private Vector2 scenarioScrollPosition;
    private Vector2 routeScrollPosition;
    private Vector2 vehicleScrollPosition;
    private Vector2 portraitContentScrollPosition;

    private void Awake()
    {
        // The simulator selection and driving interfaces are designed for landscape.
        Screen.orientation = ScreenOrientation.LandscapeLeft;
    }

    public BveScenarioSession Session { get { return session; } }
    public bool IsDriving { get { return driving; } }
    public string StatusMessage { get { return statusMessage; } }

    /// <summary>Reopens the picker after the preview train has been stopped.</summary>
    public void ShowSelectionAfterDriving()
    {
        driving = false;
        statusMessage = "運転を終了しました。次の路線・車両を選択できます。";
    }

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

    /// <summary>Receives the result from the Android SAF picker activity.</summary>
    public void OnSafFolderSelected(string treeUri)
    {
        AttachPersistedTreeUri(treeUri);
    }

    public void OnSafFolderPickerCancelled(string unused)
    {
        statusMessage = "フォルダー選択はキャンセルされました。";
    }

    public void OnSafFolderPickerFailed(string message)
    {
        statusMessage = string.IsNullOrWhiteSpace(message)
            ? "フォルダーの読み取り権限を保存できませんでした。" : message;
    }

    private void OpenScenariosFolderPicker()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var picker = new AndroidJavaClass(
                "com.bve58android.unity.BveSafUnityPlayerActivity"))
            {
                bool opened = picker.CallStatic<bool>("openScenariosFolderPicker");
                if (!opened)
                    throw new InvalidOperationException("Androidの画面を取得できませんでした。");
            }
            statusMessage = "Scenarios フォルダーを選択してください。";
        }
        catch (Exception ex)
        {
            statusMessage = "フォルダー選択画面を開けません: " + ex.Message;
        }
#else
        statusMessage = "Android実機でフォルダー選択を利用できます。";
#endif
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
        if (Screen.width > Screen.height)
        {
            DrawLandscapePicker();
            return;
        }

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

        if (GUI.Button(new Rect(left + 12f, y, width - 24f, 36f),
            "Scenarios フォルダーを選択・変更"))
            OpenScenariosFolderPicker();
        y += 42f;

        if (!session.IsAttached)
        {
            GUI.Label(new Rect(left + 12f, y, width - 24f, 54f),
                "Scenarios フォルダーを選択すると、路線とVehicle.txtを読み込みます。");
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

            float buttonY = Screen.height - margin - 48f;
            float contentTop = y;
            float viewportHeight = Math.Max(80f, buttonY - contentTop - 8f);
            BveScenarioInfo selected = scenarioList.SelectedScenario;
            const float scenarioCardHeight = 146f;
            int scenarioRows = Math.Max(1, scenarioList.VisibleScenarios.Count);
            int routeRows = selected == null || selected.ResolvedRoutes == null
                ? 1 : Math.Max(1, selected.ResolvedRoutes.Count);
            int vehicleRows = Math.Max(1, session.VehicleFiles.Count);
            float contentHeight = 24f + scenarioRows * scenarioCardHeight +
                (selected == null ? 0f : 24f + routeRows * rowHeight +
                    58f + vehicleRows * rowHeight + 24f);
            portraitContentScrollPosition = GUI.BeginScrollView(
                new Rect(left + 8f, contentTop, width - 16f, viewportHeight),
                portraitContentScrollPosition,
                new Rect(0f, 0f, width - 36f,
                    Math.Max(viewportHeight, contentHeight)));
            float contentY = 0f;
            GUI.Label(new Rect(4f, contentY, width - 40f, 24f), "路線（シナリオ）");
            contentY += 24f;
            DrawScenarioRows(4f, ref contentY, width - 40f, scenarioCardHeight);

            if (selected != null)
            {
                GUI.Label(new Rect(4f, contentY, width - 40f, 24f), "Route ファイル");
                contentY += 24f;
                DrawRouteRows(selected, 4f, ref contentY, width - 40f, rowHeight);

                GUI.Label(new Rect(4f, contentY, width - 40f, 24f), "Vehicle.txt（車両）");
                contentY += 24f;
                vehicleSearchText = GUI.TextField(
                    new Rect(4f, contentY, width - 40f, 30f), vehicleSearchText);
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
                contentY += 34f;
                DrawVehicleRows(4f, ref contentY, width - 40f, rowHeight);
            }
            GUI.EndScrollView();
            if (GUI.Button(new Rect(left + 12f, buttonY, width - 24f, 38f),
                "選択した路線・車両で運転開始"))
                StartSelectedRoute();
        }

        GUI.Label(new Rect(left + 12f, Screen.height - margin - 78f,
            width - 24f, 28f), statusMessage);
    }

    private void DrawLandscapePicker()
    {
        float margin = 12f;
        float gap = 10f;
        float contentWidth = Screen.width - margin * 2f;
        float top = 48f;
        float bottom = Screen.height - 76f;
        float listHeight = Math.Max(40f, bottom - top);
        float scenarioWidth = contentWidth * 0.36f;
        float routeWidth = contentWidth * 0.27f;
        float vehicleWidth = contentWidth - scenarioWidth - routeWidth - gap * 2f;
        float scenarioX = margin;
        float routeX = scenarioX + scenarioWidth + gap;
        float vehicleX = routeX + routeWidth + gap;
        float rowHeight = Math.Max(28f, Math.Min(38f, Screen.height * 0.095f));

        GUI.Box(new Rect(margin, margin, contentWidth, Screen.height - margin * 2f),
            "BVE 5.8 Android  |  路線・車両選択");
        GUI.Label(new Rect(margin + 10f, margin + 27f, contentWidth - 190f, 20f),
            "Scenarios: " + (session.IsAttached ? "接続済み" : "未接続") +
            "   " + statusMessage);
        if (GUI.Button(
            new Rect(Screen.width - margin - 154f, margin + 24f, 144f, 28f),
            "フォルダー選択・変更"))
            OpenScenariosFolderPicker();
        if (session.IsAttached && GUI.Button(
            new Rect(Screen.width - margin - 310f, margin + 24f, 146f, 28f),
            "一覧を再読み込み"))
            RefreshCatalog();

        if (!session.IsAttached)
        {
            GUI.Label(new Rect(margin + 12f, top + 10f, contentWidth - 24f, 60f),
                "Scenarios フォルダーを選択すると、路線とVehicle.txtを読み込みます。");
            return;
        }

        GUI.Label(new Rect(scenarioX + 4f, top, scenarioWidth - 8f, 22f), "シナリオ");
        searchText = GUI.TextField(
            new Rect(scenarioX + 4f, top + 22f, scenarioWidth - 8f, 28f), searchText);
        scenarioList.SetFilter(searchText);
        selectedScenarioIndex = scenarioList.SelectedIndex;
        IList<BveScenarioInfo> scenarios = scenarioList.VisibleScenarios;
        float scenarioViewportHeight = Math.Max(rowHeight, bottom - (top + 54f));
        const float scenarioCardHeight = 136f;
        float scenarioContentHeight = Math.Max(scenarioViewportHeight, scenarios.Count * scenarioCardHeight);
        Rect scenarioViewport = new Rect(scenarioX + 4f, top + 54f,
            scenarioWidth - 8f, scenarioViewportHeight);
        scenarioScrollPosition = GUI.BeginScrollView(scenarioViewport,
            scenarioScrollPosition, new Rect(0f, 0f, scenarioWidth - 26f, scenarioContentHeight));
        float y = 0f;
        for (int i = 0; i < scenarios.Count; i++)
        {
            BveScenarioInfo info = scenarios[i];
            string title = string.IsNullOrWhiteSpace(info.Title) ? info.SourceName : info.Title;
            DrawScenarioCard(info, i, new Rect(0f, y, scenarioWidth - 28f, scenarioCardHeight - 5f));
            y += scenarioCardHeight;
        }
        GUI.EndScrollView();

        BveScenarioInfo selected = scenarioList.SelectedScenario;
        GUI.Label(new Rect(routeX + 4f, top, routeWidth - 8f, 22f), "Route");
        IList<BveResolvedReference> routes = selected == null
            ? null : selected.ResolvedRoutes;
        int routeCount = routes == null ? 0 : routes.Count;
        float routeViewportHeight = Math.Max(rowHeight, bottom - (top + 26f));
        routeScrollPosition = GUI.BeginScrollView(
            new Rect(routeX + 4f, top + 26f, routeWidth - 8f, routeViewportHeight),
            routeScrollPosition,
            new Rect(0f, 0f, routeWidth - 26f, Math.Max(routeViewportHeight, routeCount * rowHeight)));
        y = 0f;
        for (int i = 0; i < routeCount; i++)
        {
            BveResolvedReference route = routes[i];
            string label = route == null ? "不明" :
                route.ResolvedPath + (route.Exists ? "" : "（未検出）");
            if (GUI.Button(new Rect(0f, y, routeWidth - 28f, rowHeight - 2f),
                (i == selectedRouteIndex ? "▶ " : "") + label))
                selectedRouteIndex = i;
            y += rowHeight;
        }
        GUI.EndScrollView();

        GUI.Label(new Rect(vehicleX + 4f, top, vehicleWidth - 8f, 22f), "車両 Vehicle.txt");
        vehicleSearchText = GUI.TextField(
            new Rect(vehicleX + 4f, top + 22f, vehicleWidth - 8f, 28f),
            vehicleSearchText);
        session.VehiclePicker.SetFilter(vehicleSearchText);
        BveVehicleCatalogEntry activeVehicle = session.VehiclePicker.SelectedEntry;
        if (activeVehicle != null)
        {
            selectedVehiclePath = activeVehicle.RelativePath;
            selectedVehicleIndex = FindVehicleFileIndex(selectedVehiclePath);
        }
        else
        {
            selectedVehiclePath = string.Empty;
            selectedVehicleIndex = -1;
        }

        IList<BveVehicleCatalogEntry> vehicles = session.VehiclePicker.VisibleEntries;
        float vehicleViewportHeight = Math.Max(rowHeight, bottom - (top + 54f));
        vehicleScrollPosition = GUI.BeginScrollView(
            new Rect(vehicleX + 4f, top + 54f, vehicleWidth - 8f, vehicleViewportHeight),
            vehicleScrollPosition,
            new Rect(0f, 0f, vehicleWidth - 26f,
                Math.Max(vehicleViewportHeight, vehicles.Count * rowHeight)));
        y = 0f;
        for (int i = 0; i < vehicles.Count; i++)
        {
            BveVehicleCatalogEntry entry = vehicles[i];
            string label = entry.DisplayName + " [" + entry.ReadinessLabel + "]";
            if (GUI.Button(new Rect(0f, y, vehicleWidth - 28f, rowHeight - 2f),
                (entry.RelativePath == selectedVehiclePath ? "▶ " : "") + label))
            {
                session.VehiclePicker.Select(i);
                selectedVehiclePath = entry.RelativePath;
                selectedVehicleIndex = FindVehicleFileIndex(selectedVehiclePath);
            }
            y += rowHeight;
        }
        if (vehicles.Count == 0)
            GUI.Label(new Rect(0f, 0f, vehicleWidth - 28f, 40f),
                session.VehicleFiles.Count == 0
                    ? "車両なし：簡易車両で走行" : "検索結果なし");
        GUI.EndScrollView();

        if (GUI.Button(new Rect(Screen.width - margin - 250f,
            Screen.height - margin - 42f, 238f, 34f), "選択した路線で運転開始"))
            StartSelectedRoute();
    }

    private void DrawScenarioRows(float x, ref float y, float width, float cardHeight)
    {
        IList<BveScenarioInfo> entries = scenarioList.VisibleScenarios;
        for (int i = 0; i < entries.Count; i++)
        {
            DrawScenarioCard(entries[i], i,
                new Rect(x, y, width, cardHeight - 5f));
            y += cardHeight;
        }
        if (entries.Count == 0)
        {
            GUI.Label(new Rect(x, y, width, 28f), "該当するシナリオがありません。");
            y += 30f;
        }
    }

    /// <summary>Displays a BVE-style scenario tile with its preview and metadata.</summary>
    private void DrawScenarioCard(BveScenarioInfo info, int index, Rect rect)
    {
        if (info == null) return;
        bool selected = index == scenarioList.SelectedIndex;
        if (GUI.Button(rect, string.Empty))
        {
            scenarioList.Select(index);
            selectedScenarioIndex = index;
            selectedRouteIndex = 0;
            routeScrollPosition = Vector2.zero;
            StartScenarioCard(info);
        }

        float padding = 7f;
        float imageWidth = (float)Math.Min(124f, rect.width * 0.34f);
        Rect imageRect = new Rect(rect.x + padding, rect.y + padding,
            Mathf.Max(48f, imageWidth), Mathf.Max(42f, rect.height - padding * 2f));
        Texture2D preview = GetScenarioPreview(info);
        if (preview != null)
            GUI.DrawTexture(imageRect, preview);
        else
            GUI.Box(imageRect, "BVE\nSCENARIO");

        float textX = imageRect.x + imageRect.width + 9f;
        float textWidth = Mathf.Max(30f, rect.x + rect.width - textX - padding);
        float lineY = rect.y + padding;
        string title = string.IsNullOrWhiteSpace(info.Title)
            ? info.SourceName : info.Title;
        GUI.Label(new Rect(textX, lineY, textWidth, 22f),
            (selected ? "▶ " : "") + title);
        lineY += 23f;
        if (!string.IsNullOrWhiteSpace(info.RouteTitle))
        {
            GUI.Label(new Rect(textX, lineY, textWidth, 18f), "路線: " + info.RouteTitle);
            lineY += 18f;
        }
        string author = string.IsNullOrWhiteSpace(info.Author) ? "作者情報なし" : info.Author;
        GUI.Label(new Rect(textX, lineY, textWidth, 18f), "作者: " + author);
        lineY += 18f;
        string route = GetDefaultReferenceLabel(info.ResolvedRoutes, "Route 未指定");
        string vehicle = GetDefaultReferenceLabel(info.ResolvedVehicles, "Vehicle 未指定");
        GUI.Label(new Rect(textX, lineY, textWidth, 18f), "Route: " + route);
        lineY += 18f;
        GUI.Label(new Rect(textX, lineY, textWidth, 18f), "Vehicle: " + vehicle);
        lineY += 18f;
        string detail = !string.IsNullOrWhiteSpace(info.Comment)
            ? info.Comment : info.SourceName;
        GUI.Label(new Rect(textX, lineY, textWidth, 18f), detail);
    }

    private static string GetDefaultReferenceLabel(
        IList<BveResolvedReference> references, string missingLabel)
    {
        if (references == null || references.Count == 0 || references[0] == null)
            return missingLabel;

        BveResolvedReference reference = references[0];
        string displayName = GetCompactPathName(reference.ResolvedPath);
        if (string.IsNullOrWhiteSpace(displayName))
            displayName = "不明なファイル";
        return reference.Exists ? displayName : "未検出: " + displayName;
    }

    // Scenario cards have limited horizontal space. Show the file name here;
    // the full relative path remains available in the detailed route/vehicle
    // pickers and in load diagnostics.
    private static string GetCompactPathName(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        int separator = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        return separator >= 0 && separator < path.Length - 1
            ? path.Substring(separator + 1) : path;
    }

    /// <summary>
    /// A scenario card represents the combination declared by the Scenario
    /// file: its first configured Route and first configured Vehicle candidate.
    /// Tapping the card immediately loads that pair and enters the world.
    /// </summary>
    private void StartScenarioCard(BveScenarioInfo scenario)
    {
        if (scenario == null)
        {
            statusMessage = "シナリオ情報がありません。";
            return;
        }
        int routeIndex = 0;
        int vehicleIndex =
            BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(scenario);
        selectedRouteIndex = routeIndex;
        if (world == null) world = BveWorldRuntime.Active;
        if (world == null)
        {
            statusMessage = "3Dワールドがまだ初期化されていません。";
            return;
        }

        statusMessage = "読み込み中: " +
            (string.IsNullOrWhiteSpace(scenario.Title) ? scenario.SourceName : scenario.Title);
        BveScenarioWorldLoadResult loaded = session.OpenScenario(
            FindScenarioIndex(scenario), routeIndex, vehicleIndex, world);
        if (loaded == null || !loaded.Success)
        {
            statusMessage = loaded == null ? "シナリオを読み込めませんでした。" :
                JoinDiagnostics(loaded.Diagnostics);
            return;
        }

        // BveScenarioWorldLauncher.Open already initializes the train runtime.
        // Do not call TryStartDriving here: doing so would create a second train.
        CompleteLaunch(loaded);
    }

    private Texture2D GetScenarioPreview(BveScenarioInfo info)
    {
        if (info == null || string.IsNullOrWhiteSpace(info.ResolvedImagePath) ||
            session.AttachedTree == null)
            return null;

        Texture2D cached;
        if (scenarioPreviewCache.TryGetValue(info.ResolvedImagePath, out cached))
            return cached;

        try
        {
            byte[] bytes = session.AttachedTree.ReadAllBytes(info.ResolvedImagePath);
            // Avoid allocating textures from unexpectedly large scenario image files.
            if (bytes == null || bytes.Length == 0 || bytes.Length > 8 * 1024 * 1024)
            {
                scenarioPreviewCache[info.ResolvedImagePath] = null;
                return null;
            }

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, true))
            {
                Destroy(texture);
                texture = null;
            }
            scenarioPreviewCache[info.ResolvedImagePath] = texture;
            return texture;
        }
        catch
        {
            scenarioPreviewCache[info.ResolvedImagePath] = null;
            return null;
        }
    }

    private void OnDestroy()
    {
        foreach (KeyValuePair<string, Texture2D> item in scenarioPreviewCache)
            if (item.Value != null) Destroy(item.Value);
        scenarioPreviewCache.Clear();
    }

    private void DrawRouteRows(
        BveScenarioInfo scenario, float x, ref float y, float width, float rowHeight)
    {
        IList<BveResolvedReference> routes = scenario.ResolvedRoutes;
        int visible = routes == null ? 0 : routes.Count;
        for (int i = 0; i < visible; i++)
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
        int visible = entries.Count;
        for (int i = 0; i < visible; i++)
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

        // The launcher has already attempted to initialize the train runtime.
        // Reusing its result prevents duplicate player-train GameObjects.
        CompleteLaunch(loaded);
    }

    private void CompleteLaunch(BveScenarioWorldLoadResult loaded)
    {
        if (loaded == null || !loaded.VehicleRuntimeStarted)
        {
            statusMessage = "運転準備に失敗しました: " +
                (loaded == null ? "読み込み結果がありません。" :
                    JoinDiagnostics(loaded.Diagnostics));
            return;
        }

        driving = true;
        statusMessage = loaded.Plan != null && !loaded.Plan.HasVehicle
            ? "運転開始しました（車両データなし・簡易車両で走行）。"
            : "読み込み完了。運転を開始しました。";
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
