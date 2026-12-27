using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_2021_3_OR_NEWER
using UnityEngine.UIElements;
#endif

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
    private bool launchInProgress;
    private float launchProgress;
    private string launchPhase = string.Empty;
    private Coroutine launchCoroutine;
    private const string SelectedTreeUriPreferenceKey = "BVE58Android.SelectedScenariosTreeUri";
    private Coroutine catalogScanCoroutine;
    private System.Collections.IEnumerator activeCatalogScan;
    private bool catalogScanRunning;
    private bool cancelCatalogScan;
    private float catalogProgress;
    private string catalogPhase = string.Empty;
    private int catalogCompleted;
    private int catalogTotal = -1;
    private Vector2 scenarioScrollPosition;
    private Vector2 routeScrollPosition;
    private Vector2 vehicleScrollPosition;
    private Vector2 portraitContentScrollPosition;
#if !UNITY_2021_3_OR_NEWER
    private GUISkin runtimeSkin;
#else
    private UIDocument toolkitDocument;
    private PanelSettings toolkitPanelSettings;
    private VisualElement toolkitRoot;
    private ScrollView toolkitScenarioCards;
    private ScrollView toolkitDetails;
    private TextField toolkitSearchField;
    private TextField toolkitVehicleSearchField;
    private Label toolkitStatusLabel;
    private Button toolkitLaunchButton;
    private VisualElement toolkitProgressTrack;
    private VisualElement toolkitProgressFill;
    private Label toolkitProgressLabel;
    private Button toolkitCancelButton;
    private VisualElement toolkitSettingsPanel;
    private Button toolkitSettingsButton;
    private bool settingsVisible;
#endif

    private void Awake()
    {
        // The simulator selection and driving interfaces are designed for landscape.
        Screen.orientation = ScreenOrientation.LandscapeLeft;
#if UNITY_2021_3_OR_NEWER
        BuildToolkitUI();
#endif
    }

    private void Start()
    {
        // Restore the SAF tree selected in a previous app session. Android's
        // persisted URI permission survives process restarts.
        string savedTreeUri = PlayerPrefs.GetString(
            SelectedTreeUriPreferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(savedTreeUri))
            AttachPersistedTreeUri(savedTreeUri);
    }


#if !UNITY_2021_3_OR_NEWER
    private void EnsureRuntimeSkin()
    {
        if (runtimeSkin == null)
        {
            runtimeSkin = ScriptableObject.CreateInstance<GUISkin>();
            runtimeSkin.name = "BVE Runtime UI Skin";
        }
        GUI.skin = runtimeSkin;
    }
#endif
#if !UNITY_2021_3_OR_NEWER
    private void RefreshToolkitUI() { }
