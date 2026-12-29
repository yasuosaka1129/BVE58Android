#if UNITY_2021_3_OR_NEWER
using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Small runtime UI Toolkit helpers shared by the scenario picker and driving HUD.
/// This deliberately avoids IMGUI so Android startup does not enter GUIUtility.BeginGUI.
/// </summary>
public static class BveRuntimeUiToolkit
{
    // Shown on the scenario menu and as the first line of the driving
    // diagnostic so a screenshot immediately tells whether it came from
    // the current build. Bump the suffix on every shipped fix.
    // 29a: stop position bar (orange/green) plus other-track frame /
    // cant / half-sine / rear streaming window fixes.
    public const string BuildId = "build 2026-12-29a";

    // The single source of truth for overlay layering. Every UIDocument
    // is created through CreateDocument with one of these values (set on
    // both PanelSettings and UIDocument), so the paint/tap order never
    // depends on component creation order. Wide gaps leave room for a
    // future layer without renumbering. Back to front:
    //   cab panel + black bars < driving HUD/controls
    //     < graphics settings < scenario menu + its settings.
    // The driving settings panel lives inside the HUD document and is
    // brought to front within it; the menu is hidden while driving.
    public const int CabPanelSortingOrder = 100;
    public const int DrivingHudSortingOrder = 1000;
    public const int GraphicsSettingsSortingOrder = 2000;
    public const int ScenarioMenuSortingOrder = 3000;

    private static Font japaneseFont;
    private static bool japaneseFontResolved;

    // Android system fonts that contain Japanese glyphs, in preference order.
    // The built-in UI Toolkit theme font has no Japanese coverage, so on a
    // build where the PanelSettings theme asset was missing (fresh CI
    // checkout) every label rendered without any text at all.
    private static readonly string[] JapaneseOsFontNames =
    {
        "Noto Sans CJK JP",
        "NotoSansCJKjp-Regular",
        "Noto Sans JP",
        "Droid Sans Fallback",
        "sans-serif"
    };

    public static Font JapaneseFont
    {
        get
        {
            if (!japaneseFontResolved)
            {
                japaneseFontResolved = true;
                for (int i = 0; i < JapaneseOsFontNames.Length; i++)
                {
                    try
                    {
                        Font candidate = Font.CreateDynamicFontFromOSFont(
                            JapaneseOsFontNames[i], 16);
                        if (candidate != null)
                        {
                            japaneseFont = candidate;
                            break;
                        }
                    }
                    catch (Exception)
                    {
                        // Try the next candidate name.
                    }
                }
                if (japaneseFont == null)
                    Debug.LogWarning(
                        "BVE: no Japanese OS font was found; " +
                        "falling back to the UI Toolkit theme font.");
            }
            return japaneseFont;
        }
    }

    public static void ApplyJapaneseFont(VisualElement element)
    {
        if (element == null) return;
        Font font = JapaneseFont;
        if (font != null)
            element.style.unityFontDefinition = FontDefinition.FromFont(font);
    }

    // IMGUI fallback surfaces (HUD, settings) use the default skin font,
    // which also lacks Japanese glyphs on its own.
    public static void ApplyImguiJapaneseFont()
    {
        Font font = JapaneseFont;
        if (font == null || GUI.skin == null) return;
        if (GUI.skin.font != font)
            GUI.skin.font = font;
    }

    private static void EnsureTheme(PanelSettings panelSettings)
    {
        if (panelSettings == null || panelSettings.themeStyleSheet != null)
            return;
        ThemeStyleSheet theme =
            Resources.Load<ThemeStyleSheet>("BVE/UnityDefaultTheme");
        if (theme != null)
        {
            panelSettings.themeStyleSheet = theme;
        }
        else
        {
            Debug.LogError(
                "BVE UI theme was not found at " +
                "Assets/Resources/BVE/UnityDefaultTheme.tss. " +
                "UI Toolkit text will not render without a theme.");
        }
    }

    public static UIDocument CreateDocument(
        Transform parent, string objectName, int sortingOrder,
        out PanelSettings panelSettings)
    {
        return CreateDocument(parent, objectName, sortingOrder,
            PanelScaleMode.ScaleWithScreenSize, out panelSettings);
    }

