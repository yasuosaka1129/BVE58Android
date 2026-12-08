#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
public static class BveRuntimeUiToolkitAssetSetup
{
    private const string ResourcesDirectory = "Assets/Resources/BVE";
    private const string ThemePath = ResourcesDirectory + "/UnityDefaultTheme.tss";
    private const string PanelSettingsPath = ResourcesDirectory + "/RuntimePanelSettings.asset";

    static BveRuntimeUiToolkitAssetSetup()
    {
        EditorApplication.delayCall += EnsurePanelSettingsAsset;
    }

    [MenuItem("BVE/Generate Runtime UI Panel Settings")]
    public static void EnsurePanelSettingsAsset()
    {
        if (!File.Exists(ThemePath))
        {
            Debug.LogError("BVE UI theme asset was not found: " + ThemePath);
            return;
        }

        ThemeStyleSheet theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
        if (theme == null)
        {
            Debug.LogError("Unity could not import the BVE UI theme: " + ThemePath);
            return;
        }

        PanelSettings panelSettings =
            AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);

        if (panelSettings == null)
        {
            Directory.CreateDirectory(ResourcesDirectory);
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            AssetDatabase.CreateAsset(panelSettings, PanelSettingsPath);
        }

        panelSettings.name = "BVE Runtime Panel Settings";
        panelSettings.themeStyleSheet = theme;
        panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode = PanelScreenMatchMode.Expand;
        panelSettings.clearColor = false;

        EditorUtility.SetDirty(panelSettings);
        AssetDatabase.SaveAssets();
    }
}
#endif