#endif

    public BveScenarioSession Session { get { return session; } }
    public bool IsDriving { get { return driving; } }
    public string StatusMessage { get { return statusMessage; } }

    /// <summary>Reopens the picker after the preview train has been stopped.</summary>
    public void ShowSelectionAfterDriving()
    {
        driving = false;
        statusMessage = "運転を終了しました。次のシナリオを選択できます。";
        RefreshToolkitUI();
    }

    public void AttachScenarioTree(IBveScenarioTree tree)
    {
        try
        {
            ResetFolderSelectionState();
            session.AttachTree(tree);
            BeginCatalogScan();
        }
        catch (Exception ex)
        {
            statusMessage = "フォルダーを読み込めません: " + ex.Message;
        }
        RefreshToolkitUI();
    }

    /// <summary>
    /// Called after Android's document picker has returned a URI and the app
    /// has persisted read permission for that exact tree.
    /// </summary>
    public void AttachPersistedTreeUri(string treeUri)
    {
        try
        {
            ResetFolderSelectionState();
            session.AttachPersistedAndroidTreeUri(treeUri);
            PlayerPrefs.SetString(SelectedTreeUriPreferenceKey, treeUri);
            PlayerPrefs.Save();
            bool hasCachedCatalog = TryApplyCachedCatalog(treeUri);
            // Show cached cards immediately, but always reconcile them with a
            // fresh SAF scan. A cache keyed only by Tree URI can otherwise hide
            // scenarios added or replaced since the previous launch.
            BeginCatalogScan(hasCachedCatalog);
        }
        catch (Exception ex)
        {
            statusMessage = "Scenarios フォルダーを接続できません: " + ex.Message;
        }
        RefreshToolkitUI();
    }

    private bool TryApplyCachedCatalog(string treeUri)
    {
        BveScenarioCatalogCacheData cached;
        if (!BveScenarioCatalogCache.TryLoad(treeUri, out cached))
            return false;

        // Never keep an empty result as the only visible catalog. A previous
        // scan may have run with a provider/encoding issue; retry the live scan.
        if (cached.Scenarios == null || cached.Scenarios.Length == 0)
        {
            Debug.LogWarning("[BVE Scenario Cache] 空のScenario一覧を検出したため再スキャンします。");
            return false;
        }

        try
        {
            var cachedScenarios = new List<BveScenarioInfo>(cached.Scenarios);
            var cachedVehicles = new List<BveVehicleCatalogEntry>(cached.Vehicles);
            var cachedDiagnostics = cached.Diagnostics == null
                ? new List<string>() : new List<string>(cached.Diagnostics);
            session.ApplyCachedCatalogResults(
                cachedScenarios, cachedVehicles, cachedDiagnostics);
            ClearScenarioPreviewCache();
            ApplyCatalogResults(new List<BveScenarioInfo>(session.Scenarios));
            DateTime savedAt = new DateTime(cached.SavedAtUtcTicks, DateTimeKind.Utc);
            statusMessage = "保存済み一覧を表示しました（" +
                savedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm") +
                " 更新）。「一覧を更新」で再スキャンできます。";
            catalogProgress = 100f;
            catalogPhase = "キャッシュ表示";
            catalogCompleted = cachedScenarios.Count;
            catalogTotal = cachedScenarios.Count;
            catalogScanRunning = false;
            RefreshToolkitUI();
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[BVE Scenario Cache] 復元に失敗しました: " + ex.Message);
            return false;
        }
    }

    private void ResetFolderSelectionState()
    {
        searchText = string.Empty;
        vehicleSearchText = string.Empty;
        selectedScenarioIndex = -1;
        selectedRouteIndex = 0;
        selectedVehicleIndex = -1;
        selectedVehiclePath = string.Empty;
        scenarioList.SetFilter(string.Empty);
        session.VehiclePicker.SetFilter(string.Empty);
    }

    /// <summary>Receives the result from the Android SAF picker activity.</summary>
    public void OnSafFolderSelected(string treeUri)
    {
        AttachPersistedTreeUri(treeUri);
    }

    public void OnSafFolderPickerCancelled(string unused)
    {
        statusMessage = "フォルダー選択はキャンセルされました。";
        RefreshToolkitUI();
    }

    public void OnSafFolderPickerFailed(string message)
    {
        statusMessage = string.IsNullOrWhiteSpace(message)
            ? "フォルダーの読み取り権限を保存できませんでした。" : message;
        RefreshToolkitUI();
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
        if (!session.IsAttached)
        {
            statusMessage = "Scenarios フォルダーを先に選択してください。";
            RefreshToolkitUI();
            return;
        }
        BeginCatalogScan();
    }

    private void BeginCatalogScan(bool preserveCurrentCatalog = false)
    {
        if (!session.IsAttached) return;
        if (catalogScanCoroutine != null)
        {
            cancelCatalogScan = true;
            StopCoroutine(catalogScanCoroutine);
            var previousScan = activeCatalogScan as IDisposable;
            if (previousScan != null) previousScan.Dispose();
            activeCatalogScan = null;
            catalogScanCoroutine = null;
        }
        ClearScenarioPreviewCache();
        if (!preserveCurrentCatalog)
        {
            scenarioList.SetScenarios(null);
            selectedScenarioIndex = -1;
            selectedRouteIndex = 0;
            selectedVehicleIndex = -1;
            selectedVehiclePath = string.Empty;
        }
        cancelCatalogScan = false;
        catalogScanRunning = true;
        catalogProgress = 0f;
        catalogPhase = "ファイル一覧を取得中";
        catalogCompleted = 0;
        catalogTotal = -1;
        statusMessage = "Scenarios フォルダーを確認しています…";
        catalogScanCoroutine = StartCoroutine(RunCatalogScan());
        RefreshToolkitUI();
    }

    private IEnumerator RunCatalogScan()
    {
        var found = new List<BveScenarioInfo>();
        var diagnostics = new List<string>();
        System.Collections.IEnumerator scan = BveScenarioCatalog.ScanIncrementally(
            session.AttachedTree, found, diagnostics,
            (phase, completed, total) =>
            {
                catalogPhase = phase;
                catalogCompleted = completed;
                catalogTotal = total;
                if (string.Equals(phase, "シナリオ情報を確認中",
                    StringComparison.Ordinal))
                {
                    catalogProgress = total <= 0 ? 30f :
                        30f + 60f * completed / total;
                }
                else if (string.Equals(phase, "シナリオ一覧を作成中",
                    StringComparison.Ordinal))
                {
                    catalogProgress = 92f;
                }
                else
                {
                    // SAF exposes the current directory cursor position while
                    // the full recursive tree size is still unknown.
                    var treeProgress = session.AttachedTree as IBveScenarioTreeProgress;
                    catalogProgress = treeProgress == null ? 0f :
                        Mathf.Clamp(treeProgress.CurrentDirectoryProgressPercent * 0.3f,
                            0f, 30f);
                }
            });
        activeCatalogScan = scan;

        bool failed = false;
        string failureMessage = string.Empty;
        // SAF reads and UTF decoding can allocate large temporary buffers.
        // Process one file per frame so the UI remains responsive and memory
        // pressure is spread across frames rather than spiking in a 32-file batch.
        const int maximumScanStepsPerFrame = 1;
        while (!cancelCatalogScan)
        {
            bool hasNext = true;
            int stepsThisFrame = 0;
            while (!cancelCatalogScan && stepsThisFrame < maximumScanStepsPerFrame)
            {
                try
                {
                    hasNext = scan.MoveNext();
                }
                catch (Exception ex)
                {
                    failed = true;
                    failureMessage = ex.Message;
                    Debug.LogException(ex);
                }

                if (failed || !hasNext) break;
                stepsThisFrame++;
            }

            if (failed || !hasNext) break;
            RefreshCatalogProgressUI();
            yield return null;
        }
        var disposable = scan as IDisposable;
        if (disposable != null) disposable.Dispose();
        activeCatalogScan = null;

        if (cancelCatalogScan)
        {
            catalogScanRunning = false;
            catalogScanCoroutine = null;
            statusMessage = "Scenarios の読み込みをキャンセルしました。";
            catalogPhase = string.Empty;
            RefreshToolkitUI();
            yield break;
        }

        if (failed)
        {
            catalogScanRunning = false;
            catalogScanCoroutine = null;
            scenarioList.SetScenarios(null);
            statusMessage = "一覧を読み込めません: " + failureMessage;
            catalogPhase = string.Empty;
            RefreshToolkitUI();
            yield break;
        }

        catalogPhase = "車両ファイルを確認中";
        catalogProgress = 90f;
        RefreshCatalogProgressUI();
        try
        {
            session.ApplyScenarioCatalogResults(found, diagnostics);
        }
        catch (Exception ex)
        {
            catalogScanRunning = false;
            catalogScanCoroutine = null;
            scenarioList.SetScenarios(null);
            statusMessage = "Scenario一覧を確定できません: " + ex.Message;
            catalogPhase = string.Empty;
            Debug.LogException(ex);
            RefreshToolkitUI();
            yield break;
        }

        var scannedVehicles = new List<BveVehicleCatalogEntry>();
            var vehicleDiagnostics = new List<string>();
            System.Collections.IEnumerator vehicleScan =
                BveVehicleCatalog.ScanReferencedIncrementally(
                    session.AttachedTree, found, scannedVehicles, vehicleDiagnostics,
                    (completed, total) =>
                    {
                        catalogPhase = "車両ファイルを確認中";
                        catalogCompleted = completed;
                        catalogTotal = total;
                        catalogProgress = total <= 0 ? 95f :
                            90f + 5f * completed / total;
                    });

            while (!cancelCatalogScan)
            {
                bool hasNext;
                try { hasNext = vehicleScan.MoveNext(); }
                catch (Exception ex)
                {
                    failed = true;
                    failureMessage = ex.Message;
                    Debug.LogException(ex);
                    break;
                }

                if (!hasNext) break;
                RefreshCatalogProgressUI();
                yield return null;
            }

            var vehicleDisposable = vehicleScan as IDisposable;
            if (vehicleDisposable != null) vehicleDisposable.Dispose();

            if (cancelCatalogScan)
            {
                catalogScanRunning = false;
                catalogScanCoroutine = null;
                statusMessage = "Scenarios の読み込みをキャンセルしました。";
                catalogPhase = string.Empty;
                RefreshToolkitUI();
                yield break;
            }
            if (failed)
            {
                catalogScanRunning = false;
                catalogScanCoroutine = null;
                scenarioList.SetScenarios(null);
                statusMessage = "Vehicle ファイルを確認できません: " + failureMessage;
                catalogPhase = string.Empty;
                RefreshToolkitUI();
                yield break;
            }

        try
        {
            session.ApplyVehicleCatalogResults(scannedVehicles, vehicleDiagnostics);
            ApplyCatalogResults(new List<BveScenarioInfo>(session.Scenarios));
            BveScenarioCatalogCache.Save(
                PlayerPrefs.GetString(SelectedTreeUriPreferenceKey, string.Empty),
                session.Scenarios, session.VehicleFiles,
                session.ScenarioCatalogDiagnostics);
            catalogProgress = 100f;
            catalogPhase = "読み込み完了";
            catalogScanRunning = false;
            catalogScanCoroutine = null;
            RefreshCatalogProgressUI();
        }
        catch (Exception ex)
        {
            catalogScanRunning = false;
            catalogScanCoroutine = null;
            scenarioList.SetScenarios(null);
            statusMessage = "一覧を更新できません: " + ex.Message;
            catalogPhase = string.Empty;
            Debug.LogException(ex);
        }
        RefreshToolkitUI();
    }

    private void ApplyCatalogResults(List<BveScenarioInfo> found)
    {
        scenarioList.SetScenarios(found);
        selectedScenarioIndex = scenarioList.SelectedIndex;
        selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(
            scenarioList.SelectedScenario);
        selectedVehiclePath = session.VehiclePicker.SelectedEntry == null
            ? string.Empty : session.VehiclePicker.SelectedEntry.RelativePath;
        selectedVehicleIndex = string.IsNullOrEmpty(selectedVehiclePath)
            ? -1 : FindVehicleFileIndex(selectedVehiclePath);
        IList<string> diagnostics = session.ScenarioCatalogDiagnostics;
        var excludedDiagnostics = new List<string>();
        for (int i = 0; i < diagnostics.Count; i++)
        {
            if (diagnostics[i] != null &&
                diagnostics[i].StartsWith("選択対象外:", StringComparison.Ordinal))
                excludedDiagnostics.Add(diagnostics[i]);
        }

        if (found.Count == 0)
        {
            statusMessage = "解析したシナリオはありますが、Route / Vehicle の条件で一覧から除外されました。";
            // The scan summary and parser samples used to occupy the first
            // diagnostic slots, hiding the actual reason every scenario was
            // filtered out. Prioritize the selection failures on the device.
            for (int i = 0; i < Math.Min(excludedDiagnostics.Count, 5); i++)
                statusMessage += "\n" + excludedDiagnostics[i];

            if (excludedDiagnostics.Count > 5)
                statusMessage += "\nほか " + (excludedDiagnostics.Count - 5) +
                    " 件も同じ条件で除外されています。";
        }
        else
        {
            statusMessage = found.Count + " 件のシナリオを読み込みました。";
            if (excludedDiagnostics.Count > 0)
            {
                statusMessage += " 条件不一致で " + excludedDiagnostics.Count +
                    " 件を除外しました。";
                // Keep the actual rejection reasons visible even when some
                // scenarios remain. Otherwise a whole route package can vanish
                // behind a count-only message and the cause cannot be diagnosed
                // on an Android device without attaching a debugger.
                for (int i = 0; i < Math.Min(excludedDiagnostics.Count, 5); i++)
                    statusMessage += "\n" + excludedDiagnostics[i];
                if (excludedDiagnostics.Count > 5)
                    statusMessage += "\nほか " + (excludedDiagnostics.Count - 5) +
                        " 件も同じ条件で除外されています。";
            }
        }
    }

    private void RefreshCatalogProgressUI()
    {
#if UNITY_2021_3_OR_NEWER
        if (launchInProgress)
        {
            if (toolkitProgressFill != null)
                toolkitProgressFill.style.width = new Length(
                    Mathf.Clamp(launchProgress, 0f, 100f), LengthUnit.Percent);
            if (toolkitProgressLabel != null)
                toolkitProgressLabel.text = launchPhase + "  " +
                    Mathf.RoundToInt(launchProgress) + "%";
            if (toolkitCancelButton != null)
                toolkitCancelButton.SetEnabled(false);
            return;
        }

        if (toolkitProgressFill != null)
            toolkitProgressFill.style.width = new Length(
                Mathf.Clamp(catalogProgress, 0f, 100f), LengthUnit.Percent);
        if (toolkitProgressLabel != null)
        {
            string count = catalogTotal < 0
                ? catalogCompleted.ToString("N0") + " 件確認"
                : catalogCompleted.ToString("N0") + " / " +
                    catalogTotal.ToString("N0") + " 件";
            string percent;
            if (catalogTotal >= 0)
            {
                percent = Mathf.RoundToInt(catalogProgress) + "%";
            }
            else
            {
                var treeProgress = session.AttachedTree as IBveScenarioTreeProgress;
                percent = treeProgress == null
                    ? "進捗率を集計中"
                    : "現在のフォルダー " +
                        treeProgress.CurrentDirectoryProgressPercent + "%";
            }
            toolkitProgressLabel.text = catalogPhase + "  " + count +
                "  " + percent;
        }
        if (toolkitCancelButton != null)
            toolkitCancelButton.SetEnabled(catalogScanRunning);
#endif
    }
    private void CancelCatalogScan()
    {
        if (!catalogScanRunning) return;
        cancelCatalogScan = true;
        statusMessage = "読み込みをキャンセルしています…";
        RefreshToolkitUI();
    }

