using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Resolves Structure.Load declarations against the selected Scenarios tree,
/// parses supported text and uncompressed binary .x meshes, creates Unity model
/// objects and applies supported PNG/JPEG/BMP/TGA/DXT1-DXT3-DXT5 DDS textures.
/// Route placement is a separate stage. Full DirectX template, skinning,
/// animation and material parity are not implemented by this loader.
/// </summary>
public sealed class BveStructureModelLoadResult
{
    public GameObject Root;
    public readonly Dictionary<int, List<GameObject>> Models =
        new Dictionary<int, List<GameObject>>();
    // Unplaced source meshes are retained for Signal.Put, whose model
    // references are independent of ordinary Structure.Put scenery.
    public readonly Dictionary<int, List<GameObject>> Templates =
        new Dictionary<int, List<GameObject>>();
    public readonly Dictionary<string, int> StructureKeyToIndex =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();
    public readonly List<Texture2D> Textures = new List<Texture2D>();
    public readonly List<Mesh> Meshes = new List<Mesh>();
    public readonly List<Material> Materials = new List<Material>();
    // Counts distinguish successfully imported source models from actual
    // route placements; a valid template set alone does not mean scenery appeared.
    public int TotalPlacementCommandCount;
    public int CreatedMeshInstanceCount;
    public bool IsValid;

    /// <summary>
    /// True only when at least one placement actually produced a mesh.
    /// IsValid alone can be true from unplaced templates (kept for
    /// Signal.Put / Background.Change) even when every scenery placement
    /// failed, which is exactly the "empty world" failure mode.
    /// </summary>
    public bool HasPlacedScenery
    {
        get { return CreatedMeshInstanceCount > 0; }
    }
}

public static class BveStructureModelLoader
{
    // Keep malformed or unusually large scenery assets from causing an
    // unbounded allocation on Android while decoding a route.
    private const int MaxModelFileBytes = 64 * 1024 * 1024;
    private const int MaxTextureFileBytes = 32 * 1024 * 1024;
    private const int MaxStructureListFileBytes = 16 * 1024 * 1024;
    private const int AsyncParseThresholdBytes = 256 * 1024;

    /// <summary>
    /// Builds the scenario asset index in bounded batches so large SAF trees
    /// do not monopolize the Unity main thread during the first scenery stage.
    /// The total is unknown for streaming providers; progress reports the
    /// number of paths visited and uses zero as the indeterminate total.
    /// </summary>
    public static System.Collections.IEnumerator BuildAssetPathIndexIncrementally(
        IBveScenarioTree scenarioTree,
        int batchSize,
        Action<int, int> progress,
        Action<HashSet<string>, List<string>> completed)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var diagnostics = new List<string>();
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (batchSize < 1) batchSize = 256;
        if (scenarioTree == null)
        {
            diagnostics.Add("Scenarios フォルダーが接続されていません。");
            completed(paths, diagnostics);
            yield break;
        }

