using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Parsed per-car text-.x models plus their resolved Unity textures.
/// Texture failures are non-fatal: the corresponding material keeps its
/// diffuse color and a diagnostic is retained.
/// </summary>
public sealed class BveVehicleConsistModelAssetSet
{
    public BveXModel[] Models;
    public Dictionary<BveXMaterial, Texture2D> Textures =
        new Dictionary<BveXMaterial, Texture2D>();
    public List<Texture2D> OwnedTextures = new List<Texture2D>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Loads vehicle .x files and referenced PNG/JPEG textures from the selected
/// Scenarios tree. All references are constrained to that tree.
/// </summary>
public static class BveVehicleConsistModelAssetLoader
{
    private const int MaximumModelBytes = 64 * 1024 * 1024;
    private const int MaximumTextureBytes = 32 * 1024 * 1024;
    private const int MaximumCars = 200;

    public static bool TryLoad(
        IBveScenarioTree scenarioTree,
        string[] scenarioRelativeModelPaths,
        out BveVehicleConsistModelAssetSet assets,
        out List<string> diagnostics)
    {
        assets = null;
        diagnostics = new List<string>();
        if (scenarioTree == null)
        {
            diagnostics.Add("Scenarios フォルダーが接続されていません。");
            return false;
        }
        if (scenarioRelativeModelPaths == null ||
            scenarioRelativeModelPaths.Length == 0 ||
            scenarioRelativeModelPaths.Length > MaximumCars)
        {
            diagnostics.Add("車両モデルパスは1～200両分を指定してください。");
            return false;
        }

        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string path in scenarioTree.EnumerateFilesRecursively())
            {
                string normalized;
                if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                    available.Add(normalized);
            }
        }
        catch (Exception ex)
        {
            diagnostics.Add("Scenarios 内のファイル一覧を取得できません: " + ex.Message);
            return false;
        }

        var result = new BveVehicleConsistModelAssetSet();
        var textureCache = new Dictionary<string, Texture2D>(
            StringComparer.OrdinalIgnoreCase);
        var loadedModels = new BveXModel[scenarioRelativeModelPaths.Length];

        for (int carIndex = 0; carIndex < scenarioRelativeModelPaths.Length; carIndex++)
        {
            string modelPath;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                scenarioRelativeModelPaths[carIndex], out modelPath) ||
                !available.Contains(modelPath))
            {
                diagnostics.Add((carIndex + 1) +
                    "両目のモデルパスが不正、またはScenarios内にありません: " +
                    scenarioRelativeModelPaths[carIndex]);
                DestroyTextures(result.OwnedTextures);
                return false;
            }

            byte[] modelBytes;
            try
            {
                modelBytes = scenarioTree.ReadAllBytes(modelPath);
            }
            catch (Exception ex)
            {
                diagnostics.Add((carIndex + 1) + "両目のモデルを読み込めません: " +
                    modelPath + " (" + ex.Message + ")");
                DestroyTextures(result.OwnedTextures);
                return false;
            }
            if (modelBytes == null || modelBytes.Length == 0 ||
                modelBytes.Length > MaximumModelBytes)
            {
                diagnostics.Add((carIndex + 1) +
                    "両目のモデルが空、または64MBを超えています: " + modelPath);
                DestroyTextures(result.OwnedTextures);
                return false;
            }

            string modelText;
            try
            {
                modelText = BveTextEncodingDecoder.DecodeAuto(modelBytes, "windows-31j");
            }
            catch (Exception ex)
            {
                diagnostics.Add((carIndex + 1) + "両目のモデル文字コードを変換できません: " +
                    modelPath + " (" + ex.Message + ")");
                DestroyTextures(result.OwnedTextures);
                return false;
            }

            BveXModel model = BveXModelParser.Parse(modelText);
            if (model == null || !model.IsValid)
            {
                if (model != null && model.Diagnostics != null)
                    diagnostics.AddRange(model.Diagnostics);
                diagnostics.Add((carIndex + 1) +
                    "両目のテキスト .x モデルを解析できません: " + modelPath);
                DestroyTextures(result.OwnedTextures);
                return false;
            }
            loadedModels[carIndex] = model;

            for (int meshIndex = 0; meshIndex < model.Meshes.Count; meshIndex++)
            {
                BveXMesh mesh = model.Meshes[meshIndex];
                if (mesh.Materials == null) continue;
                for (int materialIndex = 0;
                    materialIndex < mesh.Materials.Count; materialIndex++)
                {
                    BveXMaterial material = mesh.Materials[materialIndex];
                    if (material == null ||
                        string.IsNullOrWhiteSpace(material.TextureFilename))
                        continue;

                    BveAssetReferenceResult resolved = BveAssetReferenceResolver.Resolve(
                        modelPath, material.TextureFilename, available);
                    if (!resolved.Exists)
                    {
                        diagnostics.Add("車両" + (carIndex + 1) + "両目の材質 '" +
                            (material.Name ?? materialIndex.ToString()) +
                            "' の画像が見つかりません: " + material.TextureFilename);
                        continue;
                    }

                    string extension = System.IO.Path.GetExtension(resolved.ResolvedPath);
                    if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
                    {
                        diagnostics.Add("未対応の車両テクスチャ形式です（PNG/JPEGのみ）: " +
                            resolved.ResolvedPath);
                        continue;
                    }

                    Texture2D texture;
                    if (!textureCache.TryGetValue(resolved.ResolvedPath, out texture))
                    {
                        byte[] textureBytes;
                        try
                        {
                            textureBytes = scenarioTree.ReadAllBytes(resolved.ResolvedPath);
                        }
                        catch (Exception ex)
                        {
                            diagnostics.Add("車両テクスチャを読み込めません: " +
                                resolved.ResolvedPath + " (" + ex.Message + ")");
                            continue;
                        }

                        if (textureBytes == null || textureBytes.Length == 0 ||
                            textureBytes.Length > MaximumTextureBytes)
                        {
                            diagnostics.Add("車両テクスチャが空、または32MBを超えています: " +
                                resolved.ResolvedPath);
                            continue;
                        }

                        string textureDiagnostic;
                        if (!BveXUnityTextureLoader.TryLoad(
                            resolved.ResolvedPath, textureBytes,
                            out texture, out textureDiagnostic))
                        {
                            diagnostics.Add(textureDiagnostic);
                            continue;
                        }
                        textureCache.Add(resolved.ResolvedPath, texture);
                        result.OwnedTextures.Add(texture);
                    }
                    result.Textures[material] = texture;
                }
            }
        }

        result.Models = loadedModels;
        result.Diagnostics.AddRange(diagnostics);
        result.IsValid = true;
        assets = result;
        return true;
    }

    public static void DestroyTextures(IList<Texture2D> textures)
    {
        if (textures == null) return;
        for (int i = 0; i < textures.Count; i++)
            if (textures[i] != null)
                UnityEngine.Object.Destroy(textures[i]);
        textures.Clear();
    }
}
