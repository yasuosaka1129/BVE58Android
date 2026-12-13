using UnityEngine;

/// <summary>
/// Selects a shader that is actually available in the active Unity render
/// pipeline. This avoids creating shaderless magenta renderers when a project
/// uses URP instead of the Built-in Render Pipeline.
/// </summary>
public static class BveRuntimeMaterialUtility
{
    private static readonly string[] BuiltInShaderCandidates =
    {
        // Built-in Standard variant consumes DirectX .x MeshVertexColors.
        "BVE/VertexColorStandard",
        "Standard",
        "Diffuse",
        "Unlit/Color",
        "Sprites/Default",
        "UI/Default"
    };

    private static readonly string[] UniversalRenderPipelineShaderCandidates =
    {
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Unlit",
        "Unlit/Color",
        "Sprites/Default",
        "UI/Default"
    };

    public static Shader FindCompatibleShader(out string diagnostic)
    {
        diagnostic = string.Empty;
        // Shader.Find only checks whether a shader asset can be found; it does
        // not guarantee that the shader is supported by the active pipeline.
        // Prefer URP shaders whenever a Scriptable Render Pipeline is active,
        // otherwise a found Built-in Standard shader can render bright pink.
        bool scriptablePipelineActive =
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
        string[] candidates = scriptablePipelineActive
            ? UniversalRenderPipelineShaderCandidates
            : BuiltInShaderCandidates;

        // Shader.Find alone does not keep a shader in a Player build. The
        // Resources copy is included in Android builds and is preferred for
        // the Built-in pipeline; retain Shader.Find as an Editor/legacy fallback.
        if (!scriptablePipelineActive)
        {
            Shader bundledVertexColorShader =
                Resources.Load<Shader>("BVE/BveVertexColorStandard");
            if (bundledVertexColorShader != null)
            {
                diagnostic =
                    "描画シェーダー: BVE/VertexColorStandard (Resources)";
                return bundledVertexColorShader;
            }
        }

        for (int i = 0; i < candidates.Length; i++)
        {
            Shader shader = Shader.Find(candidates[i]);
            if (shader != null)
            {
                diagnostic = "描画シェーダー: " + candidates[i] +
                    (scriptablePipelineActive ? " (SRP)" : " (Built-in)");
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