#if UNITY_2021_3_OR_NEWER
    private void BuildToolkitUI()
    {
        try
        {
            toolkitDocument = BveRuntimeUiToolkit.CreateDocument(
                transform, "BVE Scenario Selection UI",
                BveRuntimeUiToolkit.ScenarioMenuSortingOrder,
                out toolkitPanelSettings);
            toolkitRoot = toolkitDocument.rootVisualElement;
            BveRuntimeUiToolkit.ConfigureFullScreenRoot(
                toolkitRoot, new Color(0.025f, 0.04f, 0.065f, 1f));

            // Use separate, fixed rows for the title and actions. The previous
            // single horizontal row allowed long Japanese button captions to
            // overlap the heading on smaller Android displays.
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Column;
            header.style.flexShrink = 0;
            header.style.marginBottom = 8;
            var heading = BveRuntimeUiToolkit.CreateLabel(
                "BVE 5.8 ANDROID  /  シナリオ選択", 28, true);
            heading.style.minHeight = 40;
            heading.style.flexShrink = 0;
            header.Add(heading);

            header.Add(BveRuntimeUiToolkit.CreateLabel(
                "シナリオを選択して運転を開始できます。  " +
                    BveRuntimeUiToolkit.BuildId, 17, false));
            toolkitRoot.Add(header);

            // One translucent settings entry point, centered at the top of
            // the screen. Folder and graphics options live inside this panel.
            toolkitSettingsButton = BveRuntimeUiToolkit.CreateButton(
                "⚙  設定", ToggleSettingsPanel);
            toolkitSettingsButton.style.position = Position.Absolute;
            toolkitSettingsButton.style.left = new Length(42, LengthUnit.Percent);
            toolkitSettingsButton.style.top = 8;
            toolkitSettingsButton.style.width = new Length(16, LengthUnit.Percent);
            toolkitSettingsButton.style.height = 48;
            toolkitSettingsButton.style.backgroundColor =
                new Color(0.12f, 0.18f, 0.24f, 0.72f);
            toolkitSettingsButton.style.fontSize = 19;
            toolkitRoot.Add(toolkitSettingsButton);

            toolkitSettingsPanel = BveRuntimeUiToolkit.CreatePanel(
                new Color(0.025f, 0.045f, 0.07f, 0.94f));
            toolkitSettingsPanel.style.position = Position.Absolute;
            toolkitSettingsPanel.style.left = new Length(10, LengthUnit.Percent);
            toolkitSettingsPanel.style.right = new Length(10, LengthUnit.Percent);
            toolkitSettingsPanel.style.top = 62;
            toolkitSettingsPanel.style.height = new Length(78, LengthUnit.Percent);
            toolkitSettingsPanel.style.display = DisplayStyle.None;

            var settingsScroll = new ScrollView();
            settingsScroll.style.flexGrow = 1;
            settingsScroll.style.minHeight = 0;
            settingsScroll.Add(BveRuntimeUiToolkit.CreateLabel("設定", 24, true));

            var settingsTabs = new VisualElement();
            settingsTabs.style.flexDirection = FlexDirection.Row;
            settingsTabs.style.flexShrink = 0;
            settingsTabs.style.marginBottom = 8;
            var folderTab = BveRuntimeUiToolkit.CreateSettingsButton("フォルダー", () =>
                ShowSettingsTab(settingsScroll, "folder"));
            var graphicsTab = BveRuntimeUiToolkit.CreateSettingsButton("グラフィック", () =>
                ShowSettingsTab(settingsScroll, "graphics"));
            var cabTab = BveRuntimeUiToolkit.CreateSettingsButton("運転台", () =>
                ShowSettingsTab(settingsScroll, "cab"));
            var timeTab = BveRuntimeUiToolkit.CreateSettingsButton("時間", () =>
                ShowSettingsTab(settingsScroll, "time"));
            folderTab.style.flexGrow = 1;
            graphicsTab.style.flexGrow = 1;
            cabTab.style.flexGrow = 1;
            timeTab.style.flexGrow = 1;
            settingsTabs.Add(folderTab);
            settingsTabs.Add(graphicsTab);
            settingsTabs.Add(cabTab);
            settingsTabs.Add(timeTab);
            settingsScroll.Add(settingsTabs);

            var folderPage = new VisualElement();
            folderPage.name = "settings-folder-page";
            folderPage.Add(BveRuntimeUiToolkit.CreateLabel("フォルダー・シナリオ", 19, true));
            Button chooseFolderButton = BveRuntimeUiToolkit.CreateSettingsButton(
                "Scenarios フォルダーを選択 / 変更", OpenScenariosFolderPicker);
            folderPage.Add(chooseFolderButton);
            Button refreshButton = BveRuntimeUiToolkit.CreateSettingsButton(
                "シナリオ一覧を再読み込み", RefreshCatalog);
            folderPage.Add(refreshButton);
            folderPage.Add(BveRuntimeUiToolkit.CreateLabel(
                "設定は変更時に端末へ保存されます。", 14, false));

            var graphicsPage = new VisualElement();
            graphicsPage.name = "settings-graphics-page";
            graphicsPage.Add(BveRuntimeUiToolkit.CreateLabel("グラフィック", 19, true));
            BveGraphicsSettingsRuntime graphicsSettings =
                BveGraphicsSettingsRuntime.Active;
            if (graphicsSettings != null)
                graphicsSettings.AddSettingsControls(graphicsPage);
            else
                graphicsPage.Add(BveRuntimeUiToolkit.CreateLabel(
                    "グラフィック設定を初期化できませんでした。", 16));

            var timePage = new VisualElement();
            timePage.name = "settings-time-page";
            timePage.Add(BveRuntimeUiToolkit.CreateLabel("時間・時間帯", 19, true));
            BveDayNightLightingRuntime dayNightSettings =
                BveDayNightLightingRuntime.Active;
            if (dayNightSettings != null)
                dayNightSettings.AddSettingsControls(timePage);
            else
                timePage.Add(BveRuntimeUiToolkit.CreateLabel(
                    "時間設定を初期化できませんでした。", 16));

            var cabPage = new VisualElement();
            cabPage.name = "settings-cab-page";
            cabPage.Add(BveRuntimeUiToolkit.CreateLabel("運転台", 19, true));
            BveCabDisplaySettingsRuntime cabSettings =
                BveCabDisplaySettingsRuntime.Active;
            if (cabSettings != null)
                cabSettings.AddSettingsControls(cabPage);
            else
                cabPage.Add(BveRuntimeUiToolkit.CreateLabel(
                    "運転台設定を初期化できませんでした。", 16));

            settingsScroll.Add(folderPage);
            settingsScroll.Add(graphicsPage);
            settingsScroll.Add(cabPage);
            settingsScroll.Add(timePage);
            toolkitSettingsPanel.Add(settingsScroll);
            ShowSettingsTab(settingsScroll, "folder");

            Button closeSettingsButton = BveRuntimeUiToolkit.CreateSettingsButton(
                "閉じる", ToggleSettingsPanel);
            toolkitSettingsPanel.Add(closeSettingsButton);
            toolkitRoot.Add(toolkitSettingsPanel);

            toolkitStatusLabel = BveRuntimeUiToolkit.CreateLabel(
                statusMessage, 18, false);
            toolkitStatusLabel.style.marginBottom = 6;
            toolkitStatusLabel.style.flexShrink = 0;
            toolkitRoot.Add(toolkitStatusLabel);

            toolkitProgressTrack = new VisualElement();
            toolkitProgressTrack.style.height = 12;
            toolkitProgressTrack.style.minHeight = 12;
            toolkitProgressTrack.style.marginBottom = 3;
            toolkitProgressTrack.style.flexShrink = 0;
            toolkitProgressTrack.style.backgroundColor = new Color(0.12f, 0.16f, 0.21f, 1f);
            toolkitProgressFill = new VisualElement();
            toolkitProgressFill.style.height = 12;
            toolkitProgressFill.style.width = new Length(0f, LengthUnit.Percent);
            toolkitProgressFill.style.backgroundColor = new Color(0.12f, 0.68f, 0.43f, 1f);
            toolkitProgressTrack.Add(toolkitProgressFill);
            toolkitRoot.Add(toolkitProgressTrack);

            var progressRow = new VisualElement();
            progressRow.style.flexDirection = FlexDirection.Row;
            progressRow.style.alignItems = Align.Center;
            progressRow.style.marginBottom = 8;
            progressRow.style.flexShrink = 0;
            toolkitProgressLabel = BveRuntimeUiToolkit.CreateLabel(
                "待機中", 16, false);
            toolkitProgressLabel.style.flexGrow = 1;
            toolkitProgressLabel.style.minWidth = 0;
            progressRow.Add(toolkitProgressLabel);
            toolkitCancelButton = BveRuntimeUiToolkit.CreateButton(
                "キャンセル", CancelCatalogScan);
            toolkitCancelButton.style.minWidth = 132;
            toolkitCancelButton.style.height = 46;
            toolkitCancelButton.style.fontSize = 17;
            toolkitCancelButton.SetEnabled(false);
            progressRow.Add(toolkitCancelButton);
            toolkitRoot.Add(progressRow);

            toolkitSearchField = new TextField("シナリオ検索");
            toolkitSearchField.value = searchText;
            toolkitSearchField.style.fontSize = 18;
            toolkitSearchField.style.minHeight = 48;
            toolkitSearchField.style.marginBottom = 8;
            toolkitSearchField.style.flexShrink = 0;
            toolkitSearchField.RegisterValueChangedCallback(evt =>
            {
                searchText = evt.newValue ?? string.Empty;
                scenarioList.SetFilter(searchText);
                selectedScenarioIndex = scenarioList.SelectedIndex;
                selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(
                    scenarioList.SelectedScenario);
                RefreshToolkitUI();
            });
            toolkitRoot.Add(toolkitSearchField);

            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            body.style.minHeight = 0;

            var leftPanel = BveRuntimeUiToolkit.CreatePanel(
                new Color(0.055f, 0.085f, 0.12f, 1f));
            leftPanel.style.width = new Length(42, LengthUnit.Percent);
            leftPanel.style.flexGrow = 1;
            leftPanel.style.flexDirection = FlexDirection.Column;
            leftPanel.Add(BveRuntimeUiToolkit.CreateLabel("シナリオ一覧", 21, true));
            toolkitScenarioCards = new ScrollView();
            toolkitScenarioCards.style.flexGrow = 1;
            toolkitScenarioCards.style.minHeight = 0;
            leftPanel.Add(toolkitScenarioCards);
            body.Add(leftPanel);

            var rightPanel = BveRuntimeUiToolkit.CreatePanel(
                new Color(0.065f, 0.095f, 0.13f, 1f));
            rightPanel.style.width = new Length(58, LengthUnit.Percent);
            rightPanel.style.flexGrow = 1;
            rightPanel.style.flexDirection = FlexDirection.Column;
            rightPanel.Add(BveRuntimeUiToolkit.CreateLabel("シナリオ詳細", 21, true));
            toolkitDetails = new ScrollView();
            toolkitDetails.style.flexGrow = 1;
            toolkitDetails.style.minHeight = 0;
            rightPanel.Add(toolkitDetails);
            body.Add(rightPanel);
            toolkitRoot.Add(body);

            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.FlexEnd;
            footer.style.alignItems = Align.Center;
            footer.style.marginTop = 8;
            footer.style.flexShrink = 0;
            toolkitLaunchButton = BveRuntimeUiToolkit.CreateButton(
                "選択したシナリオで運転開始", () =>
                {
                    StartSelectedRoute();
                    RefreshToolkitUI();
                });
            toolkitLaunchButton.style.width = new Length(100, LengthUnit.Percent);
            toolkitLaunchButton.style.minWidth = 240;
            toolkitLaunchButton.style.height = 58;
            toolkitLaunchButton.style.fontSize = 20;
            footer.Add(toolkitLaunchButton);
            toolkitRoot.Add(footer);

            // The settings panel is created before the main content so its
            // controls can be prepared early. UI Toolkit paints later siblings
            // above earlier ones, however, so explicitly raise the panel after
            // the home screen is complete; otherwise the cards/details/footer
            // intercept taps intended for settings.
            if (toolkitSettingsPanel != null)
                toolkitSettingsPanel.BringToFront();
            if (toolkitSettingsButton != null)
                toolkitSettingsButton.BringToFront();

            RefreshToolkitUI();
        }
        catch (Exception ex)
        {
            statusMessage = "画面の初期化に失敗しました: " + ex.Message;
            Debug.LogException(ex);
        }
    }

    private void ToggleSettingsPanel()
    {
        settingsVisible = !settingsVisible;
        if (toolkitSettingsPanel != null)
            toolkitSettingsPanel.style.display = settingsVisible
                ? DisplayStyle.Flex : DisplayStyle.None;
        if (settingsVisible)
        {
            // A visible modal must remain the topmost element in its panel.
            if (toolkitSettingsPanel != null)
                toolkitSettingsPanel.BringToFront();
            if (toolkitSettingsButton != null)
                toolkitSettingsButton.BringToFront();
        }
    }

    private static void ShowSettingsTab(VisualElement settingsScroll, string tab)
    {
        if (settingsScroll == null) return;
        VisualElement folder = settingsScroll.Q<VisualElement>("settings-folder-page");
        VisualElement graphics = settingsScroll.Q<VisualElement>("settings-graphics-page");
        VisualElement cab = settingsScroll.Q<VisualElement>("settings-cab-page");
        VisualElement time = settingsScroll.Q<VisualElement>("settings-time-page");
        if (folder != null) folder.style.display = tab == "folder"
            ? DisplayStyle.Flex : DisplayStyle.None;
        if (graphics != null) graphics.style.display = tab == "graphics"
            ? DisplayStyle.Flex : DisplayStyle.None;
        if (cab != null) cab.style.display = tab == "cab"
            ? DisplayStyle.Flex : DisplayStyle.None;
        if (time != null) time.style.display = tab == "time"
            ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void RefreshToolkitUI()
    {
        if (toolkitRoot == null || toolkitScenarioCards == null ||
            toolkitDetails == null)
            return;

        toolkitRoot.style.display = driving ? DisplayStyle.None : DisplayStyle.Flex;
        if (toolkitStatusLabel != null)
            toolkitStatusLabel.text = statusMessage ?? string.Empty;
        RefreshCatalogProgressUI();

        toolkitScenarioCards.Clear();
        if (!session.IsAttached)
        {
            toolkitScenarioCards.Add(BveRuntimeUiToolkit.CreateLabel(
                "Scenarios フォルダーを選択してください。", 20));
            toolkitScenarioCards.Add(BveRuntimeUiToolkit.CreateLabel(
                "選択したフォルダー内のBVE Scenario形式の .txt を検索します。", 17));
        }
        else
        {
            IList<BveScenarioInfo> entries = scenarioList.VisibleScenarios;
            for (int i = 0; i < entries.Count; i++)
            {
                int itemIndex = i;
                BveScenarioInfo info = entries[i];
                string title = string.IsNullOrWhiteSpace(info.Title)
                    ? info.SourceName : info.Title;
                string cardText = title +
                    (string.IsNullOrWhiteSpace(info.RouteTitle) ? "" : "\n" + info.RouteTitle) +
                    "\n作者: " + (string.IsNullOrWhiteSpace(info.Author) ? "情報なし" : info.Author) +
                    "\nRoute: " + GetDefaultReferenceLabel(info.ResolvedRoutes, "未指定") +
                    "\nVehicle: " + GetDefaultReferenceLabel(info.ResolvedVehicles, "未指定");

                var card = new VisualElement();
                card.style.flexDirection = FlexDirection.Row;
                card.style.alignItems = Align.Center;
                card.style.minHeight = 116;
                card.style.marginLeft = 4;
                card.style.marginRight = 4;
                card.style.marginTop = 4;
                card.style.marginBottom = 4;
                card.style.paddingLeft = 6;
                card.style.paddingRight = 6;
                card.style.backgroundColor = itemIndex == scenarioList.SelectedIndex
                    ? new Color(0.12f, 0.31f, 0.42f, 1f)
                    : new Color(0.09f, 0.14f, 0.19f, 1f);

                var previewElement = new Image();
                Texture2D previewTexture = GetScenarioPreview(info);
                previewElement.image = previewTexture;
                previewElement.scaleMode = ScaleMode.ScaleAndCrop;
                previewElement.style.width = 148;
                previewElement.style.height = 96;
                previewElement.style.flexShrink = 0;
                previewElement.pickingMode = PickingMode.Ignore;
                card.Add(previewElement);

                Button cardButton = BveRuntimeUiToolkit.CreateButton(cardText, () =>
                {
                    scenarioList.Select(itemIndex);
                    selectedScenarioIndex = scenarioList.SelectedIndex;
                    selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(info);
                    statusMessage = "選択中: " +
                        (string.IsNullOrWhiteSpace(info.Title) ? info.SourceName : info.Title);
                    RefreshToolkitUI();
                });
                cardButton.style.flexGrow = 1;
                cardButton.style.height = 108;
                cardButton.style.fontSize = 18;
                cardButton.style.unityTextAlign = TextAnchor.MiddleLeft;
                card.Add(cardButton);
                toolkitScenarioCards.Add(card);
            }

            if (entries.Count == 0)
                toolkitScenarioCards.Add(BveRuntimeUiToolkit.CreateLabel(
                    "シナリオが見つかりません。検索条件またはフォルダーを確認してください。", 18));
        }

        toolkitDetails.Clear();
        BveScenarioInfo selected = scenarioList.SelectedScenario;
        if (selected == null)
        {
            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(
                "左側のシナリオを選択してください。", 19));
        }
        else
        {
            string title = string.IsNullOrWhiteSpace(selected.Title)
                ? selected.SourceName : selected.Title;
            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(title, 24, true));
            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(
                "路線: " + (selected.RouteTitle ?? string.Empty), 18));
            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(
                "作者: " + (selected.Author ?? string.Empty), 18));
            if (!string.IsNullOrWhiteSpace(selected.Comment))
                toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(selected.Comment, 17));

            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(
                "使用するRoute: " + GetDefaultReferenceLabel(
                    selected.ResolvedRoutes, "未指定"), 18));
            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(
                "使用するVehicle: " + GetDefaultReferenceLabel(
                    selected.ResolvedVehicles, "未指定"), 18));
            toolkitDetails.Add(BveRuntimeUiToolkit.CreateLabel(
                "RouteとVehicleはシナリオの指定に従って自動的に読み込みます。", 16));
        }

        if (toolkitLaunchButton != null)
        {
            bool hasRoute = selected != null &&
                BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(selected) >= 0;
            bool hasVehicle = selected != null &&
                BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(selected) >= 0;
            toolkitLaunchButton.SetEnabled(
                session.IsAttached && hasRoute && hasVehicle && !launchInProgress);
            toolkitLaunchButton.text = launchInProgress
                ? "読み込み中です…" : "選択したシナリオで運転開始";
        }
    }

    private void OnDestroyToolkitUI()
    {
        if (toolkitPanelSettings != null)
            Destroy(toolkitPanelSettings);
        toolkitPanelSettings = null;
        toolkitDocument = null;
        toolkitRoot = null;
    }
