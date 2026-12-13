using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one Unity hierarchy per consist car from parsed DirectX .x models.
/// Frame paths and their identity Unity nodes are preserved so parsed
/// AnimationSets can animate the already bind-transformed mesh geometry.
/// </summary>
public static class BveVehicleConsistModelFactory
{
    public static bool TryCreateCarRoots(
        BveXModel[] perCarModels,
        out GameObject[] carRoots,
        out List<Mesh> ownedMeshes,
        out List<Material> ownedMaterials,
        out List<string> diagnostics)
    {
        return TryCreateCarRoots(perCarModels, null, out carRoots,
            out ownedMeshes, out ownedMaterials, out diagnostics);
    }

    public static bool TryCreateCarRoots(
        BveXModel[] perCarModels,
        IDictionary<BveXMaterial, Texture2D> resolvedTextures,
        out GameObject[] carRoots,
        out List<Mesh> ownedMeshes,
        out List<Material> ownedMaterials,
        out List<string> diagnostics)
    {
        carRoots = null;
        ownedMeshes = new List<Mesh>();
        ownedMaterials = new List<Material>();
        diagnostics = new List<string>();
        if (perCarModels == null || perCarModels.Length == 0 ||
            perCarModels.Length > 200)
        {
            diagnostics.Add("編成車両モデルは1～200両分を指定してください。");
            return false;
        }

        var createdRoots = new List<GameObject>(perCarModels.Length);
        for (int carIndex = 0; carIndex < perCarModels.Length; carIndex++)
        {
            BveXModel model = perCarModels[carIndex];
            if (model == null || !model.IsValid ||
                model.Meshes == null || model.Meshes.Count == 0)
            {
                diagnostics.Add((carIndex + 1) +
                    "両目の .x モデルが未解析、または有効なMeshを含みません。");
                DestroyRoots(createdRoots);
                DestroyResources(ownedMeshes, ownedMaterials);
                return false;
            }

            BveXUnityModelResult carModel = null;
            try
            {
                carModel = BveXUnityModelFactory.Create(
                    model, "BVE Consist Car " + (carIndex + 1),
                    resolvedTextures);
                if (carModel.Diagnostics != null)
                    diagnostics.AddRange(carModel.Diagnostics);
                if (carModel.Meshes != null)
                    ownedMeshes.AddRange(carModel.Meshes);
                if (carModel.Materials != null)
                    ownedMaterials.AddRange(carModel.Materials);

                if (!carModel.IsValid || carModel.GameObject == null ||
                    carModel.Meshes == null ||
                    carModel.Meshes.Count != model.Meshes.Count)
                {
                    if (carModel.GameObject != null)
                        UnityEngine.Object.Destroy(carModel.GameObject);
                    DestroyRoots(createdRoots);
                    DestroyResources(ownedMeshes, ownedMaterials);
                    diagnostics.Add((carIndex + 1) +
                        "両目の .x モデル階層をUnityへ変換できません。");
                    return false;
                }

                if (model.AnimationSets != null && model.AnimationSets.Count > 0)
                {
                    if (carModel.FrameTransforms == null ||
                        carModel.FrameTransforms.Count != model.Frames.Count ||
                        (carModel.SkinnedRenderers != null &&
                         carModel.SkinnedRenderers.Count > 0 &&
                         (carModel.BoneTransforms == null ||
                          carModel.BoneTransforms.Count != model.Frames.Count)))
                    {
                        UnityEngine.Object.Destroy(carModel.GameObject);
                        DestroyRoots(createdRoots);
                        DestroyResources(ownedMeshes, ownedMaterials);
                        diagnostics.Add((carIndex + 1) +
                            "両目のアニメーションFrame階層を解決できません。");
                        return false;
                    }

                    BveXAnimationRuntime animationRuntime =
                        carModel.GameObject.AddComponent<BveXAnimationRuntime>();
                    string animationDiagnostic = string.Empty;
                    if (animationRuntime == null ||
                        !animationRuntime.Initialize(
                            model, carModel.FrameTransforms,
                            carModel.BoneTransforms != null &&
                                carModel.BoneTransforms.Count > 0
                                ? carModel.BoneTransforms : null,
                            out animationDiagnostic))
                    {
                        UnityEngine.Object.Destroy(carModel.GameObject);
                        DestroyRoots(createdRoots);
                        DestroyResources(ownedMeshes, ownedMaterials);
                        diagnostics.Add((carIndex + 1) +
                            "両目の .x AnimationSetを初期化できません: " +
                            (animationRuntime == null
                                ? "BveXAnimationRuntimeを追加できません。"
                                : animationDiagnostic));
                        return false;
                    }
                }

                createdRoots.Add(carModel.GameObject);
            }
            catch (Exception ex)
            {
                if (carModel != null && carModel.GameObject != null)
                    UnityEngine.Object.Destroy(carModel.GameObject);
                DestroyRoots(createdRoots);
                DestroyResources(ownedMeshes, ownedMaterials);
                diagnostics.Add((carIndex + 1) +
                    "両目の車両モデル階層を作成できません: " + ex.Message);
                return false;
            }
        }

        carRoots = createdRoots.ToArray();
        return true;
    }

    public static void DestroyRoots(GameObject[] roots)
    {
        if (roots == null) return;
        for (int i = 0; i < roots.Length; i++)
            if (roots[i] != null)
                UnityEngine.Object.Destroy(roots[i]);
    }

    public static void DestroyResources(
        IList<Mesh> meshes, IList<Material> materials)
    {
        if (materials != null)
        {
            for (int i = 0; i < materials.Count; i++)
                if (materials[i] != null)
                    UnityEngine.Object.Destroy(materials[i]);
            materials.Clear();
        }
        if (meshes != null)
        {
            for (int i = 0; i < meshes.Count; i++)
                if (meshes[i] != null)
                    UnityEngine.Object.Destroy(meshes[i]);
            meshes.Clear();
        }
    }

    private static void DestroyRoots(List<GameObject> roots)
    {
        if (roots == null) return;
        for (int i = 0; i < roots.Count; i++)
            if (roots[i] != null)
                UnityEngine.Object.Destroy(roots[i]);
    }
}
