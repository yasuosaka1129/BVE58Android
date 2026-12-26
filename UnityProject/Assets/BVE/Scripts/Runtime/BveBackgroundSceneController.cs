using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Selects the BVE background model that is active at the train's route
/// position. Background meshes are cloned from hidden Structure List
/// templates. The root follows the camera position and the track
/// heading yaw (never the camera look rotation): a BVE background is
/// a panorama cylinder (Hankyu taka_finebm2.x: radius ~600 m, height
/// -24..236 m) authored relative to the direction of travel, so on a
/// route whose heading turns (Hankyu 普通1130 turns ~86 degrees
/// end to end, ~72 degrees by the umedaback switch at 19975 m) a
/// world-fixed yaw would swing the authored mountains/cityscape
/// around to the side. Its cloned materials render in the
/// Background queue without writing depth so they can never paint over
/// or occlude near scenery.
/// </summary>
public sealed class BveBackgroundSceneController : MonoBehaviour
{
    private const double DistanceToleranceMeters = 1e-6;

    private readonly List<BveBackgroundChange> changes =
        new List<BveBackgroundChange>();
    private readonly Dictionary<string, GameObject> backgroundsByKey =
        new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

    private Transform followTarget;
    // Track heading yaw [radians], atan2(forward.x, forward.z) in
    // route-local coordinates; 0 until the vehicle controller feeds
    // the first pose.
    private double trackHeadingRadians;

    public double TrackHeadingDegrees
    {
        get { return trackHeadingRadians * 180.0 / Math.PI; }
    }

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
        // Do not parent the dome to the camera: that would also inherit
        // camera look rotation and swing the sky with every head
        // movement. LateUpdate copies the camera position and applies
        // the track-heading yaw only.
        controller.followTarget = parent;
        controller.SyncToFollowTarget();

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
                        ConfigureBackgroundMaterials(renderer);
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
        followTarget = parent;
        transform.SetParent(null, false);
        SyncToFollowTarget();
    }

    /// <summary>
    /// Feeds the track heading [radians] at the train. The panorama
    /// yaw follows it so the authored scenery stays in the same
    /// direction relative to travel through curves; looking around
    /// with the camera does not move it.
    /// </summary>
    public void SetTrackHeading(double headingRadians)
    {
        if (double.IsNaN(headingRadians) ||
            double.IsInfinity(headingRadians))
            return;
        trackHeadingRadians = headingRadians;
        SyncToFollowTarget();
    }

    private void LateUpdate()
    {
        SyncToFollowTarget();
    }

    /// <summary>
    /// Keeps the background centred on the camera, yawed to the track
    /// heading but never inheriting the camera look rotation. Public
    /// so hosts/tests can force a sync outside LateUpdate.
    /// </summary>
    public void SyncToFollowTarget()
    {
        if (followTarget == null) return;
        transform.position = followTarget.position;
        transform.rotation = Quaternion.Euler(
            0f, (float)TrackHeadingDegrees, 0f);
    }

    /// <summary>
    /// Clones the instance materials (the shared template materials stay
    /// untouched) and pins them to the Background queue with depth writes
    /// off and no emission, so the dome is drawn first and scenery always
    /// wins over it regardless of mesh bounds or draw order.
    /// </summary>
    private static void ConfigureBackgroundMaterials(MeshRenderer renderer)
    {
        Material[] shared = renderer.sharedMaterials;
        if (shared == null || shared.Length == 0) return;
        var cloned = new Material[shared.Length];
        for (int i = 0; i < shared.Length; i++)
        {
            if (shared[i] == null) continue;
            Material material = new Material(shared[i]);
            material.name = (shared[i].name ?? "Background") +
                " (Background)";
            material.renderQueue = 1000; // Background queue
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor",
                    new Color(0f, 0f, 0f, 1f));
            material.DisableKeyword("_EMISSION");
            cloned[i] = material;
        }
        renderer.sharedMaterials = cloned;
    }

    /// <summary>
    /// One-line material summary for the driving HUD diagnostics: which
    /// texture the active background actually bound and at which queue.
    /// </summary>
    public string BuildMaterialDiagnosticsSummary()
    {
        GameObject active;
        if (string.IsNullOrEmpty(ActiveStructureKey) ||
            !backgroundsByKey.TryGetValue(ActiveStructureKey, out active) ||
            active == null)
            return "背景材質: なし";
        MeshRenderer[] renderers =
            active.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            Material[] materials = renderers[i].sharedMaterials;
            if (materials == null) continue;
            for (int m = 0; m < materials.Length; m++)
            {
                Material material = materials[m];
                if (material == null) continue;
                string textureName = material.mainTexture == null
                    ? "(なし)"
                    : (string.IsNullOrEmpty(material.mainTexture.name)
                        ? "(無名)" : material.mainTexture.name);
                return "背景材質: " + ActiveStructureKey +
                    " tex=" + textureName +
                    " queue=" + material.renderQueue +
                    " 方位" + TrackHeadingDegrees.ToString("0") + "度" +
                    " shader=" + (material.shader == null
                        ? "(なし)" : material.shader.name);
            }
        }
        return "背景材質: " + ActiveStructureKey + " (材質なし)";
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
