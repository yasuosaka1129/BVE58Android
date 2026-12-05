using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Ensures the Unity project has a minimal scene in its Android build list.
/// The runtime world bootstrap creates the camera, light and initial preview.
/// </summary>
[InitializeOnLoad]
public static class BveWorldSceneInstaller
{
    private const string SceneDirectory = "Assets/BVE/Scenes";
    private const string ScenePath = SceneDirectory + "/BVEWorld.unity";

    static BveWorldSceneInstaller()
    {
        EditorApplication.delayCall += EnsureWorldScene;
    }

    private static void EnsureWorldScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (!File.Exists(ScenePath))
        {
            Directory.CreateDirectory(SceneDirectory);
            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
        }

        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(
            EditorBuildSettings.scenes);
        bool alreadyIncluded = false;
        for (int i = 0; i < scenes.Count; i++)
        {
            if (scenes[i].path == ScenePath)
            {
                scenes[i] = new EditorBuildSettingsScene(ScenePath, true);
                alreadyIncluded = true;
                break;
            }
        }

        if (!alreadyIncluded)
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
