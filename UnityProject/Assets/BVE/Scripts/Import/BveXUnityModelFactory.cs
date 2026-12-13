using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class BveXUnityModelResult
{
    public GameObject GameObject;
    // Mesh remains the first mesh for backwards compatibility with callers
    // that import a single-mesh asset.
    public Mesh Mesh;
    public List<Mesh> Meshes = new List<Mesh>();
    public List<Material> Materials = new List<Material>();
    // Stable source Frame paths mapped to identity Unity nodes. Consumers can
    // bind animation or other per-frame behavior without searching names.
    public Dictionary<string, Transform> FrameTransforms =
        new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
    // Separate bind-pose skeleton: visual Frame nodes remain identity-based
    // for baked static geometry, while bone nodes retain source bind transforms.
    public Dictionary<string, Transform> BoneTransforms =
        new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
    public List<SkinnedMeshRenderer> SkinnedRenderers =
        new List<SkinnedMeshRenderer>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Creates renderable Unity objects from parsed DirectX .x meshes.
/// The parser currently bakes each Frame's accumulated transform into its
/// mesh vertices. Frame GameObjects created here therefore preserve the
/// source hierarchy as identity grouping nodes; applying Frame transforms
/// again would incorrectly double-transform the geometry.
/// </summary>
public static class BveXUnityModelFactory
{
    public static BveXUnityModelResult Create(BveXMesh source, string objectName)
    {
        return Create(source, objectName, null);
    }

    public static BveXUnityModelResult Create(
        BveXMesh source,
        string objectName,
        IDictionary<BveXMaterial, Texture2D> resolvedTextures)
    {
        var result = new BveXUnityModelResult();
        BveXUnityMeshResult meshResult = BveXUnityMeshBuilder.Build(
            source, objectName);
        result.Diagnostics.AddRange(meshResult.Diagnostics);
        if (!meshResult.IsValid || meshResult.Mesh == null)
            return result;

        List<Material> materials = null;
        List<string> materialDiagnostics;
        if (!BveXUnityMaterialBuilder.TryBuild(
            source, resolvedTextures, out materials, out materialDiagnostics))
        {
            result.Diagnostics.AddRange(materialDiagnostics);
            UnityEngine.Object.Destroy(meshResult.Mesh);
            return result;
        }
        result.Diagnostics.AddRange(materialDiagnostics);

        GameObject instance = null;
        try
        {
            instance = new GameObject(string.IsNullOrEmpty(objectName)
                ? "BVE .x Model" : objectName);
            MeshFilter filter = instance.AddComponent<MeshFilter>();
            filter.sharedMesh = meshResult.Mesh;
            MeshRenderer renderer = instance.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials.ToArray();

            result.GameObject = instance;
            result.Mesh = meshResult.Mesh;
            result.Meshes.Add(meshResult.Mesh);
            result.Materials.AddRange(materials);
            result.IsValid = true;
            return result;
        }
        catch (Exception ex)
        {
            if (instance != null) UnityEngine.Object.Destroy(instance);
            UnityEngine.Object.Destroy(meshResult.Mesh);
            for (int i = 0; i < materials.Count; i++)
                if (materials[i] != null)
                    UnityEngine.Object.Destroy(materials[i]);
            result.Diagnostics.Add("Unityモデルオブジェクトを生成できません: " + ex.Message);
            return result;
        }
    }

    /// <summary>
    /// Builds every Mesh in a parsed .x model under its original Frame path.
    /// Geometry is already in model space because BveXModelParser applies the
    /// accumulated FrameTransformMatrix during parsing.
    /// </summary>
    public static BveXUnityModelResult Create(
        BveXModel source,
        string objectName,
        IDictionary<BveXMaterial, Texture2D> resolvedTextures)
    {
        var result = new BveXUnityModelResult();
        if (source == null || !source.IsValid || source.Meshes == null ||
            source.Meshes.Count == 0)
        {
            result.Diagnostics.Add("有効な .x モデルまたはMeshがありません。");
            return result;
        }

        bool hasSkinning = false;
        for (int meshIndex = 0; meshIndex < source.Meshes.Count; meshIndex++)
        {
            BveXMesh candidate = source.Meshes[meshIndex];
            if (candidate != null && candidate.SkinWeights != null &&
                candidate.SkinWeights.Count > 0)
            {
                hasSkinning = true;
                break;
            }
        }

        GameObject root = null;
        var frameObjects = new Dictionary<string, GameObject>(
            StringComparer.OrdinalIgnoreCase);
        var boneFrameObjects = new Dictionary<string, GameObject>(
            StringComparer.OrdinalIgnoreCase);
        try
        {
            root = new GameObject(string.IsNullOrEmpty(objectName)
                ? "BVE .x Model" : objectName);
            result.GameObject = root;

            // Parser order is parent-before-child. Frame nodes intentionally
            // remain identity transforms: mesh vertices already include the
            // full source Frame transform.
            if (source.Frames != null)
            {
                for (int i = 0; i < source.Frames.Count; i++)
                {
                    BveXFrame frame = source.Frames[i];
                    if (frame == null || string.IsNullOrEmpty(frame.Name))
                    {
                        result.Diagnostics.Add("名前のないFrameをスキップしました。");
                        continue;
                    }
                    string framePath = string.IsNullOrEmpty(frame.ParentName)
                        ? frame.Name : frame.ParentName + "/" + frame.Name;
                    if (frameObjects.ContainsKey(framePath))
                    {
                        result.Diagnostics.Add("Frameパスが重複しています: " + framePath);
                        DestroyResult(result);
                        return result;
                    }

                    GameObject frameObject = new GameObject(frame.Name);
                    GameObject parentObject = root;
                    if (!string.IsNullOrEmpty(frame.ParentName))
                    {
                        if (!frameObjects.TryGetValue(
                            frame.ParentName, out parentObject))
                        {
                            result.Diagnostics.Add("親Frameが見つかりません: " +
                                frame.ParentName);
                            UnityEngine.Object.Destroy(frameObject);
                            DestroyResult(result);
                            return result;
                        }
                    }
                    frameObject.transform.SetParent(
                        parentObject.transform, false);
                    frameObjects.Add(framePath, frameObject);
                    result.FrameTransforms.Add(framePath, frameObject.transform);

                    if (hasSkinning)
                    {
                    GameObject boneFrameObject = new GameObject(frame.Name + " Bone");
                        GameObject boneParentObject = root;
                        if (!string.IsNullOrEmpty(frame.ParentName) &&
                            !boneFrameObjects.TryGetValue(
                                frame.ParentName, out boneParentObject))
                        {
                            result.Diagnostics.Add("ボーン親Frameが見つかりません: " +
                                frame.ParentName);
                            UnityEngine.Object.Destroy(boneFrameObject);
                            DestroyResult(result);
                            return result;
                        }
                        if (!TryApplyDirectXLocalTransform(
                            boneFrameObject.transform, frame.LocalTransform))
                        {
                            result.Diagnostics.Add("ボーンFrameのbind poseをUnity Transformへ変換できません: " +
                                framePath);
                            UnityEngine.Object.Destroy(boneFrameObject);
                            DestroyResult(result);
                            return result;
                        }
                        boneFrameObject.transform.SetParent(
                            boneParentObject.transform, false);
                        boneFrameObjects.Add(framePath, boneFrameObject);
                        result.BoneTransforms.Add(
                            framePath, boneFrameObject.transform);
    
                    }
                }
            }

            for (int i = 0; i < source.Meshes.Count; i++)
            {
                BveXMesh sourceMesh = source.Meshes[i];
                if (sourceMesh == null)
                {
                    result.Diagnostics.Add("Mesh " + i + " がnullです。");
                    DestroyResult(result);
                    return result;
                }

                BveXUnityModelResult meshObject = Create(
                    sourceMesh,
                    string.IsNullOrEmpty(sourceMesh.Name)
                        ? "Mesh " + i : sourceMesh.Name,
                    resolvedTextures);
                result.Diagnostics.AddRange(meshObject.Diagnostics);
                if (!meshObject.IsValid || meshObject.GameObject == null)
                {
                    DestroyResult(result);
                    return result;
                }

                GameObject parent = root;
                if (!string.IsNullOrEmpty(sourceMesh.FramePath) &&
                    !frameObjects.TryGetValue(sourceMesh.FramePath, out parent))
                {
                    result.Diagnostics.Add("Meshの所属Frameが見つかりません: " +
                        sourceMesh.FramePath);
                    DestroyResult(meshObject);
                    DestroyResult(result);
                    return result;
                }

                if (sourceMesh.SkinWeights != null &&
                    sourceMesh.SkinWeights.Count > 0)
                {
                    BoneWeight[] skinWeights;
                    Transform[] skinBones;
                    Matrix4x4[] bindPoses;
                    string skinDiagnostic;
                    if (!BveXUnitySkinningBuilder.TryBuild(
                        source, sourceMesh, result.BoneTransforms,
                        root.transform, out skinWeights, out skinBones,
                        out bindPoses, out skinDiagnostic))
                    {
                        result.Diagnostics.Add("Mesh '" +
                            (sourceMesh.Name ?? i.ToString()) +
                            "' のスキニングを生成できません: " + skinDiagnostic);
                        DestroyResult(meshObject);
                        DestroyResult(result);
                        return result;
                    }

                    meshObject.Mesh.boneWeights = skinWeights;
                    meshObject.Mesh.bindposes = bindPoses;
                    MeshRenderer staticRenderer =
                        meshObject.GameObject.GetComponent<MeshRenderer>();
                    if (staticRenderer != null) staticRenderer.enabled = false;
                    SkinnedMeshRenderer skinnedRenderer =
                        meshObject.GameObject.AddComponent<SkinnedMeshRenderer>();
                    skinnedRenderer.sharedMesh = meshObject.Mesh;
                    skinnedRenderer.sharedMaterials = meshObject.Materials.ToArray();
                    skinnedRenderer.bones = skinBones;
                    skinnedRenderer.rootBone = root.transform;
                    result.SkinnedRenderers.Add(skinnedRenderer);

                    // Skinned vertices are already in model-root coordinates;
                    // parent the renderer at the model root, not under a Frame.
                    meshObject.GameObject.transform.SetParent(
                        root.transform, false);
                }
                else
                {
                    meshObject.GameObject.transform.SetParent(
                        parent.transform, false);
                }
                result.Meshes.AddRange(meshObject.Meshes);
                result.Materials.AddRange(meshObject.Materials);
            }

            result.GameObject = root;
            result.Mesh = result.Meshes.Count > 0 ? result.Meshes[0] : null;
            result.IsValid = result.Meshes.Count == source.Meshes.Count;
            if (!result.IsValid)
            {
                result.Diagnostics.Add("全MeshをUnityモデルに接続できませんでした。");
                DestroyResult(result);
            }
            return result;
        }
        catch (Exception ex)
        {
            if (root != null) DestroyResult(result);
            result.Diagnostics.Add("複数Meshモデルを生成できません: " + ex.Message);
            return result;
        }
    }

    public static BveXUnityModelResult Create(
        BveXModel source,
        string objectName)
    {
        return Create(source, objectName, null);
    }

    /// <summary>
    /// Releases a partially or fully built model result. Use before ownership
    /// of its meshes/materials has been transferred to a scene-level resource
    /// collection.
    /// </summary>
    public static void DestroyResult(BveXUnityModelResult result)
    {
        if (result == null) return;
        bool primaryMeshIsListed = result.Meshes != null &&
            result.Mesh != null && result.Meshes.Contains(result.Mesh);
        if (result.GameObject != null)
            UnityEngine.Object.Destroy(result.GameObject);
        if (result.Meshes != null)
        {
            for (int i = 0; i < result.Meshes.Count; i++)
                if (result.Meshes[i] != null)
                    UnityEngine.Object.Destroy(result.Meshes[i]);
            result.Meshes.Clear();
        }
        if (result.Mesh != null && !primaryMeshIsListed)
            UnityEngine.Object.Destroy(result.Mesh);
        if (result.Materials != null)
        {
            for (int i = 0; i < result.Materials.Count; i++)
                if (result.Materials[i] != null)
                    UnityEngine.Object.Destroy(result.Materials[i]);
            result.Materials.Clear();
        }
        result.GameObject = null;
        result.Mesh = null;
        result.IsValid = false;
        if (result.FrameTransforms != null) result.FrameTransforms.Clear();
        if (result.BoneTransforms != null) result.BoneTransforms.Clear();
        if (result.SkinnedRenderers != null) result.SkinnedRenderers.Clear();
    }

    private static bool TryApplyDirectXLocalTransform(
        Transform target, float[] directXMatrix)
    {
        if (target == null) return false;
        float[] scale, rotation, position;
        if (!BveXAnimationTransformBuilder.TryDecomposeDirectXMatrix(
            directXMatrix, out scale, out rotation, out position))
            return false;
        target.localPosition = new Vector3(position[0], position[1], position[2]);
        target.localRotation = new Quaternion(
            rotation[0], rotation[1], rotation[2], rotation[3]);
        target.localScale = new Vector3(scale[0], scale[1], scale[2]);
        return true;
    }
}