#endif

#if !UNITY_2021_3_OR_NEWER
    private void OnGUI()
    {
        EnsureRuntimeSkin();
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

        DrawSolidPanel(new Rect(left, y, width, Screen.height - margin * 2f),
            new Color(0.035f, 0.055f, 0.085f, 1f));
        GUI.Label(new Rect(left + 12f, y + 4f, width - 24f, 28f),
            "BVE 5.8 Android  |  シナリオ選択");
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
                "Scenarios フォルダーを選択すると、起動可能なシナリオが表示されます。");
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
                selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(
                    scenarioList.SelectedScenario);
            }
            y += 38f;

            float buttonY = Screen.height - margin - 48f;
            float contentTop = y;
            float viewportHeight = Math.Max(80f, buttonY - contentTop - 8f);
            BveScenarioInfo selected = scenarioList.SelectedScenario;
            const float scenarioCardHeight = 146f;
            int scenarioRows = Math.Max(1, scenarioList.VisibleScenarios.Count);
            float contentHeight = 24f + scenarioRows * scenarioCardHeight + 24f;
            portraitContentScrollPosition = GUI.BeginScrollView(
                new Rect(left + 8f, contentTop, width - 16f, viewportHeight),
                portraitContentScrollPosition,
                new Rect(0f, 0f, width - 36f,
                    Math.Max(viewportHeight, contentHeight)));
            float contentY = 0f;
            GUI.Label(new Rect(4f, contentY, width - 40f, 24f), "シナリオ一覧");
            contentY += 24f;
            DrawScenarioRows(4f, ref contentY, width - 40f, scenarioCardHeight);

            if (selected != null)
            {
                GUI.Label(new Rect(4f, contentY, width - 40f, 24f),
                    "選択中: " + (selected.Title ?? selected.SourceName));
                contentY += 26f;
                GUI.Label(new Rect(4f, contentY, width - 40f, 24f),
                    "Route: " + GetDefaultReferenceLabel(selected.ResolvedRoutes, "未指定"));
                contentY += 26f;
                GUI.Label(new Rect(4f, contentY, width - 40f, 24f),
                    "Vehicle: " + GetDefaultReferenceLabel(selected.ResolvedVehicles, "未指定"));
            }
            GUI.EndScrollView();
            GUI.enabled = !launchInProgress;
            if (GUI.Button(new Rect(left + 12f, buttonY, width - 24f, 38f),
                launchInProgress ? "読み込み中です…" : "選択したシナリオで運転開始"))
                StartSelectedRoute();
            GUI.enabled = true;
        }

        GUI.Label(new Rect(left + 12f, Screen.height - margin - 78f,
            width - 24f, 28f), statusMessage);
    }

