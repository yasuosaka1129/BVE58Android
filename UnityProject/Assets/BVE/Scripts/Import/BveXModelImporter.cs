using System;
using System.Collections.Generic;

[Serializable]
public sealed class BveXTextureReference
{
    public int MaterialIndex;
    public string OriginalPath;
    public BveAssetReferenceResult Resolution;
}

[Serializable]
public sealed class BveXModelImportResult
{
    public string SourcePath;
    public BveXModel Model;
    public List<BveXTextureReference> Textures = new List<BveXTextureReference>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Connects parsed text .x materials to files in the selected Scenarios tree.
/// This stage resolves texture paths but does not decode or upload texture pixels.
/// </summary>
public static class BveXModelImporter
{
    public static BveXModelImportResult ImportText(
        string modelRelativePath,
        string text,
        ISet<string> availableRelativePaths)
    {
        var result = new BveXModelImportResult
        {
            SourcePath = modelRelativePath ?? string.Empty,
            Model = BveXModelParser.Parse(text)
        };

        if (result.Model == null || !result.Model.IsValid)
        {
            if (result.Model != null)
                result.Diagnostics.AddRange(result.Model.Diagnostics);
            else
                result.Diagnostics.Add("Xモデルの解析結果がありません。");
            return result;
        }

        for (int meshIndex = 0; meshIndex < result.Model.Meshes.Count; meshIndex++)
        {
            BveXMesh mesh = result.Model.Meshes[meshIndex];
            for (int materialIndex = 0; materialIndex < mesh.Materials.Count; materialIndex++)
            {
                string texturePath = mesh.Materials[materialIndex].TextureFilename;
                if (string.IsNullOrWhiteSpace(texturePath)) continue;

                BveAssetReferenceResult resolution = BveAssetReferenceResolver.Resolve(
                    modelRelativePath, texturePath, availableRelativePaths);
                result.Textures.Add(new BveXTextureReference
                {
                    MaterialIndex = materialIndex,
                    OriginalPath = texturePath,
                    Resolution = resolution
                });

                if (!resolution.Exists)
                    result.Diagnostics.Add("材質 '" +
                        (mesh.Materials[materialIndex].Name ?? materialIndex.ToString()) +
                        "' のテクスチャを解決できません: " + texturePath);
                else if (resolution.FormatInfo == null ||
                    resolution.FormatInfo.Kind != BveAssetKind.Texture &&
                    resolution.FormatInfo.Kind != BveAssetKind.Image)
                    result.Diagnostics.Add("材質 '" +
                        (mesh.Materials[materialIndex].Name ?? materialIndex.ToString()) +
                        "' の参照先は画像素材として認識されません: " + texturePath);
            }
        }

        result.IsValid = result.Diagnostics.Count == 0;
        return result;
    }
}
