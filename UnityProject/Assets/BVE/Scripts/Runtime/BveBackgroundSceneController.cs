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
                    ExtendBackgroundMesh(instance);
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
        // Authored dark backgrounds mark underground sections; gate
        // sun shadows off there so the authored darkness is not
        // darkened a second time by a shadow-shaped overlay.
        BveShadowRuntime.SetUnderground(
            selectedKey.IndexOf("dark",
                StringComparison.OrdinalIgnoreCase) >= 0);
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
    /// Replaces the instance mesh with a vertically extended copy (see
    /// TryBuildExtendedBackgroundMesh). The shared template mesh is never
    /// mutated; when the model is not a panorama cylinder the authored
    /// mesh is kept as-is.
    /// </summary>
    private static void ExtendBackgroundMesh(GameObject instance)
    {
        if (instance == null) return;
        MeshFilter filter = instance.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return;
        Mesh extended;
        if (TryBuildExtendedBackgroundMesh(filter.sharedMesh, out extended) &&
            extended != null)
            filter.sharedMesh = extended;
    }

    /// <summary>
    /// Builds a copy of a background panorama mesh with skirt quads
    /// extending its top and bottom rims vertically, reusing the rim
    /// vertices' UVs and colours so the texture edge texels stretch
    /// instead of ending at a hard rim.
    ///
    /// Authored BVE backgrounds are finite cylinders (Hankyu dark_1 /
    /// fine: radius 600 m, top y=235.6 m, i.e. the rim sits at 21.3
    /// degrees elevation). The cab camera's 60-degree vertical FOV
    /// reaches 30 degrees, so the strip above the rim showed the
    /// camera clear colour as a blue band with a sharp lower edge -
    /// most obvious underground, where dark_1 is pure black and the
    /// band read as "the top of the background is cut off". BVE itself
    /// never shows the rim because its view angle is narrower; here
    /// the authored panorama is preserved exactly and only its edge
    /// texels continue upward/downward, which for dark_1 keeps the
    /// underground view black and for a sky background continues the
    /// sky colour. The extension is capped so the skirt stays inside
    /// the maximum 1500 m draw distance (top rim elevation ~65
    /// degrees for the Hankyu cylinder).
    /// </summary>
    internal static bool TryBuildExtendedBackgroundMesh(
        Mesh source, out Mesh extended)
    {
        extended = null;
        if (source == null) return false;
        Vector3[] vertices = source.vertices;
        if (vertices == null || vertices.Length < 3) return false;

        float minY = float.MaxValue;
        float maxY = float.MinValue;
        float maxRadius = 0f;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i];
            if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                float.IsInfinity(v.x) || float.IsInfinity(v.y) ||
                float.IsInfinity(v.z))
                return false;
            if (v.y < minY) minY = v.y;
            if (v.y > maxY) maxY = v.y;
            float radius = (float)Math.Sqrt(
                (double)v.x * v.x + (double)v.z * v.z);
            if (radius > maxRadius) maxRadius = radius;
        }
        float height = maxY - minY;
        // Only panorama cylinders get skirts; a small or flat model is
        // not a background dome and must keep its authored shape.
        if (maxRadius < 10f || height < 1f) return false;

        // Cap the skirt inside the maximum draw distance so the far
        // plane cannot clip a new rim into view at maximum quality.
        const float maxSkirtDistance = 1425f;
        if (maxRadius >= maxSkirtDistance) return false;
        float maxAbsY = (float)Math.Sqrt(
            (double)maxSkirtDistance * maxSkirtDistance -
            (double)maxRadius * maxRadius);
        float topY = Math.Min(maxY + 2f * maxRadius, maxAbsY);
        float bottomY = Math.Max(minY - 2f * maxRadius, -maxAbsY);
        if (topY <= maxY + 0.5f && bottomY >= minY - 0.5f) return false;

        Vector2[] uvs = source.uv;
        Color[] colors = source.colors;
        bool hasUvs = uvs != null && uvs.Length == vertices.Length;
        bool hasColors = colors != null && colors.Length == vertices.Length;
        int subMeshCount = Math.Max(1, source.subMeshCount);

        var newVertices = new List<Vector3>(vertices);
        var newUvs = new List<Vector2>();
        var newColors = new List<Color>();
        for (int i = 0; i < vertices.Length; i++)
        {
            newUvs.Add(hasUvs ? uvs[i] : Vector2.zero);
            newColors.Add(hasColors ? colors[i] : Color.white);
        }
        var triangles = new List<int>[subMeshCount];
        for (int s = 0; s < subMeshCount; s++)
            triangles[s] = new List<int>(source.GetTriangles(s));

        float rimEpsilon = Math.Max(0.01f, height * 0.001f);
        int skirtQuads = 0;
        for (int s = 0; s < subMeshCount; s++)
        {
            int[] sourceTriangles = source.GetTriangles(s);
            if (sourceTriangles == null) continue;
            for (int t = 0; t + 2 < sourceTriangles.Length; t += 3)
            {
                for (int e = 0; e < 3; e++)
                {
                    int a = sourceTriangles[t + e];
                    int b = sourceTriangles[t + (e + 1) % 3];
                    if (a < 0 || b < 0 || a >= vertices.Length ||
                        b >= vertices.Length || a == b)
                        continue;
                    bool topEdge = vertices[a].y >= maxY - rimEpsilon &&
                        vertices[b].y >= maxY - rimEpsilon;
                    bool bottomEdge = vertices[a].y <= minY + rimEpsilon &&
                        vertices[b].y <= minY + rimEpsilon;
                    if (topEdge && topY > maxY + 0.5f)
                    {
                        AddSkirtQuad(newVertices, newUvs, newColors,
                            triangles[s], vertices, uvs, colors,
                            hasUvs, hasColors, a, b, topY, true);
                        skirtQuads++;
                    }
                    else if (bottomEdge && bottomY < minY - 0.5f)
                    {
                        AddSkirtQuad(newVertices, newUvs, newColors,
                            triangles[s], vertices, uvs, colors,
                            hasUvs, hasColors, a, b, bottomY, false);
                        skirtQuads++;
                    }
                }
            }
        }
        if (skirtQuads == 0) return false;

        var mesh = new Mesh();
        mesh.name = (source.name ?? "BVE Background") + " (Extended)";
        if (newVertices.Count > 65535)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(newVertices);
        mesh.SetUVs(0, newUvs);
        mesh.SetColors(newColors);
        mesh.subMeshCount = subMeshCount;
        for (int s = 0; s < subMeshCount; s++)
            mesh.SetTriangles(triangles[s], s, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        extended = mesh;
        return true;
    }

    private static void AddSkirtQuad(
        List<Vector3> newVertices,
        List<Vector2> newUvs,
        List<Color> newColors,
        List<int> triangles,
        Vector3[] vertices,
        Vector2[] uvs,
        Color[] colors,
        bool hasUvs,
        bool hasColors,
        int a,
        int b,
        float skirtY,
        bool top)
    {
        int aSkirt = newVertices.Count;
        newVertices.Add(new Vector3(vertices[a].x, skirtY, vertices[a].z));
        newUvs.Add(hasUvs ? uvs[a] : Vector2.zero);
        newColors.Add(hasColors ? colors[a] : Color.white);
        int bSkirt = newVertices.Count;
        newVertices.Add(new Vector3(vertices[b].x, skirtY, vertices[b].z));
        newUvs.Add(hasUvs ? uvs[b] : Vector2.zero);
        newColors.Add(hasColors ? colors[b] : Color.white);
        // Winding matches the authored rim face orientation; the BVE
        // scenery shaders are double-sided, so this only keeps normals
        // consistent for any fallback shader.
        if (top)
        {
            triangles.Add(a); triangles.Add(bSkirt); triangles.Add(b);
            triangles.Add(a); triangles.Add(aSkirt); triangles.Add(bSkirt);
        }
        else
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(bSkirt);
            triangles.Add(a); triangles.Add(bSkirt); triangles.Add(aSkirt);
        }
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
            // The dome must never receive shadows (see renderer flags).
            if (material.HasProperty("_ShadowReceive"))
                material.SetFloat("_ShadowReceive", 0f);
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
