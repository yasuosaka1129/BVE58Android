using System;
using UnityEngine;
#if UNITY_2021_3_OR_NEWER
using UnityEngine.UIElements;
#endif

/// <summary>
/// Five independently adjustable Android graphics controls.
/// Values are normalized to 1-10 and applied through Unity's built-in quality settings.
/// </summary>
public sealed class BveGraphicsSettingsRuntime : MonoBehaviour
{
    public static BveGraphicsSettingsRuntime Active { get; private set; }

    // Default 8/10 is ~1500 m under the mapping below (the old
    // quadratic mapping gave only 955 m at 8/10, which is exactly
    // where the track visibly ended in the 2026-12-28c report, and
    // reached 1500 m only at the 10/10 maximum).
    public const int DefaultDrawDistanceLevel = 8;
    public int DrawDistanceLevel { get; private set; } =
        DefaultDrawDistanceLevel;
    public int ShadowQualityLevel { get; private set; } = 10;
    public int ModelQualityLevel { get; private set; } = 10;
    public int TextureQualityLevel { get; private set; } = 10;
    public int EffectsQualityLevel { get; private set; } = 10;

    public const float MinimumDrawDistance = 250f;
    public const float MaximumDrawDistance = 2500f;
    private bool settingsVisible;
    private float fpsRefreshElapsed;
    private float fpsFrameTimeTotal;
    private int fpsFrameCount;
    private float displayedFps;
#if UNITY_2021_3_OR_NEWER
    private UIDocument toolkitDocument;
    private PanelSettings toolkitPanelSettings;
    private VisualElement toolkitRoot;
    private VisualElement toolkitSettingsPanel;
    private Label toolkitFpsLabel;
#endif

    private void Awake()
    {
        Active = this;
        LoadSettings();
        Apply();
#if UNITY_2021_3_OR_NEWER
        // Graphics controls are hosted by the shared settings panel on the
        // scenario selection screen instead of creating a second settings button.
#endif
    }

 #if UNITY_2021_3_OR_NEWER
    public void AddSettingsControls(VisualElement parent)
    {
        if (parent == null) return;
        var drawLabel = BveRuntimeUiToolkit.CreateLabel(
            DrawDistanceLabelText(DrawDistanceLevel), 16);
        parent.Add(drawLabel);
        AddToolkitQualitySlider(parent, "描画距離", DrawDistanceLevel,
            level =>
            {
                SetDrawDistanceLevel(level);
                drawLabel.text = DrawDistanceLabelText(level);
            });
        AddShadowModeControls(parent);
        AddToolkitQualitySlider(parent, "モデル品質", ModelQualityLevel,
            SetModelQualityLevel);
        AddToolkitQualitySlider(parent, "テクスチャ品質", TextureQualityLevel,
            SetTextureQualityLevel);
        AddToolkitQualitySlider(parent, "描画効果", EffectsQualityLevel,
            SetEffectsQualityLevel);
    }

 #endif