#endif

    private void DrawLandscapePicker()
    {
        // Original arcade-railway presentation: dark control-room palette,
        // large route preview, readable scenario list and a clear launch action.
        float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.65f);
        float margin = 18f * scale;
        float headerHeight = 62f * scale;
        float footerHeight = 58f * scale;
        float gap = 14f * scale;
        float bodyTop = margin + headerHeight + 10f * scale;
        float bodyBottom = Screen.height - margin - footerHeight;
        float bodyHeight = Math.Max(120f, bodyBottom - bodyTop);
        float bodyWidth = Screen.width - margin * 2f;
        float leftWidth = bodyWidth * 0.39f;
        float rightWidth = bodyWidth - leftWidth - gap;
        float rightX = margin + leftWidth + gap;
        float titleSize = 22f * scale;
        float textSize = 15f * scale;

        GUI.color = new Color(0.035f, 0.055f, 0.085f, 1f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.color = new Color(0.055f, 0.09f, 0.14f, 1f);
        DrawSolidPanel(new Rect(margin, margin, bodyWidth, headerHeight), GUI.color);
        GUI.color = Color.white;
        GUIStyle logo = new GUIStyle();
        logo.fontSize = Mathf.RoundToInt(titleSize);
        logo.fontStyle = FontStyle.Bold;
        logo.normal.textColor = new Color(0.94f, 0.97f, 1f);
        GUI.Label(new Rect(margin + 18f * scale, margin + 7f * scale,
            bodyWidth * 0.55f, 30f * scale), "BVE 5.8  |  SCENARIO SELECT", logo);
        GUIStyle subtitle = new GUIStyle();
        subtitle.fontSize = Mathf.RoundToInt(11f * scale);
        subtitle.normal.textColor = new Color(0.48f, 0.72f, 0.86f);
        GUI.Label(new Rect(margin + 20f * scale, margin + 36f * scale,
            bodyWidth * 0.6f, 18f * scale), "SCENARIO TERMINAL  /  運転するシナリオを選択", subtitle);

        float buttonWidth = 142f * scale;
        if (GUI.Button(new Rect(Screen.width - margin - buttonWidth,
            margin + 15f * scale, buttonWidth, 32f * scale),
            session.IsAttached ? "フォルダー変更" : "フォルダー選択"))
            OpenScenariosFolderPicker();
        if (session.IsAttached && GUI.Button(new Rect(
            Screen.width - margin - buttonWidth * 2f - 8f * scale,
            margin + 15f * scale, buttonWidth, 32f * scale), "一覧を更新"))
            RefreshCatalog();

        GUI.color = new Color(0.075f, 0.105f, 0.15f, 1f);
        DrawSolidPanel(new Rect(margin, bodyTop, leftWidth, bodyHeight), GUI.color);
        DrawSolidPanel(new Rect(rightX, bodyTop, rightWidth, bodyHeight), GUI.color);
        GUI.color = Color.white;

        GUIStyle section = new GUIStyle();
        section.fontSize = Mathf.RoundToInt(16f * scale);
        section.fontStyle = FontStyle.Bold;
        section.normal.textColor = new Color(0.45f, 0.82f, 0.96f);
        GUI.Label(new Rect(margin + 16f * scale, bodyTop + 12f * scale,
            leftWidth - 30f * scale, 24f * scale), "シナリオ一覧  /  SCENARIOS", section);

        float searchY = bodyTop + 42f * scale;
        string nextSearch = GUI.TextField(new Rect(margin + 14f * scale, searchY,
            leftWidth - 28f * scale, 30f * scale), searchText);
        if (!string.Equals(nextSearch, searchText, StringComparison.Ordinal))
        {
            searchText = nextSearch;
            scenarioList.SetFilter(searchText);
            selectedScenarioIndex = scenarioList.SelectedIndex;
            selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(
                scenarioList.SelectedScenario);
        }

        if (!session.IsAttached)
        {
            GUIStyle prompt = new GUIStyle();
            prompt.fontSize = Mathf.RoundToInt(textSize);
            prompt.wordWrap = true;
            prompt.normal.textColor = new Color(0.85f, 0.88f, 0.92f);
            GUI.Label(new Rect(margin + 20f * scale, searchY + 52f * scale,
                leftWidth - 40f * scale, 90f * scale),
                "Scenarios フォルダーを選択すると、起動可能なシナリオがここに表示されます。", prompt);
            DrawSelectionFooter(margin, bodyWidth, footerHeight, scale);
            return;
        }

        IList<BveScenarioInfo> scenarios = scenarioList.VisibleScenarios;
        float listTop = searchY + 40f * scale;
        float listHeight = Math.Max(60f, bodyTop + bodyHeight - listTop - 12f * scale);
        float cardHeight = 118f * scale;
        float cardGap = 7f * scale;
        float totalListHeight = Math.Max(listHeight, scenarios.Count * (cardHeight + cardGap));
        scenarioScrollPosition = GUI.BeginScrollView(
            new Rect(margin + 8f * scale, listTop, leftWidth - 16f * scale, listHeight),
            scenarioScrollPosition,
            new Rect(0f, 0f, leftWidth - 38f * scale, totalListHeight));
        float cardY = 0f;
        for (int i = 0; i < scenarios.Count; i++)
        {
            DrawScenarioCard(scenarios[i], i,
                new Rect(0f, cardY, leftWidth - 42f * scale, cardHeight));
            cardY += cardHeight + cardGap;
        }
        if (scenarios.Count == 0)
        {
            GUIStyle empty = new GUIStyle();
            empty.fontSize = Mathf.RoundToInt(textSize);
            empty.normal.textColor = new Color(0.8f, 0.82f, 0.86f);
            GUI.Label(new Rect(8f, 8f, leftWidth - 60f * scale, 56f * scale),
                "シナリオが見つかりません。BVE Scenario形式の .txt があるか確認してください。", empty);
        }
        GUI.EndScrollView();

        BveScenarioInfo selected = scenarioList.SelectedScenario;
        float detailX = rightX + 18f * scale;
        float detailWidth = rightWidth - 36f * scale;
        GUI.Label(new Rect(detailX, bodyTop + 12f * scale,
            detailWidth, 24f * scale), "SELECTED ROUTE  /  選択中のシナリオ", section);
        float previewY = bodyTop + 44f * scale;
        float previewHeight = bodyHeight * 0.48f;
        Rect previewRect = new Rect(detailX, previewY, detailWidth, previewHeight);
        GUI.color = new Color(0.025f, 0.04f, 0.06f, 1f);
        DrawSolidPanel(previewRect, GUI.color);
        GUI.color = Color.white;
        Texture2D preview = selected == null ? null : GetScenarioPreview(selected);
        if (preview != null)
            GUI.DrawTexture(new Rect(previewRect.x + 2f, previewRect.y + 2f,
                previewRect.width - 4f, previewRect.height - 4f), preview, ScaleMode.ScaleToFit);
        else
        {
            GUIStyle previewPlaceholder = new GUIStyle();
            previewPlaceholder.alignment = TextAnchor.MiddleCenter;
            previewPlaceholder.fontSize = Mathf.RoundToInt(18f * scale);
            previewPlaceholder.fontStyle = FontStyle.Bold;
            previewPlaceholder.normal.textColor = new Color(0.3f, 0.52f, 0.65f);
            GUI.Label(previewRect, "ROUTE PREVIEW\nシナリオ画像は未設定です", previewPlaceholder);
        }

        float infoY = previewY + previewHeight + 12f * scale;
        if (selected != null)
        {
            GUIStyle selectedTitle = new GUIStyle();
            selectedTitle.fontSize = Mathf.RoundToInt(20f * scale);
            selectedTitle.fontStyle = FontStyle.Bold;
            selectedTitle.normal.textColor = Color.white;
            string title = string.IsNullOrWhiteSpace(selected.Title)
                ? selected.SourceName : selected.Title;
            GUI.Label(new Rect(detailX, infoY, detailWidth, 30f * scale), title, selectedTitle);
            infoY += 32f * scale;
            GUIStyle details = new GUIStyle();
            details.fontSize = Mathf.RoundToInt(textSize);
            details.normal.textColor = new Color(0.78f, 0.84f, 0.9f);
            GUI.Label(new Rect(detailX, infoY, detailWidth, 22f * scale),
                "路線: " + (string.IsNullOrWhiteSpace(selected.RouteTitle) ? "名称未設定" : selected.RouteTitle), details);
            infoY += 23f * scale;
            GUI.Label(new Rect(detailX, infoY, detailWidth, 22f * scale),
                "作者: " + (string.IsNullOrWhiteSpace(selected.Author) ? "不明" : selected.Author), details);
            infoY += 23f * scale;
            GUI.Label(new Rect(detailX, infoY, detailWidth, 22f * scale),
                "Route: " + GetDefaultReferenceLabel(selected.ResolvedRoutes, "未指定"), details);
            infoY += 23f * scale;
            GUI.Label(new Rect(detailX, infoY, detailWidth, 22f * scale),
                "Vehicle: " + GetDefaultReferenceLabel(selected.ResolvedVehicles, "未指定"), details);
            infoY += 25f * scale;
            if (!string.IsNullOrWhiteSpace(selected.Comment))
            {
                GUI.Label(new Rect(detailX, infoY, detailWidth, 36f * scale),
                    selected.Comment, details);
            }
        }
        else
        {
            GUIStyle hint = new GUIStyle();
            hint.fontSize = Mathf.RoundToInt(textSize);
            hint.normal.textColor = new Color(0.78f, 0.84f, 0.9f);
            GUI.Label(new Rect(detailX, infoY, detailWidth, 44f * scale),
                "左の一覧からシナリオを選択してください。", hint);
        }

        DrawSelectionFooter(margin, bodyWidth, footerHeight, scale);
    }

    private void DrawSelectionFooter(float margin, float bodyWidth, float footerHeight, float scale)
    {
        float y = Screen.height - margin - footerHeight;
        GUI.color = new Color(0.055f, 0.09f, 0.14f, 1f);
        DrawSolidPanel(new Rect(margin, y, bodyWidth, footerHeight), GUI.color);
        GUI.color = Color.white;
        GUIStyle status = new GUIStyle();
        status.fontSize = Mathf.RoundToInt(12f * scale);
        status.normal.textColor = new Color(0.65f, 0.78f, 0.86f);
        GUI.Label(new Rect(margin + 14f * scale, y + 8f * scale,
            bodyWidth * 0.68f, 22f * scale), statusMessage, status);
        GUI.Label(new Rect(margin + 14f * scale, y + 30f * scale,
            bodyWidth * 0.68f, 18f * scale),
            "BVE 5.8 ANDROID  |  SCENARIO SELECTION", status);
        float buttonWidth = 220f * scale;
        BveScenarioInfo selected = scenarioList.SelectedScenario;
        bool hasValidRoute = selected != null &&
            BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(selected) >= 0;
        bool hasValidVehicle = selected != null &&
            BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(selected) >= 0;
        GUI.enabled = session.IsAttached && hasValidRoute &&
            hasValidVehicle && !launchInProgress;
        if (GUI.Button(new Rect(Screen.width - margin - buttonWidth - 12f * scale,
            y + 10f * scale, buttonWidth, 38f * scale), "選択したシナリオで運転開始"))
            StartSelectedRoute();
        GUI.enabled = true;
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
    // Draw solid UI panels with a texture instead of IMGUI Box. Some Android
    // player configurations can throw from GUI.Box while the Editor skin works.
    private static void DrawSolidPanel(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill);
        GUI.color = previous;
    }

    private void DrawScenarioCard(BveScenarioInfo info, int index, Rect rect)
    {
        if (info == null) return;
        bool selected = index == scenarioList.SelectedIndex;
        GUI.color = selected
            ? new Color(0.10f, 0.29f, 0.40f, 1f)
            : new Color(0.10f, 0.14f, 0.19f, 1f);
        DrawSolidPanel(rect, GUI.color);
        GUI.color = Color.white;

        // A card selects a Scenario only. Starting it is a separate action.
        if (GUI.Button(rect, string.Empty))
        {
            scenarioList.Select(index);
            selectedScenarioIndex = scenarioList.SelectedIndex;
            selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(info);
            routeScrollPosition = Vector2.zero;
            statusMessage = "選択中: " +
                (string.IsNullOrWhiteSpace(info.Title) ? info.SourceName : info.Title);
        }

        float scale = Mathf.Clamp(rect.height / 118f, 0.8f, 1.6f);
        float padding = 7f * scale;
        float imageWidth = Mathf.Min(116f * scale, rect.width * 0.34f);
        Rect imageRect = new Rect(rect.x + padding, rect.y + padding,
            Mathf.Max(48f, imageWidth), Mathf.Max(42f, rect.height - padding * 2f));
        Texture2D preview = GetScenarioPreview(info);
        if (preview != null)
            GUI.DrawTexture(imageRect, preview, ScaleMode.ScaleAndCrop);
        else
        {
            GUI.color = new Color(0.035f, 0.065f, 0.09f, 1f);
            DrawSolidPanel(imageRect, GUI.color);
            GUI.color = Color.white;
            GUIStyle noImage = new GUIStyle();
            noImage.alignment = TextAnchor.MiddleCenter;
            noImage.fontSize = Mathf.RoundToInt(12f * scale);
            noImage.fontStyle = FontStyle.Bold;
            noImage.normal.textColor = new Color(0.38f, 0.67f, 0.78f);
            GUI.Label(imageRect, "ROUTE\nPREVIEW", noImage);
        }

        float textX = imageRect.x + imageRect.width + 9f * scale;
        float textWidth = Mathf.Max(30f, rect.x + rect.width - textX - padding);
        float lineY = rect.y + 5f * scale;
        string title = string.IsNullOrWhiteSpace(info.Title)
            ? info.SourceName : info.Title;
        GUIStyle titleStyle = new GUIStyle();
        titleStyle.fontSize = Mathf.RoundToInt(16f * scale);
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = selected ? new Color(0.98f, 0.91f, 0.62f) : Color.white;
        GUI.Label(new Rect(textX, lineY, textWidth, 22f * scale),
            (selected ? "▶  " : "") + title, titleStyle);
        lineY += 23f * scale;

        GUIStyle detailStyle = new GUIStyle();
        detailStyle.fontSize = Mathf.RoundToInt(11f * scale);
        detailStyle.normal.textColor = new Color(0.76f, 0.83f, 0.88f);
        if (!string.IsNullOrWhiteSpace(info.RouteTitle))
        {
            GUI.Label(new Rect(textX, lineY, textWidth, 17f * scale),
                "路線: " + info.RouteTitle, detailStyle);
            lineY += 17f * scale;
        }
        GUI.Label(new Rect(textX, lineY, textWidth, 17f * scale),
            "作者: " + (string.IsNullOrWhiteSpace(info.Author) ? "情報なし" : info.Author), detailStyle);
        lineY += 17f * scale;
        GUI.Label(new Rect(textX, lineY, textWidth, 17f * scale),
            "Route: " + GetDefaultReferenceLabel(info.ResolvedRoutes, "未指定"), detailStyle);
        lineY += 17f * scale;
        GUI.Label(new Rect(textX, lineY, textWidth, 17f * scale),
            "Vehicle: " + GetDefaultReferenceLabel(info.ResolvedVehicles, "未指定"), detailStyle);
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
    /// Selecting a card only selects its Scenario. Route and Vehicle are
    /// resolved from that file and loaded together by the Start button.
    /// </summary>
    private void StartScenarioCard(BveScenarioInfo scenario)
    {
        if (scenario == null) return;
        int visibleIndex = scenarioList.IndexOf(scenario);
        if (visibleIndex >= 0)
            scenarioList.Select(visibleIndex);
        selectedScenarioIndex = scenarioList.SelectedIndex;
        selectedRouteIndex = BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(scenario);
        statusMessage = "選択中: " +
            (string.IsNullOrWhiteSpace(scenario.Title) ? scenario.SourceName : scenario.Title);
        RefreshToolkitUI();
    }

    private void ClearScenarioPreviewCache()
    {
        foreach (KeyValuePair<string, Texture2D> item in scenarioPreviewCache)
            if (item.Value != null) Destroy(item.Value);
        scenarioPreviewCache.Clear();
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
        if (catalogScanCoroutine != null)
            StopCoroutine(catalogScanCoroutine);
        var scan = activeCatalogScan as IDisposable;
        if (scan != null) scan.Dispose();
        activeCatalogScan = null;
        catalogScanCoroutine = null;
        ClearScenarioPreviewCache();
#if UNITY_2021_3_OR_NEWER
        OnDestroyToolkitUI();
#else
        if (runtimeSkin != null) Destroy(runtimeSkin);
#endif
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
        if (launchInProgress)
            return;

        BveScenarioInfo scenario = scenarioList.SelectedScenario;
        if (scenario == null)
        {
            statusMessage = "先にシナリオを選択してください。";
            return;
        }

        // BVE 5.8 chooses one Route and one Vehicle independently at
        // scenario start, using each candidate's declared weight.
        var selectionRandom = new System.Random();
        int routeIndex = BveScenarioLaunchPlanBuilder.GetWeightedRandomRouteIndex(
            scenario, selectionRandom);
        int vehicleIndex = BveScenarioLaunchPlanBuilder.GetWeightedRandomVehicleIndex(
            scenario, selectionRandom);
        if (routeIndex < 0 || vehicleIndex < 0)
        {
            statusMessage = "このシナリオはRouteまたはVehicleの参照先が不足しているため起動できません。";
            return;
        }

        if (world == null) world = BveWorldRuntime.Active;
        if (world == null)
        {
            statusMessage = "3Dワールドがまだ初期化されていません。";
            return;
        }

        int scenarioIndex = FindScenarioIndex(scenario);
        if (scenarioIndex < 0)
        {
            statusMessage = "選択したシナリオを一覧から特定できませんでした。";
            RefreshToolkitUI();
            return;
        }

        launchInProgress = true;
        launchProgress = 0f;
        launchPhase = "読み込みを開始";
        statusMessage = "シナリオの読み込みを開始しています…";
        RefreshLaunchProgressUI();
        launchCoroutine = StartCoroutine(OpenSelectedScenarioIncrementally(
            scenarioIndex, routeIndex, vehicleIndex));
    }

    private IEnumerator OpenSelectedScenarioIncrementally(
        int scenarioIndex, int routeIndex, int vehicleIndex)
    {
        // Give Unity a frame to draw the initial loading screen.
        yield return null;
        yield return null;

        BveScenarioWorldLoadResult loaded = null;
        string exceptionMessage = null;
        IEnumerator operation = null;
        try
        {
            BveScenarioInfo selected = session.Scenarios[scenarioIndex];
            operation = BveScenarioWorldLauncher.OpenIncrementally(
                selected, routeIndex, vehicleIndex, null,
                session.AttachedTree, world,
                delegate(string phase, float percent)
                {
                    launchPhase = phase;
                    launchProgress = Mathf.Clamp(percent, 0f, 100f);
                    statusMessage = phase + "…";
                    RefreshLaunchProgressUI();
                },
                delegate(BveScenarioWorldLoadResult result)
                {
                    loaded = result;
                });
        }
        catch (Exception ex)
        {
            exceptionMessage = ex.Message;
            Debug.LogException(ex);
        }

        if (operation != null && exceptionMessage == null)
        {
            while (true)
            {
                bool hasNext = false;
                try { hasNext = operation.MoveNext(); }
                catch (Exception ex)
                {
                    exceptionMessage = ex.Message;
                    Debug.LogException(ex);
                }
                if (exceptionMessage != null || !hasNext) break;
                yield return operation.Current;
            }
        }

        launchCoroutine = null;
        launchInProgress = false;
        if (exceptionMessage != null)
        {
            statusMessage = "運転開始時の初期化でエラーが発生しました: " +
                exceptionMessage;
            launchPhase = "読み込みエラー";
            RefreshToolkitUI();
            yield break;
        }

        if (loaded == null || !loaded.Success)
        {
            statusMessage = loaded == null
                ? "運転開始できませんでした: シナリオを読み込めませんでした。"
                : "運転開始できませんでした: " +
                    JoinDiagnostics(loaded.Diagnostics);
            if (loaded != null && loaded.Diagnostics != null)
                Debug.LogWarning("[BVE58Android] 運転開始に失敗しました。診断 " +
                    loaded.Diagnostics.Count + " 件:\n" +
                    string.Join("\n", loaded.Diagnostics.ToArray()));
            launchPhase = "読み込み失敗";
            RefreshToolkitUI();
            yield break;
        }

        launchProgress = 100f;
        launchPhase = "読み込み完了";
        CompleteLaunch(loaded);
        RefreshToolkitUI();
    }

    private void RefreshLaunchProgressUI()
    {
#if UNITY_2021_3_OR_NEWER
        if (toolkitProgressFill != null)
            toolkitProgressFill.style.width = new Length(
                Mathf.Clamp(launchProgress, 0f, 100f), LengthUnit.Percent);
        if (toolkitProgressLabel != null)
            toolkitProgressLabel.text = launchPhase + "  " +
                Mathf.RoundToInt(launchProgress) + "%";
        if (toolkitCancelButton != null)
            toolkitCancelButton.SetEnabled(false);
#endif
        RefreshToolkitUI();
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
        RefreshToolkitUI();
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

    // Picks the diagnostics that explain a launch failure instead of
    // blindly showing the first three entries, which on real routes are
    // usually unrelated warnings and hide the actual reason.
    private static string JoinDiagnostics(IList<string> diagnostics)
    {
        if (diagnostics == null || diagnostics.Count == 0)
            return "路線を読み込めませんでした。";

        string[] failureMarkers =
        {
            "読み込めません", "生成できません", "開始できません",
            "失敗", "エラー", "ありません", "見つかりません",
            "include", "Include", "例外", "exception"
        };
        var picked = new List<string>();
        for (int i = 0; i < diagnostics.Count && picked.Count < 3; i++)
        {
            string diagnostic = diagnostics[i];
            if (string.IsNullOrWhiteSpace(diagnostic)) continue;
            for (int m = 0; m < failureMarkers.Length; m++)
            {
                if (diagnostic.IndexOf(failureMarkers[m],
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!picked.Contains(diagnostic))
                        picked.Add(diagnostic);
                    break;
                }
            }
        }
        if (picked.Count == 0)
        {
            for (int i = 0; i < diagnostics.Count && picked.Count < 3; i++)
                if (!string.IsNullOrWhiteSpace(diagnostics[i]) &&
                    !picked.Contains(diagnostics[i]))
                    picked.Add(diagnostics[i]);
        }

        string result = string.Join(" / ", picked.ToArray());
        if (diagnostics.Count > picked.Count)
            result += "（ほか診断 " +
                (diagnostics.Count - picked.Count) + " 件）";
        return result;
    }
}
