using UnityEngine;

/// <summary>
/// Selects a shader that is actually available in the active Unity render
/// pipeline. This avoids creating shaderless magenta renderers when a project
/// uses URP instead of the Built-in Render Pipeline.
/// </summary>
public static class BveRuntimeMaterialUtility
{
    private static readonly string[] ShaderCandidates =
    {
        "Standard",
        "Diffuse",
        "Unlit/Color",
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Unlit",
        "Sprites/Default",
        "UI/Default"
    };

    public static Shader FindCompatibleShader(out string diagnostic)
    {
        diagnostic = string.Empty;
        for (int i = 0; i < ShaderCandidates.Length; i++)
        {
            Shader shader = Shader.Find(ShaderCandidates[i]);
            if (shader != null)
            {
                diagnostic = "描画シェーダー: " + ShaderCandidates[i];
                return shader;
            }
        }
        diagnostic = "利用可能な描画シェーダーがありません。URP/Built-in向けシェーダーを確認してください。";
        return null;
    }

    public static bool TryCreateMaterial(
        string materialName,
        Color color,
        out Material material,
        out string diagnostic)
    {
        material = null;
        diagnostic = string.Empty;
        string selectedName;
        Shader selected = FindCompatibleShader(out selectedName);
        if (selected == null)
        {
            diagnostic = selectedName;
            return false;
        }

        try
        {
            material = new Material(selected);
            material.name = string.IsNullOrEmpty(materialName)
                ? "BVE Runtime Material" : materialName;
            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            diagnostic = "描画シェーダー: " + selectedName;
            return true;
        }
        catch (System.Exception ex)
        {
            if (material != null)
                Object.Destroy(material);
            material = null;
            diagnostic = "描画マテリアルを作成できません: " + ex.Message;
            return false;
        }
    }
}