    public static UIDocument CreateDocument(
        Transform parent, string objectName, int sortingOrder,
        PanelScaleMode scaleMode, out PanelSettings panelSettings)
    {
        if (parent == null)
            throw new ArgumentNullException(nameof(parent));

        // Clone a preconfigured asset so the theme is already assigned when
        // PanelSettings is created. CreateInstance<PanelSettings>() emits a
        // Unity warning before a theme can be assigned at runtime.
        PanelSettings template =
            Resources.Load<PanelSettings>("BVE/RuntimePanelSettings");
        if (template == null)
        {
            // The asset is generated in the Editor and is not in the
            // repository, so a fresh CI checkout does not have it. A
            // PanelSettings without a theme renders no text at all, so
            // assign the theme from Resources instead of only logging.
            Debug.LogWarning(
                "BVE runtime PanelSettings asset was not found at " +
                "Assets/Resources/BVE/RuntimePanelSettings.asset. " +
                "Creating one at runtime with the bundled theme.");
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        }
        else
        {
            panelSettings = UnityEngine.Object.Instantiate(template);
        }
        EnsureTheme(panelSettings);

        panelSettings.name = objectName + " Panel";
        panelSettings.scaleMode = scaleMode;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode = PanelScreenMatchMode.Expand;
        panelSettings.sortingOrder = sortingOrder;
        panelSettings.clearColor = false;

        var host = new GameObject(objectName);
        host.transform.SetParent(parent, false);
        host.SetActive(false);

        UIDocument document = host.AddComponent<UIDocument>();
        document.panelSettings = panelSettings;
        document.sortingOrder = sortingOrder;

        host.SetActive(true);
        ApplyJapaneseFont(document.rootVisualElement);
        return document;
    }

    public static void ConfigureFullScreenRoot(VisualElement root, Color background)
    {
        if (root == null) return;
        root.style.position = Position.Absolute;
        root.style.left = 0;
        root.style.right = 0;
        root.style.top = 0;
        root.style.bottom = 0;
        root.style.flexDirection = FlexDirection.Column;
        root.style.flexGrow = 1;
        root.style.backgroundColor = background;
        root.style.color = Color.white;
        root.style.paddingLeft = 18;
        root.style.paddingRight = 18;
        root.style.paddingTop = 14;
        root.style.paddingBottom = 14;
    }

    public static Button CreateButton(string text, Action onClick)
    {
        var button = new Button(onClick);
        button.text = text ?? string.Empty;
        button.style.minHeight = 42;
        button.style.marginLeft = 4;
        button.style.marginRight = 4;
        button.style.marginTop = 4;
        button.style.marginBottom = 4;
        button.style.paddingLeft = 12;
        button.style.paddingRight = 12;
        button.style.backgroundColor = new Color(0.12f, 0.24f, 0.34f, 1f);
        button.style.color = Color.white;
        ApplyJapaneseFont(button);
        return button;
    }

    /// <summary>
    /// Large touch target for settings panels. The plain CreateButton is
    /// sized for the HUD top bar; at reference resolution its 42-unit height
    /// is far below a comfortable finger target on high-density phones.
    /// </summary>
    public static Button CreateSettingsButton(string text, Action onClick)
    {
        Button button = CreateButton(text, onClick);
        button.style.minHeight = 76;
        button.style.fontSize = 23;
        button.style.marginLeft = 8;
        button.style.marginRight = 8;
        button.style.marginTop = 8;
        button.style.marginBottom = 8;
        button.style.paddingLeft = 20;
        button.style.paddingRight = 20;
        button.style.paddingTop = 14;
        button.style.paddingBottom = 14;
        button.style.borderTopLeftRadius = 10;
        button.style.borderTopRightRadius = 10;
        button.style.borderBottomLeftRadius = 10;
        button.style.borderBottomRightRadius = 10;
        return button;
    }

    public static Label CreateLabel(string text, int fontSize = 16, bool bold = false)
    {
        var label = new Label(text ?? string.Empty);
        label.style.fontSize = fontSize;
        label.style.color = Color.white;
        label.style.marginLeft = 4;
        label.style.marginRight = 4;
        label.style.marginTop = 3;
        label.style.marginBottom = 3;
        if (bold)
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
        ApplyJapaneseFont(label);
        return label;
    }

    public static VisualElement CreatePanel(Color background)
    {
        var panel = new VisualElement();
        panel.style.backgroundColor = background;
        panel.style.paddingLeft = 10;
        panel.style.paddingRight = 10;
        panel.style.paddingTop = 8;
        panel.style.paddingBottom = 8;
        panel.style.marginLeft = 4;
        panel.style.marginRight = 4;
        panel.style.marginTop = 4;
        panel.style.marginBottom = 4;
        return panel;
    }
}
#endif
