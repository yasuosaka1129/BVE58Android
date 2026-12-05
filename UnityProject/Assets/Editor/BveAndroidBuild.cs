using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BVE.Unity.Editor
{
    /// <summary>
    /// Reproducible Android APK entry point for the Unity migration project.
    /// The build is intentionally ARM64 and uses Unity's default debug signing.
    /// </summary>
    public static class BveAndroidBuild
    {
        public static void PerformBuild()
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Unity could not switch the active build target to Android.");

            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (scenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes are listed in EditorBuildSettings.");

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string outputDirectory = Path.Combine(projectRoot, "Build", "Android");
            Directory.CreateDirectory(outputDirectory);
            string outputPath = Path.Combine(outputDirectory, "BVE58Android.apk");

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException(
                    "Android build failed: " + report.summary.result +
                    ", errors=" + report.summary.totalErrors +
                    ", warnings=" + report.summary.totalWarnings);

            Debug.Log("[BVE Android Build] APK created: " + outputPath +
                " (" + report.summary.totalSize + " bytes)");
        }
    }
}
