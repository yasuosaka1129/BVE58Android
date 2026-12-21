using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// Explicit Unity Editor build entry point. This produces a Unity Android APK;
/// the separate Gradle prototype workflow does not invoke this class.
/// </summary>
public static class BveAndroidBuild
{
    private const string OutputPath = "Builds/BVE58Android-Unity.apk";

    [MenuItem("BVE/Build Android APK")]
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
}