        System.Collections.Generic.IEnumerator<string> enumerator = null;
        int visited = 0;
        try
        {
            try
            {
                enumerator = scenarioTree.EnumerateFilesRecursively().GetEnumerator();
            }
            catch (Exception ex)
            {
                diagnostics.Add("Scenarios の素材一覧を開始できません: " + ex.Message);
            }

            if (enumerator != null)
            {
                while (true)
                {
                    bool moved = false;
                    Exception enumerationError = null;
                    try { moved = enumerator.MoveNext(); }
                    catch (Exception ex) { enumerationError = ex; }
                    if (enumerationError != null)
                    {
                        diagnostics.Add("Scenarios の素材一覧を取得できません: " +
                            enumerationError.Message);
                        break;
                    }
                    if (!moved) break;

                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                        enumerator.Current, out normalized))
                        paths.Add(normalized);
                    visited++;
                    if (visited % batchSize == 0)
                    {
                        progress(visited, 0);
                        yield return null;
                    }
                }
            }
        }
        finally
        {
            if (enumerator != null) enumerator.Dispose();
        }
        progress(visited, visited);
        completed(paths, diagnostics);
    }

    /// <summary>
    /// Uses decoded metadata whenever possible. For old/external BMP texture
    /// caches, inspect the bounded source header rather than treating every
    /// BMP as transparent merely because of its extension.
    /// </summary>
    private static bool MayContainTextureTransparency(
        string texturePath, IBveScenarioTree scenarioTree)
    {
        string extension = System.IO.Path.GetExtension(texturePath ?? string.Empty);
        if (!String.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase))
            return BveXUnityTextureLoader.MayContainTransparency(texturePath);
        if (scenarioTree == null) return false;

        try
        {
            IBveScenarioFileSizeProvider sizeProvider =
                scenarioTree as IBveScenarioFileSizeProvider;
            long size;
            if (sizeProvider != null &&
                sizeProvider.TryGetFileSize(texturePath, out size) &&
                (size <= 0 || size > MaxTextureFileBytes))
                return false;

            byte[] bytes = scenarioTree.ReadAllBytes(texturePath);
            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaxTextureFileBytes)
                return false;
            return BveXUnityTextureLoader.MayContainTransparency(
                texturePath, bytes);
        }
        catch
        {
            // Missing/unreadable metadata must not force an otherwise opaque
            // texture into the transparent render queue.
            return false;
        }
    }

    // Successful lazy (SAF) resolutions are cached per scenario tree. The
    // same texture reference is otherwise resolved several times per model
    // (preload collection, transparency pass, material construction), and
    // each SAF FileExists call crosses JNI and rebuilds Java objects even
    // when the directory listing itself is cached. Misses are not cached so
    // a file that appears later can still be found.
    private static IBveScenarioTree resolutionCacheTree;
    private static readonly Dictionary<string, BveAssetReferenceResult>
        resolutionCache =
            new Dictionary<string, BveAssetReferenceResult>(
                StringComparer.OrdinalIgnoreCase);

    private static BveAssetReferenceResult ResolveAssetReference(
        string sourcePath,
        string assetPath,
        ISet<string> availablePaths,
        IBveScenarioTree scenarioTree,
        bool resolveAssetsLazily)
    {
        if (resolveAssetsLazily)
        {
            IBveScenarioSelectiveTree selectiveTree =
                scenarioTree as IBveScenarioSelectiveTree;
            if (!object.ReferenceEquals(resolutionCacheTree, scenarioTree))
            {
                resolutionCacheTree = scenarioTree;
                resolutionCache.Clear();
            }
            string cacheKey = (sourcePath ?? string.Empty) + "\n" +
                (assetPath ?? string.Empty);
            BveAssetReferenceResult cached;
            if (resolutionCache.TryGetValue(cacheKey, out cached))
                return cached;
            BveAssetReferenceResult resolved =
                BveAssetReferenceResolver.Resolve(
                    sourcePath, assetPath, selectiveTree);
            if (resolved != null && resolved.Exists)
                resolutionCache[cacheKey] = resolved;
            return resolved;
        }
        return BveAssetReferenceResolver.Resolve(
            sourcePath, assetPath, availablePaths);
    }

    /// <summary>
    /// Expands Structure List references into concrete declarations without
    /// loading any model. Streaming scenery uses this to know every
    /// declaration/key up front while importing models only for the distance
    /// chunks that are actually near the train.
    /// </summary>
    public static BveStructureLoadCatalog ExpandCatalog(
        BveStructureLoadCatalog sourceCatalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        List<string> diagnostics)
    {
        if (diagnostics == null) diagnostics = new List<string>();
        var expanded = new BveStructureLoadCatalog();
        if (sourceCatalog == null || scenarioTree == null)
        {
            diagnostics.Add(sourceCatalog == null
                ? "Structure.Load カタログがありません。"
                : "Scenarios フォルダーが接続されていません。");
            return expanded;
        }

        bool resolveAssetsLazily =
            indexedPaths == null && scenarioTree is IBveScenarioSelectiveTree;
        HashSet<string> availablePaths;
        HashSet<string> indexedHashSet = indexedPaths as HashSet<string>;
        if (indexedHashSet != null &&
            indexedHashSet.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
            availablePaths = indexedHashSet;
        else if (indexedPaths != null)
            availablePaths = new HashSet<string>(
                indexedPaths, StringComparer.OrdinalIgnoreCase);
        else if (resolveAssetsLazily)
            availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        else
            availablePaths = BuildAssetPathIndex(scenarioTree, diagnostics);

        foreach (KeyValuePair<int, BveStructureLoadDeclaration> pair
            in sourceCatalog.Declarations)
        {
            BveStructureLoadDeclaration item = pair.Value;
            expanded.Declarations[pair.Key] = item == null ? null :
                new BveStructureLoadDeclaration
                {
                    Index = item.Index, ModelPath = item.ModelPath,
                    SourcePath = item.SourcePath, LineNumber = item.LineNumber,
                    TrackPosition = item.TrackPosition
                };
        }
        foreach (KeyValuePair<string, int> pair in sourceCatalog.KeyToIndex)
            expanded.KeyToIndex[pair.Key] = pair.Value;
        diagnostics.AddRange(sourceCatalog.Diagnostics);

        if (sourceCatalog.StructureLists != null)
        {
            for (int listIndex = 0;
                listIndex < sourceCatalog.StructureLists.Count; listIndex++)
            {
                BveStructureListReference listReference =
                    sourceCatalog.StructureLists[listIndex];
                if (listReference == null) continue;
                BveAssetReferenceResult listAsset = ResolveAssetReference(
                    listReference.SourcePath, listReference.ListPath,
                    availablePaths, scenarioTree, resolveAssetsLazily);
                if (listAsset == null || !listAsset.Exists)
                {
                    diagnostics.Add("Structure List を見つけられません: " +
                        listReference.ListPath);
                    continue;
                }
                try
                {
                    IBveScenarioFileSizeProvider sizeProvider =
                        scenarioTree as IBveScenarioFileSizeProvider;
                    long size;
                    if (sizeProvider != null &&
                        sizeProvider.TryGetFileSize(
                            listAsset.ResolvedPath, out size) &&
                        (size <= 0 || size > MaxStructureListFileBytes))
                    {
                        diagnostics.Add(
                            "Structure List のサイズが対応範囲外です（1 byte～16 MB）: " +
                            listAsset.ResolvedPath);
                        continue;
                    }
                    byte[] bytes =
                        scenarioTree.ReadAllBytes(listAsset.ResolvedPath);
                    if (bytes == null || bytes.Length == 0 ||
                        bytes.Length > MaxStructureListFileBytes)
                    {
                        diagnostics.Add(
                            "Structure List のサイズが対応範囲外です（1 byte～16 MB）: " +
                            listAsset.ResolvedPath);
                        continue;
                    }
                    string text =
                        BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
                    BveStructureListDocument document =
                        BveStructureListParser.Parse(
                            listAsset.ResolvedPath, text);
                    diagnostics.AddRange(document.Diagnostics);
                    foreach (KeyValuePair<string, BveStructureListEntry> entryPair
                        in document.Entries)
                    {
                        BveStructureListEntry entry = entryPair.Value;
                        if (entry == null) continue;
                        if (expanded.KeyToIndex.ContainsKey(entry.Key))
                        {
                            diagnostics.Add(
                                "Structure List の key が複数のリストで重複しています: " +
                                entry.Key);
                            continue;
                        }
                        int index = entry.Index;
                        while (expanded.Declarations.ContainsKey(index))
                            index++;
                        expanded.KeyToIndex.Add(entry.Key, index);
                        expanded.Declarations[index] =
                            new BveStructureLoadDeclaration
                            {
                                Index = index, ModelPath = entry.ModelPath,
                                SourcePath = listAsset.ResolvedPath,
                                LineNumber = entry.LineNumber
                            };
                    }
                }
                catch (Exception ex)
                {
                    diagnostics.Add("Structure List の読み込みに失敗しました: " +
                        listAsset.ResolvedPath + " (" + ex.Message + ")");
                }
            }
        }
        return expanded;
    }

    public static HashSet<string> BuildAssetPathIndex(
        IBveScenarioTree scenarioTree, IList<string> diagnostics)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scenarioTree == null)
        {
            if (diagnostics != null) diagnostics.Add("Scenarios フォルダーが接続されていません。");
            return paths;
        }
        try
        {
            foreach (string path in scenarioTree.EnumerateFilesRecursively())
            {
                string normalized;
                if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                    paths.Add(normalized);
            }
        }
        catch (Exception ex)
        {
            if (diagnostics != null)
                diagnostics.Add("Scenarios の素材一覧を取得できません: " + ex.Message);
        }
        return paths;
    }

    public static BveStructureModelLoadResult Load(
        BveFreeObjCatalog catalog,
        IBveScenarioTree scenarioTree)
    {
        return Load(catalog, scenarioTree, null);
    }

    public static BveStructureModelLoadResult Load(
        BveFreeObjCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths)
    {
        if (catalog == null)
        {
            var missing = new BveStructureModelLoadResult();
            missing.Diagnostics.Add("FreeObj カタログがありません。");
            return missing;
        }
        var converted = new BveStructureLoadCatalog();
        foreach (KeyValuePair<int, BveFreeObjDeclaration> pair in catalog.Declarations)
        {
            BveFreeObjDeclaration item = pair.Value;
            if (item == null) continue;
            converted.Declarations[pair.Key] = new BveStructureLoadDeclaration
            {
                Index = item.Index, ModelPath = item.ModelPath,
                SourcePath = item.SourcePath, LineNumber = item.LineNumber
            };
        }
        BveStructureModelLoadResult result = Load(converted, scenarioTree, indexedPaths);
        if (result != null) result.Diagnostics.InsertRange(0, catalog.Diagnostics);
        return result;
    }

    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree)
    {
        return Load(catalog, scenarioTree, null);
    }

    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths)
    {
        return Load(catalog, scenarioTree, indexedPaths, null);
    }

    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        IDictionary<string, BveXModel> parsedModelCache)
    {
        return Load(catalog, scenarioTree, indexedPaths, parsedModelCache, -1);
    }

    /// <summary>
    /// Imports either every mesh or one selected mesh from each model. The
    /// selected-mesh mode lets the frame-based caller spread Unity mesh and
    /// material creation over several frames without reparsing the .x file.
    /// </summary>
    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        IDictionary<string, BveXModel> parsedModelCache,
        int onlyMeshIndex)
    {
        return Load(catalog, scenarioTree, indexedPaths, parsedModelCache,
            onlyMeshIndex, null);
    }

    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        IDictionary<string, BveXModel> parsedModelCache,
        int onlyMeshIndex,
        IDictionary<string, Texture2D> textureCache)
    {
        return Load(catalog, scenarioTree, indexedPaths, parsedModelCache,
            onlyMeshIndex, -1, -1, textureCache);
    }

    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        IDictionary<string, BveXModel> parsedModelCache,
        int onlyMeshIndex,
        int chunkFirstFace,
        int chunkEndFace,
        IDictionary<string, Texture2D> textureCache)
    {
        return Load(catalog, scenarioTree, indexedPaths, parsedModelCache,
            onlyMeshIndex, chunkFirstFace, chunkEndFace, textureCache, false);
    }

    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        IDictionary<string, BveXModel> parsedModelCache,
        int onlyMeshIndex,
        int chunkFirstFace,
        int chunkEndFace,
        IDictionary<string, Texture2D> textureCache,
        bool texturesPreloaded)
    {
        var result = new BveStructureModelLoadResult();
        if (catalog == null)
        {
            result.Diagnostics.Add("Structure.Load カタログがありません。");
            return result;
        }
        if (scenarioTree == null)
        {
            result.Diagnostics.Add("Scenarios フォルダーが接続されていません。");
            return result;
        }

        // Structure List expansion is a load-time operation. Work on a private
        // snapshot so repeated loads do not append generated declarations to the
        // caller's catalog or shift indices on subsequent reloads.
        var sourceCatalog = catalog;
        catalog = new BveStructureLoadCatalog();
        foreach (KeyValuePair<int, BveStructureLoadDeclaration> pair
            in sourceCatalog.Declarations)
        {
            BveStructureLoadDeclaration declaration = pair.Value;
            catalog.Declarations[pair.Key] = declaration == null ? null :
                new BveStructureLoadDeclaration
                {
                    Index = declaration.Index,
                    ModelPath = declaration.ModelPath,
                    SourcePath = declaration.SourcePath,
                    LineNumber = declaration.LineNumber,
                    TrackPosition = declaration.TrackPosition
                };
        }
        foreach (BveStructureListReference reference in sourceCatalog.StructureLists)
        {
            if (reference == null) continue;
            catalog.StructureLists.Add(new BveStructureListReference
            {
                ListPath = reference.ListPath,
                SourcePath = reference.SourcePath,
                LineNumber = reference.LineNumber
            });
        }
        foreach (KeyValuePair<string, int> pair in sourceCatalog.KeyToIndex)
            catalog.KeyToIndex[pair.Key] = pair.Value;
        catalog.Diagnostics.AddRange(sourceCatalog.Diagnostics);

        // A selective SAF tree can resolve only the assets actually
        // referenced by this route. Avoid a full recursive Scenarios scan on
        // Android; non-selective adapters retain the shared-index fallback.
        bool resolveAssetsLazily =
            indexedPaths == null && scenarioTree is IBveScenarioSelectiveTree;
        HashSet<string> availablePaths;
        HashSet<string> indexedHashSet = indexedPaths as HashSet<string>;
        if (indexedHashSet != null &&
            indexedHashSet.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
        {
            // The runtime shares one immutable-for-the-duration-of-load index
            // between Structure and FreeObj. Reuse it instead of allocating a
            // second HashSet containing every path in a large Scenarios tree.
            availablePaths = indexedHashSet;
        }
        else if (indexedPaths != null)
        {
            // Preserve the case-insensitive lookup contract for arbitrary ISet
            // implementations supplied by external callers.
            availablePaths = new HashSet<string>(
                indexedPaths, StringComparer.OrdinalIgnoreCase);
        }
        else if (resolveAssetsLazily)
        {
            availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            availablePaths = BuildAssetPathIndex(scenarioTree, result.Diagnostics);
        }
        if (availablePaths.Count == 0 && !resolveAssetsLazily &&
            result.Diagnostics.Count > 0 &&
            result.Diagnostics[result.Diagnostics.Count - 1].StartsWith(
                "Scenarios の素材一覧を取得できません", StringComparison.Ordinal))
            return result;

        IDictionary<string, Texture2D> loadedTextures = textureCache ??
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        // Several Structure IDs may intentionally point at the same .x file.
        // Keep the parsed CPU-side model so those declarations do not repeat
        // file I/O and tokenization; each ID still receives its own Unity objects.
        IDictionary<string, BveXModel> parsedModels = parsedModelCache ??
            new Dictionary<string, BveXModel>(StringComparer.OrdinalIgnoreCase);
        // Reuse the Unity-side source objects when multiple Structure IDs point
        // to the same resolved model. Clones share Mesh and Material references,
        // while each ID still gets independent transforms for route placement.
        var importedModelTemplates =
            new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
        var ownedMeshes = new HashSet<Mesh>();
        var ownedMaterials = new HashSet<Material>();
        // Textures decoded during this import have exact alpha metadata. An
        // externally supplied cache may not, so keep its provenance separate.
        var loadedTextureTransparency =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // BVE 5.8 Structure.Load(filePath) references a separate
        // BveTs Structure List 2.00 file. Expand its named entries into the
        // integer IDs used by the existing model/placement renderer.
        if (catalog.StructureLists != null)
        {
            for (int listIndex = 0; listIndex < catalog.StructureLists.Count; listIndex++)
            {
                BveStructureListReference listReference = catalog.StructureLists[listIndex];
                if (listReference == null) continue;
                BveAssetReferenceResult listAsset = ResolveAssetReference(
                    listReference.SourcePath, listReference.ListPath,
                    availablePaths, scenarioTree, resolveAssetsLazily);
                if (listAsset == null || !listAsset.Exists)
                {
                    result.Diagnostics.Add("Structure List を見つけられません: " +
                        listReference.ListPath);
                    continue;
                }

                try
                {
                    IBveScenarioFileSizeProvider listSizeProvider =
                        scenarioTree as IBveScenarioFileSizeProvider;
                    long listSize;
                    if (listSizeProvider != null &&
                        listSizeProvider.TryGetFileSize(listAsset.ResolvedPath, out listSize) &&
                        (listSize <= 0 || listSize > MaxStructureListFileBytes))
                    {
                        result.Diagnostics.Add("Structure List のサイズが対応範囲外です（1 byte～16 MB）: " +
                            listAsset.ResolvedPath);
                        continue;
                    }

                    byte[] listBytes = scenarioTree.ReadAllBytes(listAsset.ResolvedPath);
                    if (listBytes == null || listBytes.Length == 0 ||
                        listBytes.Length > MaxStructureListFileBytes)
                    {
                        result.Diagnostics.Add("Structure List のサイズが対応範囲外です（1 byte～16 MB）: " +
                            listAsset.ResolvedPath);
                        continue;
                    }
                    string listText = BveTextEncodingDecoder.DecodeAuto(listBytes, "windows-31j");
                    BveStructureListDocument listDocument =
                        BveStructureListParser.Parse(listAsset.ResolvedPath, listText);
                    result.Diagnostics.AddRange(listDocument.Diagnostics);
                    foreach (KeyValuePair<string, BveStructureListEntry> entryPair
                        in listDocument.Entries)
                    {
                        BveStructureListEntry entry = entryPair.Value;
                        if (entry == null) continue;
                        if (catalog.KeyToIndex.ContainsKey(entry.Key))
                        {
                            result.Diagnostics.Add("Structure List の key が複数のリストで重複しています: " +
                                entry.Key);
                            continue;
                        }
                        int index = entry.Index;
                        while (catalog.Declarations.ContainsKey(index))
                            index++;
                        catalog.KeyToIndex.Add(entry.Key, index);
                        catalog.Declarations[index] = new BveStructureLoadDeclaration
                        {
                            Index = index,
                            ModelPath = entry.ModelPath,
                            SourcePath = listAsset.ResolvedPath,
                            LineNumber = entry.LineNumber
                        };
                    }
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add("Structure List の読み込みに失敗しました: " +
                        listAsset.ResolvedPath + " (" + ex.Message + ")");
                }
            }
        }

        foreach (KeyValuePair<string, int> keyPair in catalog.KeyToIndex)
            result.StructureKeyToIndex[keyPair.Key] = keyPair.Value;

        GameObject root = null;
        try
        {
            root = new GameObject("BVE Structure Models");
            foreach (KeyValuePair<int, BveStructureLoadDeclaration> pair in catalog.Declarations)
            {
                BveStructureLoadDeclaration declaration = pair.Value;
                if (declaration == null)
                {
                    result.Diagnostics.Add("Structure.Load " + pair.Key + " の定義が null です。");
                    continue;
                }

                BveAssetReferenceResult reference = ResolveAssetReference(
                    declaration.SourcePath, declaration.ModelPath,
                    availablePaths, scenarioTree, resolveAssetsLazily);
                if (reference == null || !reference.Exists)
                {
                    result.Diagnostics.Add("Structure.Load(" + pair.Key +
                        ") のモデルを見つけられません: " + declaration.ModelPath +
                        (reference == null ? string.Empty : " " + reference.Diagnostic));
                    continue;
                }

                List<GameObject> cachedTemplates;
                if (importedModelTemplates.TryGetValue(
                    reference.ResolvedPath, out cachedTemplates))
                {
                    var reusedInstances = new List<GameObject>();
                    for (int templateIndex = 0;
                        templateIndex < cachedTemplates.Count;
                        templateIndex++)
                    {
                        GameObject template = cachedTemplates[templateIndex];
                        if (template == null) continue;
                        GameObject clone = UnityEngine.Object.Instantiate(template);
                        clone.transform.SetParent(root.transform, false);
                        clone.name = "Structure " + pair.Key + " " + template.name;
                        reusedInstances.Add(clone);
                    }
                    if (reusedInstances.Count > 0)
                        result.Models[pair.Key] = reusedInstances;
                    else
                        result.Diagnostics.Add("Structure.Load(" + pair.Key +
                            ") の共有モデルが有効ではありません: " +
                            reference.ResolvedPath);
                    continue;
                }

                try
                {
                    BveXModel parsed;
                    if (!parsedModels.TryGetValue(reference.ResolvedPath, out parsed))
                    {
                        IBveScenarioFileSizeProvider modelSizeProvider =
                            scenarioTree as IBveScenarioFileSizeProvider;
                        long modelSize;
                        if (modelSizeProvider != null &&
                            modelSizeProvider.TryGetFileSize(reference.ResolvedPath, out modelSize) &&
                            (modelSize <= 0 || modelSize > MaxModelFileBytes))
                            throw new InvalidOperationException(
                                "モデルファイルのサイズが対応範囲外です（1 byte～64 MB）。");
                        byte[] bytes = scenarioTree.ReadAllBytes(reference.ResolvedPath);
                        if (bytes == null)
                            throw new InvalidOperationException("モデルファイルの読み込み結果が null です。");
                        if (bytes.Length == 0 || bytes.Length > MaxModelFileBytes)
                            throw new InvalidOperationException(
                                "モデルファイルのサイズが対応範囲外です（1 byte～64 MB）。");

                        // The byte parser detects text and uncompressed binary .x
                        // headers before decoding. Cache only valid parsed models:
                        // invalid files retain the existing per-declaration diagnostic.
                        parsed = BveXModelParser.Parse(bytes);
                        if (parsed == null || !parsed.IsValid)
                        {
                            if (parsed != null)
                                result.Diagnostics.AddRange(parsed.Diagnostics);
                            else
                                result.Diagnostics.Add("Xモデルの解析結果がありません。");
                            continue;
                        }
                        parsedModels.Add(reference.ResolvedPath, parsed);
                    }

                    // A pre-parsed model may have been produced by the
                    // incremental worker. Preserve parser diagnostics for that
                    // cached failure just as the synchronous path does.
                    if (parsed == null || !parsed.IsValid)
                    {
                        if (parsed != null)
                            result.Diagnostics.AddRange(parsed.Diagnostics);
                        else
                            result.Diagnostics.Add("Xモデルの解析結果がありません。");
                        continue;
                    }

                    // Keep the entire source .x model under one root. Frame
                    // nodes preserve the source hierarchy while each mesh's
                    // accumulated FrameTransformMatrix remains baked into its
                    // vertices by the parser.
                    // Models without a Frame tree retain the established
                    // one-GameObject-per-Mesh contract. When Frames exist,
                    // assemble all meshes beneath a shared model root so a
                    // Structure.Put transform moves the complete model.
                    bool preserveFrameHierarchy =
                        parsed.Frames != null && parsed.Frames.Count > 0;
                    bool hasSkinnedMeshes = false;
                    for (int skinMeshIndex = 0;
                        skinMeshIndex < parsed.Meshes.Count;
                        skinMeshIndex++)
                    {
                        BveXMesh candidate = parsed.Meshes[skinMeshIndex];
                        if ((onlyMeshIndex < 0 || onlyMeshIndex == skinMeshIndex) &&
                            candidate != null && candidate.SkinWeights != null &&
                            candidate.SkinWeights.Count > 0)
                        {
                            hasSkinnedMeshes = true;
                            break;
                        }
                    }
                    GameObject modelRoot = null;
                    var frameObjects = new Dictionary<string, GameObject>(
                        StringComparer.OrdinalIgnoreCase);
                    var boneFrameTransforms =
                        new Dictionary<string, Transform>(
                            StringComparer.OrdinalIgnoreCase);
                    bool frameHierarchyValid = true;
                    var instances = new List<GameObject>();
                    if (preserveFrameHierarchy)
                    {
                        modelRoot = new GameObject(
                            "Structure " + pair.Key + " Model");
                        modelRoot.transform.SetParent(root.transform, false);
                        for (int frameIndex = 0;
                            frameIndex < parsed.Frames.Count; frameIndex++)
                        {
                            BveXFrame frame = parsed.Frames[frameIndex];
                            if (frame == null || string.IsNullOrEmpty(frame.Name))
                            {
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") に名前のないFrameがあります。");
                                continue;
                            }
                            string framePath = string.IsNullOrEmpty(frame.ParentName)
                                ? frame.Name : frame.ParentName + "/" + frame.Name;
                            if (frameObjects.ContainsKey(framePath))
                            {
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") のFrameパスが重複しています: " + framePath);
                                frameHierarchyValid = false;
                                break;
                            }
                            GameObject frameParent = modelRoot;
                            if (!string.IsNullOrEmpty(frame.ParentName) &&
                                !frameObjects.TryGetValue(
                                    frame.ParentName, out frameParent))
                            {
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") の親Frameが見つかりません: " + frame.ParentName);
                                frameHierarchyValid = false;
                                break;
                            }
                            var frameObject = new GameObject(frame.Name);
                            frameObject.transform.SetParent(
                                frameParent.transform, false);
                            frameObjects.Add(framePath, frameObject);
                        }
                        if (!frameHierarchyValid)
                        {
                            UnityEngine.Object.Destroy(modelRoot);
                            continue;
                        }

                        if (hasSkinnedMeshes &&
                            !BveXUnitySkinningBuilder.TryCreateBoneHierarchy(
                                parsed, modelRoot.transform,
                                out boneFrameTransforms, out string boneDiagnostic))
                        {
                            result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                ") のボーン階層を生成できません: " + boneDiagnostic);
                            UnityEngine.Object.Destroy(modelRoot);
                            continue;
                        }
                    }

                    bool createdAnyMesh = false;
                    for (int meshIndex = 0; meshIndex < parsed.Meshes.Count; meshIndex++)
                    {
                        if (onlyMeshIndex >= 0 && meshIndex != onlyMeshIndex)
                            continue;
                        BveXMesh sourceMesh = parsed.Meshes[meshIndex];
                        BveXMesh meshToBuild = sourceMesh;
                        if (chunkFirstFace >= 0)
                        {
                            meshToBuild = CreateMeshFaceChunk(
                                sourceMesh, chunkFirstFace, chunkEndFace);
                            if (meshToBuild == null)
                            {
                                result.Diagnostics.Add("Mesh " + meshIndex +
                                    " の面範囲が不正です。");
                                continue;
                            }
                        }
                        string meshObjectName = "Structure " + pair.Key +
                            " Mesh " + meshIndex;
                        if (chunkFirstFace >= 0)
                            meshObjectName += " Faces " + chunkFirstFace + "-" + chunkEndFace;
                        BveXUnityModelResult model = BveXUnityModelFactory.Create(
                            meshToBuild, meshObjectName);
                        result.Diagnostics.AddRange(model.Diagnostics);
                        if (!model.IsValid || model.GameObject == null)
                            continue;

                        bool isSkinnedMesh = sourceMesh.SkinWeights != null &&
                            sourceMesh.SkinWeights.Count > 0;
                        if (isSkinnedMesh)
                        {
                            BoneWeight[] skinWeights;
                            Transform[] skinBones;
                            Matrix4x4[] bindPoses;
                            string skinDiagnostic = string.Empty;
                            if (!preserveFrameHierarchy ||
                                !BveXUnitySkinningBuilder.TryBuild(
                                    parsed, sourceMesh, boneFrameTransforms,
                                    modelRoot.transform, out skinWeights,
                                    out skinBones, out bindPoses,
                                    out skinDiagnostic))
                            {
                                if (!preserveFrameHierarchy)
                                    skinDiagnostic = "ボーンを持つFrame階層がありません。";
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") Mesh " + meshIndex +
                                    " のスキニングを生成できません: " + skinDiagnostic);
                                BveXUnityModelFactory.DestroyResult(model);
                                continue;
                            }

                            model.Mesh.boneWeights = skinWeights;
                            model.Mesh.bindposes = bindPoses;
                            MeshRenderer staticRenderer =
                                model.GameObject.GetComponent<MeshRenderer>();
                            if (staticRenderer != null) staticRenderer.enabled = false;
                            SkinnedMeshRenderer skinnedRenderer =
                                model.GameObject.AddComponent<SkinnedMeshRenderer>();
                            skinnedRenderer.sharedMesh = model.Mesh;
                            skinnedRenderer.sharedMaterials = model.Materials.ToArray();
                            skinnedRenderer.bones = skinBones;
                            skinnedRenderer.rootBone = modelRoot.transform;
                        }

                        if (model.Mesh != null && ownedMeshes.Add(model.Mesh))
                            result.Meshes.Add(model.Mesh);
                        for (int ownedMaterialIndex = 0;
                            ownedMaterialIndex < model.Materials.Count;
                            ownedMaterialIndex++)
                        {
                            Material ownedMaterial = model.Materials[ownedMaterialIndex];
                            if (ownedMaterial != null && ownedMaterials.Add(ownedMaterial))
                                result.Materials.Add(ownedMaterial);
                        }

                        for (int materialIndex = 0;
                            materialIndex < sourceMesh.Materials.Count &&
                            materialIndex < model.Materials.Count;
                            materialIndex++)
                        {
                            BveXMaterial sourceMaterial = sourceMesh.Materials[materialIndex];
                            if (sourceMaterial == null ||
                                string.IsNullOrWhiteSpace(sourceMaterial.TextureFilename))
                                continue;

                            BveAssetReferenceResult textureReference =
                                ResolveAssetReference(
                                    reference.ResolvedPath,
                                    sourceMaterial.TextureFilename,
                                    availablePaths, scenarioTree,
                                    resolveAssetsLazily);
                            if (textureReference == null || !textureReference.Exists)
                            {
                                if (!texturesPreloaded)
                                    result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                        ") のテクスチャを解決できません: " +
                                        sourceMaterial.TextureFilename);
                                continue;
                            }

                            if (texturesPreloaded)
                            {
                                Texture2D preloadedTexture;
                                if (loadedTextures.TryGetValue(
                                    textureReference.ResolvedPath, out preloadedTexture) &&
                                    preloadedTexture != null)
                                {
                                    BveXUnityMaterialBuilder.ApplyResolvedTexture(
                                        model.Materials[materialIndex], preloadedTexture);
                                    if (!sourceMaterial.TextureTransparencyKnown)
                                    {
                                        // Older/external preload caches retain pixels but
                                        // not alpha metadata. Use a conservative format hint
                                        // only when the actual decoder result is unavailable.
                                        sourceMaterial.TextureHasTransparency =
                                            MayContainTextureTransparency(
                                                textureReference.ResolvedPath, scenarioTree);
                                        sourceMaterial.TextureTransparencyKnown = true;
                                    }
                                    if (sourceMaterial.TextureHasTransparency)
                                    {
                                        BveXUnityMaterialBuilder.ConfigureTransparentMaterial(
                                            model.Materials[materialIndex], materialIndex,
                                            result.Diagnostics);
                                        // Re-bind after the shader swap.
                                        BveXUnityMaterialBuilder.ApplyResolvedTexture(
                                            model.Materials[materialIndex], preloadedTexture);
                                    }
                                    continue;
                                }
                                // Preload missed/failed: fall through to the
                                // normal decode below instead of leaving a
                                // white untextured material.
                            }

                            try
                            {
                                Texture2D texture;
                                if (!loadedTextures.TryGetValue(
                                    textureReference.ResolvedPath, out texture))
                                {
                                    IBveScenarioFileSizeProvider textureSizeProvider =
                                        scenarioTree as IBveScenarioFileSizeProvider;
                                    long textureSize;
                                    if (textureSizeProvider != null &&
                                        textureSizeProvider.TryGetFileSize(
                                            textureReference.ResolvedPath, out textureSize) &&
                                        (textureSize <= 0 || textureSize > MaxTextureFileBytes))
                                    {
                                        result.Diagnostics.Add(
                                            "テクスチャのサイズが対応範囲外です（1 byte～32 MB）: " +
                                            textureReference.ResolvedPath);
                                        continue;
                                    }
                                    byte[] textureBytes =
                                        scenarioTree.ReadAllBytes(textureReference.ResolvedPath);
                                    if (textureBytes == null || textureBytes.Length == 0 ||
                                        textureBytes.Length > MaxTextureFileBytes)
                                    {
                                        result.Diagnostics.Add(
                                            "テクスチャのサイズが対応範囲外です（1 byte～32 MB）: " +
                                            textureReference.ResolvedPath);
                                        continue;
                                    }
                                    string textureDiagnostic;
                                    bool decodedTransparency;
                                    if (!BveXUnityTextureLoader.TryLoad(
                                        textureReference.ResolvedPath,
                                        textureBytes,
                                        out texture,
                                        out decodedTransparency,
                                        out textureDiagnostic))
                                    {
                                        result.Diagnostics.Add(textureDiagnostic);
                                        continue;
                                    }
                                    sourceMaterial.TextureHasTransparency =
                                        decodedTransparency;
                                    sourceMaterial.TextureTransparencyKnown = true;
                                    loadedTextureTransparency[textureReference.ResolvedPath] =
                                        decodedTransparency;
                                    loadedTextures.Add(textureReference.ResolvedPath, texture);
                                    result.Textures.Add(texture);
                                }
                                else
                                {
                                    bool cachedDecodedTransparency;
                                    if (loadedTextureTransparency.TryGetValue(
                                        textureReference.ResolvedPath,
                                        out cachedDecodedTransparency))
                                    {
                                        // Reuse the exact alpha result for another
                                        // material that references the same image.
                                        sourceMaterial.TextureHasTransparency =
                                            cachedDecodedTransparency;
                                        sourceMaterial.TextureTransparencyKnown = true;
                                    }
                                    else if (!sourceMaterial.TextureTransparencyKnown)
                                    {
                                        // An externally supplied texture cache may not
                                        // have been produced by this decoder session.
                                        sourceMaterial.TextureHasTransparency =
                                            MayContainTextureTransparency(
                                                textureReference.ResolvedPath, scenarioTree);
                                        sourceMaterial.TextureTransparencyKnown = true;
                                    }
                                }
                                BveXUnityMaterialBuilder.ApplyResolvedTexture(
                                    model.Materials[materialIndex], texture);
                                if (sourceMaterial.TextureHasTransparency)
                                {
                                    BveXUnityMaterialBuilder.ConfigureTransparentMaterial(
                                        model.Materials[materialIndex], materialIndex,
                                        result.Diagnostics);
                                    BveXUnityMaterialBuilder.ApplyResolvedTexture(
                                        model.Materials[materialIndex], texture);
                                }
                            }
                            catch (Exception textureException)
                            {
                                result.Diagnostics.Add("テクスチャ読み込みに失敗しました: " +
                                    textureReference.ResolvedPath + " (" +
                                    textureException.Message + ")");
                            }
                        }

                        if (preserveFrameHierarchy)
                        {
                            GameObject meshParent = modelRoot;
                            if (!isSkinnedMesh &&
                                !string.IsNullOrEmpty(sourceMesh.FramePath) &&
                                !frameObjects.TryGetValue(
                                    sourceMesh.FramePath, out meshParent))
                            {
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") Mesh " + meshIndex +
                                    " の所属Frameが見つかりません: " +
                                    sourceMesh.FramePath);
                                UnityEngine.Object.Destroy(model.GameObject);
                                continue;
                            }
                            // Skinned vertices have already been transformed
                            // into model-root coordinates by the .x parser.
                            // Their renderer must therefore remain at the model
                            // root; static mesh renderers stay under identity Frame nodes.
                            model.GameObject.transform.SetParent(
                                meshParent.transform, false);
                        }
                        else
                        {
                            model.GameObject.transform.SetParent(root.transform, false);
                            instances.Add(model.GameObject);
                        }
                        createdAnyMesh = true;
                    }

                    if (preserveFrameHierarchy && createdAnyMesh)
                    {
                        // Keep the imported Frame nodes identity-based because
                        // parsed mesh vertices already contain bind-world
                        // transforms. The runtime applies per-frame deltas.
                        if (parsed.AnimationSets != null &&
                            parsed.AnimationSets.Count > 0)
                        {
                            var animationBindings =
                                new Dictionary<string, Transform>(
                                    StringComparer.OrdinalIgnoreCase);
                            foreach (KeyValuePair<string, GameObject> framePair
                                in frameObjects)
                                animationBindings[framePair.Key] =
                                    framePair.Value.transform;

                            BveXAnimationRuntime animationRuntime =
                                modelRoot.AddComponent<BveXAnimationRuntime>();
                            string animationDiagnostic;
                            if (!animationRuntime.Initialize(
                                parsed, animationBindings,
                                hasSkinnedMeshes ? boneFrameTransforms : null,
                                out animationDiagnostic))
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") の .x AnimationSet を初期化できません: " +
                                    animationDiagnostic);
                        }
                        instances.Add(modelRoot);
                    }
                    else if (preserveFrameHierarchy)
                        UnityEngine.Object.Destroy(modelRoot);

                    if (instances.Count > 0)
                    {
                        result.Models[pair.Key] = instances;
                        // Unity cloning does not provide a safe way to duplicate
                        // this runtime-only Frame binding dictionary. Keep
                        // animated model roots independent and initialize each
                        // Structure ID against its own Frame Transform objects.
                        if (parsed.AnimationSets == null ||
                            parsed.AnimationSets.Count == 0)
                            importedModelTemplates[reference.ResolvedPath] = instances;
                    }
                    else
                        result.Diagnostics.Add("Structure.Load(" + pair.Key +
                            ") から表示可能な Mesh を生成できませんでした。");
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add("Structure.Load(" + pair.Key +
                        ") のモデル読み込みに失敗しました: " + ex.Message);
                }
            }

            result.Root = root;
            result.IsValid = result.Models.Count > 0;
            if (!result.IsValid)
            {
                UnityEngine.Object.Destroy(root);
                DestroyOwnedResources(result);
                result.Root = null;
            }
            return result;
        }
        catch (Exception ex)
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            DestroyOwnedResources(result);
            result.Diagnostics.Add("Structureモデルの生成に失敗しました: " + ex.Message);
            return result;
        }
    }

    
    /// <summary>
    /// FreeObj uses the same per-declaration frame-yielding importer while
    /// preserving its route-specific placement catalog in the runtime stage.
    /// </summary>
    public static System.Collections.IEnumerator LoadIncrementally(
        BveFreeObjCatalog sourceCatalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        Action<int, int> progress,
        Action<BveStructureModelLoadResult> completed)
    {
        if (sourceCatalog == null)
        {
            var missing = new BveStructureModelLoadResult();
            missing.Diagnostics.Add("FreeObj カタログがありません。");
            if (completed != null) completed(missing);
            yield break;
        }

        var converted = new BveStructureLoadCatalog();
        foreach (KeyValuePair<int, BveFreeObjDeclaration> pair
            in sourceCatalog.Declarations)
        {
            BveFreeObjDeclaration item = pair.Value;
            if (item == null) continue;
            converted.Declarations[pair.Key] = new BveStructureLoadDeclaration
            {
                Index = item.Index, ModelPath = item.ModelPath,
                SourcePath = item.SourcePath, LineNumber = item.LineNumber
            };
        }
        if (sourceCatalog.Diagnostics != null)
            converted.Diagnostics.AddRange(sourceCatalog.Diagnostics);

        System.Collections.IEnumerator routine = LoadIncrementally(
            converted, scenarioTree, indexedPaths, progress, completed);
        while (routine.MoveNext())
            yield return routine.Current;
    }

    /// <summary>
    /// Imports Structure declarations incrementally. Large .x files are parsed
    /// on a worker thread, while Unity objects are created on the main thread in
    /// bounded mesh-face chunks. A single chunk is still processed synchronously.
    /// </summary>
    public static System.Collections.IEnumerator LoadIncrementally(
        BveStructureLoadCatalog sourceCatalog,
        IBveScenarioTree scenarioTree,
        ISet<string> indexedPaths,
        Action<int, int> progress,
        Action<BveStructureModelLoadResult> completed)
    {
        var result = new BveStructureModelLoadResult();
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        if (sourceCatalog == null || scenarioTree == null)
        {
            result.Diagnostics.Add(sourceCatalog == null
                ? "Structure.Load カタログがありません。"
                : "Scenarios フォルダーが接続されていません。");
            completed(result);
            yield break;
        }

        bool resolveAssetsLazily =
            indexedPaths == null && scenarioTree is IBveScenarioSelectiveTree;
        HashSet<string> availablePaths;
        HashSet<string> indexedHashSet = indexedPaths as HashSet<string>;
        if (indexedHashSet != null &&
            indexedHashSet.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
            availablePaths = indexedHashSet;
        else if (indexedPaths != null)
            availablePaths = new HashSet<string>(
                indexedPaths, StringComparer.OrdinalIgnoreCase);
        else if (resolveAssetsLazily)
            availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        else
            availablePaths = BuildAssetPathIndex(scenarioTree, result.Diagnostics);

        // The inner synchronous Load treats a non-null path set as a complete
        // index. In lazy (selective SAF) mode availablePaths is an empty set,
        // so it must be forwarded as null or every model reference fails to
        // resolve and no templates are imported on device.
        ISet<string> innerIndexedPaths =
            resolveAssetsLazily ? null : availablePaths;

        // Build a private expanded snapshot. The caller's parsed route catalog
        // remains unchanged and can safely be reused for retries.
        BveStructureLoadCatalog expanded = ExpandCatalog(
            sourceCatalog, scenarioTree,
            resolveAssetsLazily ? null : availablePaths, result.Diagnostics);
        foreach (KeyValuePair<string, int> pair in expanded.KeyToIndex)
            result.StructureKeyToIndex[pair.Key] = pair.Value;

        int total = expanded.Declarations.Count;
        const int ProgressUnitsPerDeclaration = 1000;
        int progressTotal = Math.Max(1, total) * ProgressUnitsPerDeclaration;
        int completedCount = 0;
        GameObject combinedRoot = null;
        bool handedOff = false;
        try
        {
            combinedRoot = new GameObject("BVE Structure Models");
            var parsedModels = new Dictionary<string, BveXModel>(
                StringComparer.OrdinalIgnoreCase);
            var sharedTextures = new Dictionary<string, Texture2D>(
                StringComparer.OrdinalIgnoreCase);
            // Preserve decoded alpha metadata across the incremental texture
            // preload and later per-mesh material construction stages.
            var sharedTextureTransparency = new Dictionary<string, bool>(
                StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<int, BveStructureLoadDeclaration> pair
                in expanded.Declarations)
            {
                var one = new BveStructureLoadCatalog();
                BveStructureLoadDeclaration item = pair.Value;

                // Read the asset through the scenario provider on the Unity
                // thread, then move expensive CPU-only decoding/tokenizing to
                // a worker for larger files. Unity objects remain main-thread only.
                string resolvedModelPath = null;
                byte[] modelBytes = null;
                string preparseError = string.Empty;
                if (item != null)
                {
                    BveAssetReferenceResult modelReference =
                        ResolveAssetReference(
                            item.SourcePath, item.ModelPath,
                            availablePaths, scenarioTree, resolveAssetsLazily);
                    if (modelReference != null && modelReference.Exists)
                    {
                        resolvedModelPath = modelReference.ResolvedPath;
                        if (!parsedModels.ContainsKey(resolvedModelPath))
                        {
                            try
                            {
                                IBveScenarioFileSizeProvider sizeProvider =
                                    scenarioTree as IBveScenarioFileSizeProvider;
                                long modelSize;
                                if (sizeProvider != null &&
                                    sizeProvider.TryGetFileSize(resolvedModelPath, out modelSize) &&
                                    (modelSize <= 0 || modelSize > MaxModelFileBytes))
                                    throw new InvalidOperationException(
                                        "モデルファイルのサイズが対応範囲外です（1 byte～64 MB）。");
                                modelBytes = scenarioTree.ReadAllBytes(resolvedModelPath);
                                if (modelBytes == null || modelBytes.Length == 0 ||
                                    modelBytes.Length > MaxModelFileBytes)
                                    throw new InvalidOperationException(
                                        "モデルファイルのサイズが対応範囲外です（1 byte～64 MB）。");
                            }
                            catch (Exception ex)
                            {
                                preparseError = ex.Message;
                            }
                        }
                    }
                }

                if (string.IsNullOrEmpty(preparseError) &&
                    modelBytes != null && resolvedModelPath != null)
                {
                    BveXModel parsedModel = null;
                    if (modelBytes.Length >= AsyncParseThresholdBytes)
                    {
                        Task<BveXModel> parseTask = null;
                        try
                        {
                            parseTask = Task.Run(() => BveXModelParser.Parse(modelBytes));
                        }
                        catch (Exception ex)
                        {
                            preparseError = ex.Message;
                        }

                        // This yield is deliberately outside try/catch: the
                        // coroutine can now render progress while parsing runs.
                        while (parseTask != null && !parseTask.IsCompleted)
                            yield return null;
                        if (parseTask != null)
                        {
                            if (parseTask.Status == TaskStatus.RanToCompletion)
                                parsedModel = parseTask.Result;
                            else
                                preparseError = parseTask.Exception == null
                                    ? "バックグラウンド解析が完了しませんでした。"
                                    : parseTask.Exception.GetBaseException().Message;
                        }
                    }
                    else
                    {
                        try
                        {
                            parsedModel = BveXModelParser.Parse(modelBytes);
                        }
                        catch (Exception ex)
                        {
                            preparseError = ex.Message;
                        }
                    }
                    if (parsedModel != null && string.IsNullOrEmpty(preparseError))
                        parsedModels[resolvedModelPath] = parsedModel;
                    else if (string.IsNullOrEmpty(preparseError))
                        preparseError = "Xモデルの解析結果がありません。";
                }

                if (!string.IsNullOrEmpty(preparseError))
                {
                    result.Diagnostics.Add("Structure.Load(" + pair.Key +
                        ") のモデル読み込みに失敗しました: " + preparseError);
                    completedCount++;
                    progress(completedCount * ProgressUnitsPerDeclaration, progressTotal);
                    yield return null;
                    continue;
                }

                one.Declarations[pair.Key] = item == null ? null :
                    new BveStructureLoadDeclaration
                    {
                        Index = item.Index, ModelPath = item.ModelPath,
                        SourcePath = item.SourcePath, LineNumber = item.LineNumber,
                        TrackPosition = item.TrackPosition
                    };
                BveXModel parsedForMeshImport = null;
                bool hasParsedModel = resolvedModelPath != null &&
                    parsedModels.TryGetValue(resolvedModelPath, out parsedForMeshImport) &&
                    parsedForMeshImport != null && parsedForMeshImport.IsValid;

                if (hasParsedModel)
                {
                    // Resolve and load each distinct texture once before mesh
                    // creation. Texture decoding/upload stays on Unity's main
                    // thread, but one image is handled per coroutine step.
                    var texturePaths = new List<string>();
                    var uniqueTexturePaths = new HashSet<string>(
                        StringComparer.OrdinalIgnoreCase);
                    var missingTextureRequests = new HashSet<string>(
                        StringComparer.OrdinalIgnoreCase);
                    for (int sourceMeshIndex = 0;
                        sourceMeshIndex < parsedForMeshImport.Meshes.Count;
                        sourceMeshIndex++)
                    {
                        BveXMesh sourceMesh = parsedForMeshImport.Meshes[sourceMeshIndex];
                        if (sourceMesh == null || sourceMesh.Materials == null) continue;
                        for (int materialIndex = 0;
                            materialIndex < sourceMesh.Materials.Count;
                            materialIndex++)
                        {
                            BveXMaterial sourceMaterial = sourceMesh.Materials[materialIndex];
                            if (sourceMaterial == null ||
                                string.IsNullOrWhiteSpace(sourceMaterial.TextureFilename))
                                continue;

                            BveAssetReferenceResult textureReference =
                                ResolveAssetReference(
                                    resolvedModelPath,
                                    sourceMaterial.TextureFilename,
                                    availablePaths, scenarioTree,
                                    resolveAssetsLazily);
                            if (textureReference == null || !textureReference.Exists)
                            {
                                string missingKey = resolvedModelPath + "\\n" +
                                    sourceMaterial.TextureFilename;
                                if (missingTextureRequests.Add(missingKey))
                                    result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                        ") のテクスチャを解決できません: " +
                                        sourceMaterial.TextureFilename);
                                continue;
                            }
                            if (uniqueTexturePaths.Add(textureReference.ResolvedPath))
                                texturePaths.Add(textureReference.ResolvedPath);
                        }
                    }

                    int textureProgressUnits = texturePaths.Count > 0 ? 400 : 0;
                    for (int textureIndex = 0;
                        textureIndex < texturePaths.Count;
                        textureIndex++)
                    {
                        string texturePath = texturePaths[textureIndex];
                        if (!sharedTextures.ContainsKey(texturePath))
                        {
                            Texture2D texture = null;
                            string textureError = string.Empty;
                            try
                            {
                                IBveScenarioFileSizeProvider sizeProvider =
                                    scenarioTree as IBveScenarioFileSizeProvider;
                                long textureSize;
                                if (sizeProvider != null &&
                                    sizeProvider.TryGetFileSize(texturePath, out textureSize) &&
                                    (textureSize <= 0 || textureSize > MaxTextureFileBytes))
                                {
                                    textureError = "テクスチャのサイズが対応範囲外です（1 byte～32 MB）: " +
                                        texturePath;
                                }
                                else
                                {
                                    byte[] textureBytes = scenarioTree.ReadAllBytes(texturePath);
                                    if (textureBytes == null || textureBytes.Length == 0 ||
                                        textureBytes.Length > MaxTextureFileBytes)
                                    {
                                        textureError = "テクスチャのサイズが対応範囲外です（1 byte～32 MB）: " +
                                            texturePath;
                                    }
                                    else
                                    {
                                        string textureDiagnostic;
                                        bool decodedTransparency;
                                        if (BveXUnityTextureLoader.TryLoad(
                                            texturePath, textureBytes,
                                            out texture, out decodedTransparency,
                                            out textureDiagnostic))
                                        {
                                            result.Textures.Add(texture);
                                            sharedTextureTransparency[texturePath] =
                                                decodedTransparency;
                                        }
                                        else
                                        {
                                            textureError = textureDiagnostic;
                                        }
                                    }
                                }
                            }
                            catch (Exception textureException)
                            {
                                textureError = "テクスチャ読み込みに失敗しました: " +
                                    texturePath + " (" + textureException.Message + ")";
                            }
                            // Never cache a failed (null) texture: a later
                            // chunk must be able to retry instead of
                            // inheriting a permanently white material.
                            if (texture != null)
                                sharedTextures[texturePath] = texture;
                            if (!string.IsNullOrEmpty(textureError))
                                result.Diagnostics.Add(textureError);
                        }

                        progress(completedCount * ProgressUnitsPerDeclaration +
                            ((textureIndex + 1) * textureProgressUnits /
                                Math.Max(1, texturePaths.Count)), progressTotal);
                        // Each unique image is decoded and uploaded separately,
                        // keeping large texture uploads from monopolizing a frame.
                        yield return null;
                    }

                    // The incremental importer builds materials after the
                    // preload phase. Transfer the actual decoded alpha flag to
                    // each .x material before any mesh chunk is converted.
                    // Without this step transparent PNG/DDS textures were
                    // bound correctly but rendered through the opaque path.
                    for (int sourceMeshIndex = 0;
                        sourceMeshIndex < parsedForMeshImport.Meshes.Count;
                        sourceMeshIndex++)
                    {
                        BveXMesh sourceMesh = parsedForMeshImport.Meshes[sourceMeshIndex];
                        if (sourceMesh == null || sourceMesh.Materials == null) continue;
                        for (int materialIndex = 0;
                            materialIndex < sourceMesh.Materials.Count;
                            materialIndex++)
                        {
                            BveXMaterial sourceMaterial = sourceMesh.Materials[materialIndex];
                            if (sourceMaterial == null ||
                                string.IsNullOrWhiteSpace(sourceMaterial.TextureFilename))
                                continue;

                            BveAssetReferenceResult textureReference =
                                ResolveAssetReference(
                                    resolvedModelPath,
                                    sourceMaterial.TextureFilename,
                                    availablePaths, scenarioTree,
                                    resolveAssetsLazily);
                            if (textureReference == null || !textureReference.Exists)
                                continue;

                            bool decodedTransparency;
                            if (sharedTextureTransparency.TryGetValue(
                                textureReference.ResolvedPath, out decodedTransparency))
                            {
                                sourceMaterial.TextureHasTransparency =
                                    decodedTransparency;
                                sourceMaterial.TextureTransparencyKnown = true;
                            }
                            else if (!sourceMaterial.TextureTransparencyKnown)
                            {
                                // A texture may have been retained from an
                                // earlier cache entry without alpha metadata.
                                sourceMaterial.TextureHasTransparency =
                                    MayContainTextureTransparency(
                                                textureReference.ResolvedPath, scenarioTree);
                                sourceMaterial.TextureTransparencyKnown = true;
                            }
                        }
                    }

                    var faceRangesPerMesh = new List<List<int[]>>();
                    int totalMeshChunks = 0;
                    for (int meshIndex = 0;
                        meshIndex < parsedForMeshImport.Meshes.Count;
                        meshIndex++)
                    {
                        List<int[]> ranges = BuildIncrementalMeshFaceRanges(
                            parsedForMeshImport.Meshes[meshIndex]);
                        faceRangesPerMesh.Add(ranges);
                        totalMeshChunks += ranges.Count;
                    }

                    int completedMeshChunks = 0;
                    for (int meshIndex = 0;
                        meshIndex < parsedForMeshImport.Meshes.Count;
                        meshIndex++)
                    {
                        List<int[]> faceRanges = faceRangesPerMesh[meshIndex];
                        for (int chunkIndex = 0;
                            chunkIndex < faceRanges.Count;
                            chunkIndex++)
                        {
                            int[] faceRange = faceRanges[chunkIndex];
                            BveStructureModelLoadResult meshPart = null;
                            try
                            {
                                meshPart = Load(one, scenarioTree, innerIndexedPaths,
                                    parsedModels, meshIndex,
                                    faceRange[0], faceRange[1], sharedTextures, true);
                            }
                            catch (Exception ex)
                            {
                                result.Diagnostics.Add("Structure.Load(" + pair.Key +
                                    ") Mesh " + meshIndex + " Chunk " + chunkIndex +
                                    " の生成に失敗しました: " + ex.Message);
                            }
                            MergeIncrementalPart(result, meshPart, combinedRoot);
                            completedMeshChunks++;
                            int meshProgressUnits = 1000 - textureProgressUnits;
                            progress(completedCount * ProgressUnitsPerDeclaration +
                                textureProgressUnits +
                                (completedMeshChunks * meshProgressUnits /
                                    Math.Max(1, totalMeshChunks)), progressTotal);
                            // Limit each Unity mesh build to a small face-corner
                            // budget, then give Unity a frame to render progress.
                            yield return null;
                        }
                    }
                }
                else
                {
                    BveStructureModelLoadResult part = null;
                    try
                    {
                        part = Load(one, scenarioTree, innerIndexedPaths, parsedModels);
                    }
                    catch (Exception ex)
                    {
                        result.Diagnostics.Add("Structure.Load(" + pair.Key +
                            ") のモデル読み込みに失敗しました: " + ex.Message);
                    }
                    MergeIncrementalPart(result, part, combinedRoot);
                }

                completedCount++;
                progress(completedCount * ProgressUnitsPerDeclaration, progressTotal);
                // Yield after each declaration so Unity can render progress and
                // process input before the next model is imported.
                yield return null;
            }

            result.Root = combinedRoot;
            result.IsValid = result.Models.Count > 0;
            if (!result.IsValid)
            {
                UnityEngine.Object.Destroy(combinedRoot);
                result.Root = null;
                DestroyOwnedResources(result);
            }
            completed(result);
            handedOff = true;
        }
        finally
        {
            // If the owning coroutine is stopped or disposed before completion,
            // release all partially imported Unity resources.
            if (!handedOff)
            {
                if (combinedRoot != null)
                    UnityEngine.Object.Destroy(combinedRoot);
                DestroyOwnedResources(result);
            }
        }
    }

    private const int MaxIncrementalMeshChunkCorners = 16384;

    private static List<int[]> BuildIncrementalMeshFaceRanges(BveXMesh source)
    {
        var ranges = new List<int[]>();
        int faceCount = source == null || source.Faces == null
            ? 0 : source.Faces.Count;
        if (faceCount == 0)
        {
            ranges.Add(new[] { 0, 0 });
            return ranges;
        }

        // A skinned mesh owns one renderer/bind-pose relationship. Keep all
        // faces together so the incremental importer creates only one skeleton
        // and one SkinnedMeshRenderer for this source Mesh.
        if (source.SkinWeights != null && source.SkinWeights.Count > 0)
        {
            ranges.Add(new[] { 0, faceCount });
            return ranges;
        }

        int firstFace = 0;
        int cornerCount = 0;
        for (int faceIndex = 0; faceIndex < faceCount; faceIndex++)
        {
            int[] face = source.Faces[faceIndex];
            int faceCorners = face == null ? 0 : face.Length;
            if (faceIndex > firstFace &&
                cornerCount + faceCorners > MaxIncrementalMeshChunkCorners)
            {
                ranges.Add(new[] { firstFace, faceIndex });
                firstFace = faceIndex;
                cornerCount = 0;
            }
            cornerCount += faceCorners;
            if (cornerCount >= MaxIncrementalMeshChunkCorners)
            {
                ranges.Add(new[] { firstFace, faceIndex + 1 });
                firstFace = faceIndex + 1;
                cornerCount = 0;
            }
        }
        if (firstFace < faceCount)
            ranges.Add(new[] { firstFace, faceCount });
        return ranges;
    }

    private static BveXMesh CreateMeshFaceChunk(
        BveXMesh source, int firstFace, int endFace)
    {
        if (source == null || source.Faces == null || firstFace < 0 ||
            endFace < firstFace || endFace > source.Faces.Count)
            return null;

        if (source.SkinWeights != null && source.SkinWeights.Count > 0 &&
            (firstFace != 0 || endFace != source.Faces.Count))
            return null;

        if (source.SkinWeights != null && source.SkinWeights.Count > 0)
            return source;

        var chunk = new BveXMesh
        {
            Name = source.Name,
            FramePath = source.FramePath,
            Vertices = source.Vertices,
            Normals = source.Normals,
            TextureCoordinates = source.TextureCoordinates,
            VertexColors = source.VertexColors,
            Materials = source.Materials
        };
        for (int faceIndex = firstFace; faceIndex < endFace; faceIndex++)
        {
            chunk.Faces.Add(source.Faces[faceIndex]);
            if (source.FaceNormals != null && source.FaceNormals.Count > 0)
            {
                if (faceIndex >= source.FaceNormals.Count) return null;
                chunk.FaceNormals.Add(source.FaceNormals[faceIndex]);
            }
            if (source.FaceMaterialIndices != null &&
                source.FaceMaterialIndices.Count > 0)
            {
                if (faceIndex >= source.FaceMaterialIndices.Count) return null;
                chunk.FaceMaterialIndices.Add(source.FaceMaterialIndices[faceIndex]);
            }
        }
        return chunk;
    }

    private static void MergeIncrementalPart(
        BveStructureModelLoadResult target,
        BveStructureModelLoadResult part,
        GameObject combinedRoot)
    {
        if (target == null || part == null) return;
        if (part.Diagnostics != null)
            target.Diagnostics.AddRange(part.Diagnostics);

        if (!part.IsValid || part.Root == null)
        {
            if (part.Root != null)
                UnityEngine.Object.Destroy(part.Root);
            DestroyOwnedResources(part);
            return;
        }

        var reparentedObjects = new HashSet<GameObject>();
        foreach (KeyValuePair<int, List<GameObject>> pair in part.Models)
        {
            List<GameObject> combined;
            if (!target.Models.TryGetValue(pair.Key, out combined))
            {
                combined = new List<GameObject>();
                target.Models.Add(pair.Key, combined);
            }
            if (pair.Value == null) continue;
            for (int i = 0; i < pair.Value.Count; i++)
            {
                GameObject item = pair.Value[i];
                if (item == null) continue;
                if (reparentedObjects.Add(item))
                    item.transform.SetParent(combinedRoot.transform, false);
                combined.Add(item);
            }
        }
        foreach (KeyValuePair<int, List<GameObject>> pair in part.Templates)
        {
            List<GameObject> combined;
            if (!target.Templates.TryGetValue(pair.Key, out combined))
            {
                combined = new List<GameObject>();
                target.Templates.Add(pair.Key, combined);
            }
            if (pair.Value == null) continue;
            for (int i = 0; i < pair.Value.Count; i++)
            {
                GameObject item = pair.Value[i];
                if (item == null) continue;
                if (reparentedObjects.Add(item))
                    item.transform.SetParent(combinedRoot.transform, false);
                combined.Add(item);
            }
        }
        target.Textures.AddRange(part.Textures);
        target.Meshes.AddRange(part.Meshes);
        target.Materials.AddRange(part.Materials);
        target.CreatedMeshInstanceCount += part.CreatedMeshInstanceCount;
        target.TotalPlacementCommandCount += part.TotalPlacementCommandCount;

        UnityEngine.Object.Destroy(part.Root);
        part.Root = null;
        part.Textures.Clear();
        part.Meshes.Clear();
        part.Materials.Clear();
    }

    public static void DestroyOwnedResources(BveStructureModelLoadResult resources)
    {
        if (resources == null) return;
        DestroyTextures(resources.Textures);
        if (resources.Materials != null)
        {
            for (int i = 0; i < resources.Materials.Count; i++)
                if (resources.Materials[i] != null)
                    UnityEngine.Object.Destroy(resources.Materials[i]);
            resources.Materials.Clear();
        }
        if (resources.Meshes != null)
        {
            for (int i = 0; i < resources.Meshes.Count; i++)
                if (resources.Meshes[i] != null)
                    UnityEngine.Object.Destroy(resources.Meshes[i]);
            resources.Meshes.Clear();
        }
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