    public void SetDrawDistanceLevel(int value)
    {
        DrawDistanceLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetShadowQualityLevel(int value)
    {
        ShadowQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetModelQualityLevel(int value)
    {
        ModelQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetTextureQualityLevel(int value)
    {
        TextureQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetEffectsQualityLevel(int value)
    {
        EffectsQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    private void Update()
    {
        float frameTime = Time.unscaledDeltaTime;
        if (frameTime <= 0f)
            return;
        fpsFrameTimeTotal += frameTime;
        fpsFrameCount++;
        fpsRefreshElapsed += frameTime;
        if (fpsRefreshElapsed >= 0.5f)
        {
            displayedFps = fpsFrameTimeTotal > 0f
                ? fpsFrameCount / fpsFrameTimeTotal : 0f;
            fpsFrameTimeTotal = 0f;
            fpsFrameCount = 0;
            fpsRefreshElapsed = 0f;
#if UNITY_2021_3_OR_NEWER
            RefreshToolkitFps();
#endif
        }
    }

#if UNITY_2021_3_OR_NEWER
    private void BuildToolkitSettingsUI()
    {
        try
        {
            toolkitDocument = BveRuntimeUiToolkit.CreateDocument(
                transform, "BVE Graphics Settings UI",
                BveRuntimeUiToolkit.GraphicsSettingsSortingOrder,
                out toolkitPanelSettings);
            toolkitRoot = toolkitDocument.rootVisualElement;
            BveRuntimeUiToolkit.ConfigureFullScreenRoot(
                toolkitRoot, new Color(0f, 0f, 0f, 0f));
            // Transparent full-screen root: only its button and panel may
            // take taps, never the whole screen above the HUD.
            toolkitRoot.pickingMode = PickingMode.Ignore;

            var top = new VisualElement();
            top.pickingMode = PickingMode.Ignore;
            top.style.position = Position.Absolute;
            top.style.left = 12;
            top.style.top = 10;
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.Center;

            toolkitFpsLabel = BveRuntimeUiToolkit.CreateLabel(
                "FPS: --", 16, true);
            toolkitFpsLabel.pickingMode = PickingMode.Ignore;
            toolkitFpsLabel.style.backgroundColor =
                new Color(0.02f, 0.035f, 0.05f, 0.82f);
            toolkitFpsLabel.style.paddingLeft = 8;
            toolkitFpsLabel.style.paddingRight = 8;
            top.Add(toolkitFpsLabel);
            top.Add(BveRuntimeUiToolkit.CreateButton("画質設定", () =>
            {
                settingsVisible = !settingsVisible;
                UpdateToolkitSettingsVisibility();
            }));
            toolkitRoot.Add(top);

            toolkitSettingsPanel = BveRuntimeUiToolkit.CreatePanel(
                new Color(0.025f, 0.045f, 0.07f, 0.95f));
            toolkitSettingsPanel.style.position = Position.Absolute;
            toolkitSettingsPanel.style.left = 12;
            toolkitSettingsPanel.style.top = 64;
            toolkitSettingsPanel.style.width = 360;
            toolkitSettingsPanel.style.display = DisplayStyle.None;
            toolkitSettingsPanel.Add(BveRuntimeUiToolkit.CreateLabel(
                "グラフィック設定（各1～10）", 18, true));

            var drawLabel = BveRuntimeUiToolkit.CreateLabel(
                DrawDistanceLabelText(DrawDistanceLevel), 16);
            toolkitSettingsPanel.Add(drawLabel);
            AddToolkitQualitySlider(toolkitSettingsPanel, "描画距離",
                DrawDistanceLevel, level =>
                {
                    SetDrawDistanceLevel(level);
                    drawLabel.text = DrawDistanceLabelText(level);
                });
            AddShadowModeControls(toolkitSettingsPanel);
            AddToolkitQualitySlider(toolkitSettingsPanel, "モデル品質",
                ModelQualityLevel, SetModelQualityLevel);
            AddToolkitQualitySlider(toolkitSettingsPanel, "テクスチャ品質",
                TextureQualityLevel, SetTextureQualityLevel);
            AddToolkitQualitySlider(toolkitSettingsPanel, "描画効果",
                EffectsQualityLevel, SetEffectsQualityLevel);

            toolkitRoot.Add(toolkitSettingsPanel);
            RefreshToolkitFps();
            UpdateToolkitSettingsVisibility();
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
        }
    }

    // Shadow quality is a four-way choice (off/low/medium/high) with
    // large tap targets instead of the old 1-10 slider: off must be
    // reachable in one tap and the current choice must be readable.
    private void AddShadowModeControls(VisualElement parent)
    {
        var label = BveRuntimeUiToolkit.CreateLabel(
            "影: " + BveShadowRuntime.ModeLabel(
                BveShadowRuntime.LoadSavedMode()), 16);
        parent.Add(label);
        var row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        BveShadowRuntime.ShadowMode[] modes =
        {
            BveShadowRuntime.ShadowMode.Off,
            BveShadowRuntime.ShadowMode.Low,
            BveShadowRuntime.ShadowMode.Medium,
            BveShadowRuntime.ShadowMode.High
        };
        for (int i = 0; i < modes.Length; i++)
        {
            BveShadowRuntime.ShadowMode mode = modes[i];
            Button button = BveRuntimeUiToolkit.CreateSettingsButton(
                BveShadowRuntime.ModeLabel(mode), () =>
                {
                    BveShadowRuntime.SetMode(mode);
                    label.text = "影: " +
                        BveShadowRuntime.ModeLabel(mode);
                });
            button.style.flexGrow = 1;
            row.Add(button);
        }
        parent.Add(row);
        parent.Add(BveRuntimeUiToolkit.CreateLabel(
            "影は景色の色を暗くするだけです。オフでは従来の描画に戻ります。",
            14));
    }

    private static void AddToolkitQualitySlider(
        VisualElement parent, string title, int initialValue, Action<int> setter)
    {
        var slider = new Slider(title, 1f, 10f);
        slider.value = initialValue;
        slider.style.minHeight = 64;
        slider.style.fontSize = 20;
        slider.style.marginLeft = 8;
        slider.style.marginRight = 8;
        slider.style.marginTop = 4;
        slider.style.marginBottom = 10;
        slider.RegisterValueChangedCallback(evt =>
        {
            int next = Mathf.RoundToInt(evt.newValue);
            setter(next);
        });
        parent.Add(slider);
    }

    private void RefreshToolkitFps()
    {
        if (toolkitFpsLabel != null)
            toolkitFpsLabel.text = "FPS: " + displayedFps.ToString("0");
    }

    private void UpdateToolkitSettingsVisibility()
    {
        if (toolkitSettingsPanel != null)
            toolkitSettingsPanel.style.display = settingsVisible
                ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void OnDestroyToolkitSettingsUI()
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
        GUI.Label(new Rect(12f, 58f, 180f, 28f),
            "FPS: " + displayedFps.ToString("0"));

        if (GUI.Button(new Rect(12f, 12f, 96f, 42f), "画質設定"))
            settingsVisible = !settingsVisible;

        if (!settingsVisible)
            return;

        GUI.Box(new Rect(12f, 60f, 310f, 278f), "グラフィック設定（各1～10）");
        DrawSlider(94f, "描画距離", DrawDistanceLevel, SetDrawDistanceLevel);
        DrawSlider(140f, "影の品質", ShadowQualityLevel, SetShadowQualityLevel);
        DrawSlider(186f, "モデル品質", ModelQualityLevel, SetModelQualityLevel);
        DrawSlider(232f, "テクスチャ品質", TextureQualityLevel, SetTextureQualityLevel);
        DrawSlider(278f, "描画効果", EffectsQualityLevel, SetEffectsQualityLevel);
    }

    private static void DrawSlider(
        float y, string label, int value, Action<int> setter)
    {
        GUI.Label(new Rect(22f, y, 112f, 28f), label);
        float selected = GUI.HorizontalSlider(
            new Rect(132f, y + 4f, 132f, 24f), value, 1f, 10f);
        int next = (int)Math.Round(selected);
        GUI.Label(new Rect(268f, y, 44f, 28f), next.ToString());
        if (next != value)
            setter(next);
    }

#endif

    private void LoadSettings()
    {
        DrawDistanceLevel = ClampLevel(PlayerPrefs.GetInt(
            "BveGraphics.DrawDistance", DefaultDrawDistanceLevel));
        ShadowQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.ShadowQuality", 10));
        ModelQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.ModelQuality", 10));
        TextureQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.TextureQuality", 10));
        EffectsQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.EffectsQuality", 10));
    }

    private void SaveSettings()
    {
        PlayerPrefs.SetInt("BveGraphics.DrawDistance", DrawDistanceLevel);
        PlayerPrefs.SetInt("BveGraphics.ShadowQuality", ShadowQualityLevel);
        PlayerPrefs.SetInt("BveGraphics.ModelQuality", ModelQualityLevel);
        PlayerPrefs.SetInt("BveGraphics.TextureQuality", TextureQualityLevel);
        PlayerPrefs.SetInt("BveGraphics.EffectsQuality", EffectsQualityLevel);
        PlayerPrefs.Save();
    }

    public void Apply()
    {
        float drawDistance = DrawDistanceMeters(DrawDistanceLevel);
        Camera camera = Camera.main;
        if (camera != null)
            camera.farClipPlane = CameraFarClipMeters(drawDistance);

        // Scenery LOD must use the same distance; otherwise everything past
        // the old fixed 190 m cull disappeared regardless of this setting.
        BveDistanceLodController.SetDrawDistanceMeters(drawDistance);

        // Shadow mode (off/low/medium/high) is owned and persisted by
        // BveShadowRuntime; re-applying here keeps QualitySettings in
        // sync when other graphics settings change.
        BveShadowRuntime.LoadSavedMode();
        BveShadowRuntime.ApplyMode();

        // LOD bias scales the detail distance of authored LOD groups.
        QualitySettings.lodBias = 0.5f + (ModelQualityLevel - 1) * (2.5f / 9f);

        // Scenery streaming creates hundreds of runtime textures and
        // meshes; give the async upload pipeline more than the default
        // 2 ms/frame and 16 MB ring buffer so uploads cannot lag
        // behind chunk loading and leave white silhouettes waiting.
        QualitySettings.asyncUploadTimeSlice = 8;
        QualitySettings.asyncUploadBufferSize = 64;

        // Unity's master texture limit is a mip-level reduction.
        QualitySettings.masterTextureLimit = TextureQualityLevel <= 2 ? 3 :
            (TextureQualityLevel <= 4 ? 2 :
            (TextureQualityLevel <= 6 ? 1 : 0));

        // Higher effects levels enable stronger MSAA and anisotropic filtering.
        QualitySettings.antiAliasing = EffectsQualityLevel <= 2 ? 0 :
            (EffectsQualityLevel <= 5 ? 2 :
            (EffectsQualityLevel <= 8 ? 4 : 8));
        QualitySettings.anisotropicFiltering = EffectsQualityLevel <= 2
            ? AnisotropicFiltering.Disable : AnisotropicFiltering.ForceEnable;
    }

    // Exponential mapping, 250 m (1/10) to 2500 m (10/10) in equal
    // ratio steps (~1.29x per level): 1:250 2:323 3:417 4:539
    // 5:696 6:898 7:1160 8:1499 9:1936 10:2500. The old quadratic
    // 120-1500 m curve left even 8/10 at 955 m, so the rails ended
    // inside 1 km on straight track; now the default 8/10 is the
    // old maximum (~1500 m) and 9-10 extend beyond it. Existing
    // saved levels keep their number and simply reach farther.
    public static float DrawDistanceMeters(int level)
    {
        level = ClampLevel(level);
        double t = (level - 1) / 9.0;
        return (float)(MinimumDrawDistance * Math.Pow(
            MaximumDrawDistance / MinimumDrawDistance, t));
    }

    public static string DrawDistanceLabelText(int level)
    {
        return "描画距離: " + ClampLevel(level) + " / 10 (約" +
            DrawDistanceMeters(level).ToString("0") + "m)";
    }

    /// <summary>
    /// Camera far plane for a draw distance. It must sit beyond the
    /// LOD far-cull hysteresis (draw + 10 m) so enabled scenery is
    /// never hard-clipped by the far plane itself, and beyond the
    /// background panorama skirt (~1425 m) so the sky rim is not
    /// clipped at short draw distances either.
    /// </summary>
    public static float CameraFarClipMeters(float drawDistanceMeters)
    {
        if (float.IsNaN(drawDistanceMeters) ||
            float.IsInfinity(drawDistanceMeters) ||
            drawDistanceMeters <= 0f)
            drawDistanceMeters =
                DrawDistanceMeters(DefaultDrawDistanceLevel);
        float far = drawDistanceMeters + 150f;
        return far < 1500f ? 1500f : far;
    }

    private static int ClampLevel(int value)
    {
        return value < 1 ? 1 : (value > 10 ? 10 : value);
    }
}
