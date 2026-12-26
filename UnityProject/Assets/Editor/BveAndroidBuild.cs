using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Explicit Unity Editor build entry point. On this branch
/// (muse/tokaido-unity) it builds the Tokaido Line Kyoto-Kobe driving
/// game APK; the method name is kept for GameCI workflow compatibility.
/// Target device class: Snapdragon 8s Gen 4 (Vulkan, IL2CPP, ARM64).
/// </summary>
public static class BveAndroidBuild
{
    private const string OutputPath = "Builds/TokaidoKyotoKobe-Unity.apk";

    [MenuItem("Tokaido/Build Android APK")]
    public static void BuildAndroidFromMenu()
    {
        BuildAndroidFromCommandLine();
    }

    public static void BuildAndroidFromCommandLine()
    {
        // The runtime PanelSettings asset is generated, not committed.
        // In a fresh CI checkout the InitializeOnLoad delayCall may not
        // run before the build, which shipped an APK whose UI Toolkit
        // panels had no theme and rendered no text. Generate it
        // explicitly before collecting build assets. (The runtime also
        // assigns the theme itself as a fallback.)
        BveRuntimeUiToolkitAssetSetup.EnsurePanelSettingsAsset();
        BveWorldSceneInstaller.EnsureWorldScene();
        ConfigurePlayerSettings();
        var enabledScenes = new System.Collections.Generic.List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene != null && scene.enabled && !string.IsNullOrEmpty(scene.path))
                enabledScenes.Add(scene.path);
        }

        if (enabledScenes.Count == 0)
            throw new BuildFailedException(
                "Unity Build Settings に有効なシーンがありません。");

        Directory.CreateDirectory("Builds");
        var options = new BuildPlayerOptions
        {
            scenes = enabledScenes.ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report == null || report.summary.result != BuildResult.Succeeded)
        {
            string message = report == null
                ? "Unity Android build returned no report."
                : "Unity Android build failed: " + report.summary.result +
                    " (errors: " + report.summary.totalErrors + ").";
            throw new BuildFailedException(message);
        }

        UnityEngine.Debug.Log("Unity Android APK created: " + OutputPath);
    }

    private static void ConfigurePlayerSettings()
    {
        PlayerSettings.companyName = "Yasuosaka";
        PlayerSettings.productName = "東海道線 京都〜神戸 運転シミュレーション";
        PlayerSettings.bundleVersion = "1.0";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,
            "com.yasuosaka.tokaidokyotokobe");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,
            ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.textureCompressionFormats =
            new[] { TextureCompressionFormat.ASTC, TextureCompressionFormat.ETC2 };
        EditorUserBuildSettings.androidBuildSubtarget =
            MobileTextureSubtarget.ASTC;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
            new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.defaultInterfaceOrientation =
            UIOrientation.LandscapeLeft;
    }
}
