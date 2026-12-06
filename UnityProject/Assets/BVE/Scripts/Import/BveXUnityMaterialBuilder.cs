using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Converts the supported DirectX .x diffuse material values into Unity
/// materials. Texture filenames are retained as metadata; the structure
/// loader resolves and applies supported PNG/JPEG textures after this stage.
/// </summary>
public static class BveXUnityMaterialBuilder
{
    public static bool TryBuild(
        BveXMesh source,
        out List<Material> materials,
        out List<string> diagnostics)
    {
        return TryBuild(source, null, out materials, out diagnostics);
    }

    public static bool TryBuild(
        BveXMesh source,
        IDictionary<BveXMaterial, Texture2D> resolvedTextures,
        out List<Material> materials,
        out List<string> diagnostics)
    {
        materials = new List<Material>();
        diagnostics = new List<string>();
        if (source == null)
        {
            diagnostics.Add("材質変換元の .x Mesh がありません。");
            return false;
        }

        Shader shader = Shader.Find("Standard");
        if (shader == null)
            shader = Shader.Find("Diffuse");
        if (shader == null)
        {
            diagnostics.Add("Unityで利用可能な標準シェーダーが見つかりません。");
            return false;
        }

        int count = source.Materials == null || source.Materials.Count == 0
            ? 1 : source.Materials.Count;
        for (int i = 0; i < count; i++)
        {
            BveXMaterial sourceMaterial =
                source.Materials != null && source.Materials.Count > 0
                    ? source.Materials[i] : null;
            float red = sourceMaterial != null ? sourceMaterial.Red : 0.7f;
            float green = sourceMaterial != null ? sourceMaterial.Green : 0.7f;
            float blue = sourceMaterial != null ? sourceMaterial.Blue : 0.7f;
            float alpha = sourceMaterial != null ? sourceMaterial.Alpha : 1f;

            if (!IsFinite(red) || !IsFinite(green) ||
                !IsFinite(blue) || !IsFinite(alpha))
            {
                diagnostics.Add("材質 " + i + " に有限でない色成分があります。");
                DisposeCreated(materials);
                materials.Clear();
                return false;
            }

            Material material = new Material(shader);
            material.name = sourceMaterial != null &&
                !string.IsNullOrEmpty(sourceMaterial.Name)
                    ? sourceMaterial.Name : "BVE .x Material " + i;
            material.color = new Color(
                Mathf.Clamp01(red), Mathf.Clamp01(green),
                Mathf.Clamp01(blue), Mathf.Clamp01(alpha));
            Texture2D resolvedTexture;
            if (sourceMaterial != null && resolvedTextures != null &&
                resolvedTextures.TryGetValue(sourceMaterial, out resolvedTexture) &&
                resolvedTexture != null)
            {
                material.mainTexture = resolvedTexture;
            }
            materials.Add(material);

            if (red < 0f || red > 1f || green < 0f || green > 1f ||
                blue < 0f || blue > 1f || alpha < 0f || alpha > 1f)
                diagnostics.Add("材質 " + i +
                    " の色成分をUnityの0～1範囲に収めました。");
        }

        return materials.Count == count;
    }

    private static void DisposeCreated(List<Material> materials)
    {
        for (int i = 0; i < materials.Count; i++)
            if (materials[i] != null)
                UnityEngine.Object.Destroy(materials[i]);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
