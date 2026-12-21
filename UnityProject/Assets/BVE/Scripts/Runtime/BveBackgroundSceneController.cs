using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Selects the BVE background model that is active at the train's route
/// position. Background meshes are cloned from hidden Structure List templates
/// and parented to the camera so a sky-dome/background stays camera-centred.
/// </summary>
public sealed class BveBackgroundSceneController : MonoBehaviour
{
    private const double DistanceToleranceMeters = 1e-6;

    private readonly List<BveBackgroundChange> changes =
        new List<BveBackgroundChange>();
    private readonly Dictionary<string, GameObject> backgroundsByKey =
        new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

    public GameObject Root { get; private set; }
    public string ActiveStructureKey { get; private set; }
    public bool HasActiveBackground
    {
        get
        {
            GameObject active;
            return !string.IsNullOrEmpty(ActiveStructureKey) &&
                backgroundsByKey.TryGetValue(ActiveStructureKey, out active) &&
                active != null && active.activeSelf;
        }
    }
    public int LoadedBackgroundCount { get { return backgroundsByKey.Count; } }

    public static BveBackgroundSceneController Build(
        BveBackgroundChangeCatalog catalog,
        BveStructureModelLoadResult structureModels,
        Transform parent,
        double initialTrackPosition,
        List<string> diagnostics)
    {
        if (catalog == null || catalog.Changes == null ||
            catalog.Changes.Count == 0)
            return null;
        if (structureModels == null || !structureModels.IsValid ||
            structureModels.StructureKeyToIndex == null)
        {
            Add(diagnostics, "Background.Change のStructureモデルが読み込まれていません。");
            return null;
        }

        GameObject root = new GameObject("BVE Background Scene");
        BveBackgroundSceneController controller =
            root.AddComponent<BveBackgroundSceneController>();
        controller.Root = root;
        if (parent != null)
            root.transform.SetParent(parent, false);

        try
        {
            int loadedModelCount = 0;
            for (int i = 0; i < catalog.Changes.Count; i++)
            {
                BveBackgroundChange change = catalog.Changes[i];
                if (change == null || string.IsNullOrWhiteSpace(change.StructureKey) ||
                    controller.backgroundsByKey.ContainsKey(change.StructureKey))
                    continue;

                int structureIndex;
                if (!structureModels.StructureKeyToIndex.TryGetValue(
                    change.StructureKey, out structureIndex))
                {
                    Add(diagnostics, Source(change) +
                        " Background.Change のStructure List keyがありません: " +
                        change.StructureKey);
                    continue;
                }

                List<GameObject> templates = null;
                bool hasTemplates = structureModels.Templates != null &&
                    structureModels.Templates.TryGetValue(structureIndex, out templates);
                if (!hasTemplates || templates == null || templates.Count == 0)
                    hasTemplates = structureModels.Models != null &&
                        structureModels.Models.TryGetValue(structureIndex, out templates);

                if (!hasTemplates || templates == null || templates.Count == 0)
                {
                    Add(diagnostics, Source(change) +
                        " 背景モデルのMeshテンプレートがありません: " +
                        change.StructureKey);
                    continue;
                }

                GameObject group = new GameObject(
                    "BVE Background " + change.StructureKey);
                group.transform.SetParent(root.transform, false);
                group.SetActive(false);
                int createdCount = 0;
                for (int templateIndex = 0;
                    templateIndex < templates.Count; templateIndex++)
                {
                    GameObject template = templates[templateIndex];
                    if (template == null) continue;
                    MeshFilter sourceFilter = template.GetComponent<MeshFilter>();
                    if (sourceFilter == null || sourceFilter.sharedMesh == null)
                    {
                        Add(diagnostics, Source(change) +
                            " 背景モデルにMeshFilterがありません: " +
                            change.StructureKey);
                        continue;
                    }

                    GameObject instance = UnityEngine.Object.Instantiate(template);
                    // Templates are kept inactive in the streaming cache;
                    // the clone must be active for the group toggle to show it.
                    instance.SetActive(true);
                    instance.name = "Background " + change.StructureKey +
                        " Mesh " + templateIndex;
                    instance.transform.SetParent(group.transform, false);
                    MeshRenderer renderer = instance.GetComponent<MeshRenderer>();
                    if (renderer != null)
                    {
                        renderer.enabled = true;
                        // Backgrounds are camera-centred scenery; casting or
                        // receiving dynamic shadows wastes fill rate and can
                        // produce visible artifacts on a sky dome.
                        renderer.shadowCastingMode =
                            UnityEngine.Rendering.ShadowCastingMode.Off;
                        renderer.receiveShadows = false;
                    }
                    createdCount++;
                }

                if (createdCount == 0)
                {
                    UnityEngine.Object.Destroy(group);
                    Add(diagnostics, Source(change) +
                        " 背景モデルから表示可能なMeshを生成できませんでした: " +
                        change.StructureKey);
                    continue;
                }

                controller.backgroundsByKey.Add(change.StructureKey, group);
                loadedModelCount++;
            }

            if (loadedModelCount == 0)
            {
                UnityEngine.Object.Destroy(root);
                return null;
            }

            // Retain only commands whose model was actually resolved. If a
            // later command points to a missing model, keep the last valid
            // background active rather than blanking the camera view.
            for (int i = 0; i < catalog.Changes.Count; i++)
            {
                BveBackgroundChange change = catalog.Changes[i];
                if (change != null &&
                    controller.backgroundsByKey.ContainsKey(change.StructureKey))
                    controller.changes.Add(change);
            }

            controller.ApplyTrackPosition(initialTrackPosition);
            Add(diagnostics, "Background.Change の背景モデルを読み込みました: " +
                loadedModelCount + " 種類 / " + catalog.Changes.Count + " 回の切り替え");
            return controller;
        }
        catch (Exception ex)
        {
            UnityEngine.Object.Destroy(root);
            Add(diagnostics, "背景モデルの生成に失敗しました: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Updates the active background using the last Background.Change at or
    /// before the current absolute route position. Equal-distance commands
    /// retain their original map order, so the last statement wins.
    /// </summary>
    public bool ApplyTrackPosition(double trackPosition)
    {
        if (double.IsNaN(trackPosition) || double.IsInfinity(trackPosition))
            return false;

        BveBackgroundChange selected = null;
        for (int i = 0; i < changes.Count; i++)
        {
            BveBackgroundChange candidate = changes[i];
            if (candidate == null ||
                candidate.TrackPosition > trackPosition + DistanceToleranceMeters)
                continue;
            if (selected == null ||
                candidate.TrackPosition > selected.TrackPosition ||
                (Math.Abs(candidate.TrackPosition - selected.TrackPosition) <=
                    DistanceToleranceMeters &&
                 candidate.SourceOrder >= selected.SourceOrder))
                selected = candidate;
        }

        string selectedKey = selected == null ? string.Empty : selected.StructureKey;
        if (string.Equals(ActiveStructureKey ?? string.Empty, selectedKey,
            StringComparison.OrdinalIgnoreCase))
            return HasActiveBackground || selected == null;

        foreach (KeyValuePair<string, GameObject> pair in backgroundsByKey)
            if (pair.Value != null)
                pair.Value.SetActive(string.Equals(
                    pair.Key, selectedKey, StringComparison.OrdinalIgnoreCase));

        ActiveStructureKey = selectedKey;
        return selected == null || HasActiveBackground;
    }

    public void AttachTo(Transform parent)
    {
        if (parent != null)
            transform.SetParent(parent, false);
    }

    private static void Add(List<string> diagnostics, string message)
    {
        if (diagnostics != null) diagnostics.Add(message);
    }

    private static string Source(BveBackgroundChange change)
    {
        return "[" + (change.SourcePath ?? string.Empty) + ":" +
            change.LineNumber + " @" + change.TrackPosition + "m]";
    }
}
