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
    public static UIDocument CreateDocument(
        Transform parent, string objectName, int sortingOrder,
        out PanelSettings panelSettings)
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
            Debug.LogError(
                "BVE runtime PanelSettings asset was not found at " +
                "Assets/Resources/BVE/RuntimePanelSettings.asset. " +
                "Run the BVE > Generate Runtime UI Panel Settings menu in the Unity Editor.");
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        }
        else
        {
            panelSettings = UnityEngine.Object.Instantiate(template);
        }

        panelSettings.name = objectName + " Panel";
        panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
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
