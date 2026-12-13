using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Parsed per-car text/binary .x models plus their resolved Unity textures.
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
/// Loads text/binary vehicle .x files and referenced PNG/JPEG/BMP/TGA/DDS textures
/// from the selected Scenarios tree. Decoded alpha metadata is retained per
/// shared texture so opaque images are not needlessly rendered as transparent.
/// All references are constrained to that tree.
/// </summary>
public static class BveVehicleConsistModelAssetLoader
{
    private const int MaximumModelBytes = 64 * 1024 * 1024;
    private const int MaximumTextureBytes = 32 * 1024 * 1024;
    private const int MaximumCars = 200;

    /// <summary>
    /// Builds one case-insensitive Scenarios path index that can be shared by
    /// the player consist, opposing consists, Structure and FreeObj loaders.
    /// Build this once per scenario session rather than recursively enumerating
    /// the Android document tree for every train.
    /// </summary>
    public static HashSet<string> BuildAssetPathIndex(
        IBveScenarioTree scenarioTree, IList<string> diagnostics)
    {
        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scenarioTree == null)
        {
            if (diagnostics != null)
                diagnostics.Add("Scenarios フォルダーが接続されていません。");
            return available;
        }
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
            if (diagnostics != null)
                diagnostics.Add("Scenarios 内のファイル一覧を取得できません: " + ex.Message);
        }
        return available;
    }

    public static bool TryLoad(
        IBveScenarioTree scenarioTree,
        string[] scenarioRelativeModelPaths,
        out BveVehicleConsistModelAssetSet assets,
        out List<string> diagnostics)
    {
        diagnostics = new List<string>();
        // Selective SAF access can validate each declared model and its
        // referenced textures directly. Do not walk all Scenarios folders.
        if (scenarioTree is IBveScenarioSelectiveTree)
            return TryLoad(
                scenarioTree, scenarioRelativeModelPaths, null,
                out assets, out diagnostics);

        HashSet<string> available = BuildAssetPathIndex(scenarioTree, diagnostics);
        if (diagnostics.Count > 0 && available.Count == 0)
        {
            assets = null;
            return false;
        }
        return TryLoad(
            scenarioTree, scenarioRelativeModelPaths, available,
            out assets, out diagnostics);
    }

    /// <summary>
    /// Loads a consist using a caller-owned scenario path index. This overload
    /// is intended for multiple trains in one route, so every opposing train
    /// can resolve its own car models without rescanning the whole SAF tree.
    /// </summary>
    public static bool TryLoad(
        IBveScenarioTree scenarioTree,
        string[] scenarioRelativeModelPaths,
        ISet<string> indexedPaths,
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

        IBveScenarioSelectiveTree selectiveTree =
            scenarioTree as IBveScenarioSelectiveTree;
        bool resolveAssetsLazily = indexedPaths == null && selectiveTree != null;
        if (indexedPaths == null && !resolveAssetsLazily)
        {
            diagnostics.Add("共有 Scenarios 素材インデックスがありません。");
            return false;
        }

        // Reuse a shared index when available. The Android selective-tree
        // path deliberately leaves it null and resolves only referenced files.
        HashSet<string> available = null;
        if (!resolveAssetsLazily)
        {
            available = indexedPaths as HashSet<string>;
            if (available == null ||
                !available.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
                available = new HashSet<string>(
                    indexedPaths, StringComparer.OrdinalIgnoreCase);
        }

        var result = new BveVehicleConsistModelAssetSet();
        var textureCache = new Dictionary<string, Texture2D>(
            StringComparer.OrdinalIgnoreCase);
        var textureTransparencyCache = new Dictionary<string, bool>(
            StringComparer.OrdinalIgnoreCase);
        var parsedModelCache = new Dictionary<string, BveXModel>(
            StringComparer.OrdinalIgnoreCase);
        var loadedModels = new BveXModel[scenarioRelativeModelPaths.Length];

        for (int carIndex = 0; carIndex < scenarioRelativeModelPaths.Length; carIndex++)
        {
            string modelPath;
            bool validModelPath = BveScenarioReferenceResolver.TryNormalizeTreePath(
                scenarioRelativeModelPaths[carIndex], out modelPath);
            bool modelExists = false;
            if (validModelPath)
            {
                if (resolveAssetsLazily)
                {
                    try { modelExists = selectiveTree.FileExists(modelPath); }
                    catch (Exception ex)
                    {
                        diagnostics.Add((carIndex + 1) +
                            "両目のモデル参照を確認できません: " +
                            modelPath + " (" + ex.Message + ")");
                    }
                }
                else
                    modelExists = available.Contains(modelPath);
            }
            if (!validModelPath || !modelExists)
            {
                diagnostics.Add((carIndex + 1) +
                    "両目のモデルパスが不正、またはScenarios内にありません: " +
                    scenarioRelativeModelPaths[carIndex]);
                DestroyTextures(result.OwnedTextures);
                return false;
            }

            BveXModel model;
            if (!parsedModelCache.TryGetValue(modelPath, out model))
            {
                // Resolve the cache before touching the SAF tree: repeated cars
                // that share one .x file must not reread the same document bytes.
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

                model = BveXModelParser.Parse(modelBytes);
                if (model == null || !model.IsValid)
                {
                    if (model != null && model.Diagnostics != null)
                        diagnostics.AddRange(model.Diagnostics);
                    diagnostics.Add((carIndex + 1) +
                        "両目のDirectX .x モデルを解析できません: " + modelPath);
                    DestroyTextures(result.OwnedTextures);
                    return false;
                }
                parsedModelCache.Add(modelPath, model);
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

                    BveAssetReferenceResult resolved = resolveAssetsLazily
                        ? BveAssetReferenceResolver.Resolve(
                            modelPath, material.TextureFilename, selectiveTree)
                        : BveAssetReferenceResolver.Resolve(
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
                        !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(extension, ".dds", StringComparison.OrdinalIgnoreCase))
                    {
                        diagnostics.Add("未対応の車両テクスチャ形式です（PNG/JPEG/BMP/TGA/DDS）: " +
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
                        bool decodedTransparency;
                        if (!BveXUnityTextureLoader.TryLoad(
                            resolved.ResolvedPath, textureBytes,
                            out texture, out decodedTransparency, out textureDiagnostic))
                        {
                            diagnostics.Add(textureDiagnostic);
                            continue;
                        }
                        material.TextureHasTransparency =
                            material.TextureHasTransparency || decodedTransparency;
                        textureCache.Add(resolved.ResolvedPath, texture);
                        textureTransparencyCache.Add(
                            resolved.ResolvedPath, decodedTransparency);
                        result.OwnedTextures.Add(texture);
                    }
                    else
                    {
                        // Multiple model materials can share one decoded image.
                        // Reuse the decoder's exact alpha result instead of
                        // treating every PNG/TGA/DDS file as transparent merely
                        // because its format is capable of carrying alpha.
                        bool cachedTransparency;
                        if (textureTransparencyCache.TryGetValue(
                            resolved.ResolvedPath, out cachedTransparency))
                            material.TextureHasTransparency =
                                material.TextureHasTransparency || cachedTransparency;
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
