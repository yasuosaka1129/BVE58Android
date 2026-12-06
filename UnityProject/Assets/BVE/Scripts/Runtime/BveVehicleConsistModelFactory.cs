using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one Unity hierarchy per consist car from already parsed text-.x
/// vehicle models. The caller supplies the per-car model documents; BVE's
/// Vehicle.txt does not provide a universal body-model field to infer them from.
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

            GameObject root = null;
            try
            {
                root = new GameObject("BVE Consist Car " + (carIndex + 1));
                for (int meshIndex = 0; meshIndex < model.Meshes.Count; meshIndex++)
                {
                    BveXUnityModelResult meshResult = BveXUnityModelFactory.Create(
                        model.Meshes[meshIndex],
                        "Car " + (carIndex + 1) + " Mesh " + (meshIndex + 1),
                        resolvedTextures);
                    if (meshResult.Diagnostics != null)
                        diagnostics.AddRange(meshResult.Diagnostics);
                    if (!meshResult.IsValid || meshResult.GameObject == null)
                    {
                        if (meshResult.GameObject != null)
                            UnityEngine.Object.Destroy(meshResult.GameObject);
                        if (meshResult.Mesh != null)
                            ownedMeshes.Add(meshResult.Mesh);
                        if (meshResult.Materials != null)
                            ownedMaterials.AddRange(meshResult.Materials);
                        UnityEngine.Object.Destroy(root);
                        DestroyRoots(createdRoots);
                        DestroyResources(ownedMeshes, ownedMaterials);
                        diagnostics.Add((carIndex + 1) +
                            "両目のMesh " + (meshIndex + 1) + " をUnityモデルに変換できません。");
                        return false;
                    }

                    if (meshResult.Mesh != null) ownedMeshes.Add(meshResult.Mesh);
                    if (meshResult.Materials != null)
                        ownedMaterials.AddRange(meshResult.Materials);
                    meshResult.GameObject.transform.SetParent(root.transform, false);
                }
                createdRoots.Add(root);
            }
            catch (Exception ex)
            {
                if (root != null) UnityEngine.Object.Destroy(root);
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
