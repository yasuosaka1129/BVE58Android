using System.Collections.Generic;
using UnityEngine;

public sealed class BveXUnityModelResult
{
    public GameObject GameObject;
    public Mesh Mesh;
    public List<Material> Materials = new List<Material>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Creates a renderable Unity GameObject from one parsed text-.x Mesh.
/// Route-relative placement and texture loading are intentionally handled by
/// later stages; this factory only connects validated mesh and diffuse material data.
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

        List<Material> materials;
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
            result.Materials.AddRange(materials);
            result.IsValid = true;
            return result;
        }
        catch (System.Exception ex)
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
}
