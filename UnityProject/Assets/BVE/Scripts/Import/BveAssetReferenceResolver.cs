using System;
using System.Collections.Generic;

/// <summary>
/// Resolves BVE map asset references within the selected Scenarios tree.
/// Resolution first checks the map's directory, then the Scenarios root.
/// This supports shared packs such as Nagoya_Common without bundling their
/// copyrighted assets into the application.
/// </summary>
[Serializable]
public sealed class BveAssetReferenceResult
{
    public string SourceMapPath;
    public string OriginalReference;
    public string ResolvedPath;
    public bool Exists;
    public BveAssetFormatInfo FormatInfo;
    public string Diagnostic;
}

public static class BveAssetReferenceResolver
{
    public static BveAssetReferenceResult Resolve(
        string sourceMapPath,
        string assetReference,
        ISet<string> availableRelativePaths)
    {
        var result = new BveAssetReferenceResult
        {
            SourceMapPath = sourceMapPath ?? string.Empty,
            OriginalReference = assetReference ?? string.Empty
        };

        string normalizedMap;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            sourceMapPath, out normalizedMap))
        {
            result.Diagnostic = "参照元Mapファイルの相対パスが不正です。";
            return result;
        }

        string normalizedReference;
        if (!BveScenarioReferenceResolver.TryNormalizeReference(
            assetReference, out normalizedReference))
        {
            result.Diagnostic = "絶対パスまたはScenariosフォルダー外を指す素材参照は使用できません: " +
                assetReference;
            return result;
        }

        var lookup = BuildLookup(availableRelativePaths);
        string mapDirectory = GetDirectory(normalizedMap);

        string localCandidate = mapDirectory.Length == 0
            ? normalizedReference
            : mapDirectory + "/" + normalizedReference;

        string resolved;
        if (TryFind(localCandidate, lookup, out resolved))
        {
            result.ResolvedPath = resolved;
            result.Exists = true;
            result.FormatInfo = BveAssetFormatRegistry.GetOrUnknown(resolved);
            return result;
        }

        // BVE shared packs are commonly siblings of the route's own folder,
        // directly beneath Scenarios (for example Scenarios/Nagoya_Common).
        if (TryFind(normalizedReference, lookup, out resolved))
        {
            result.ResolvedPath = resolved;
            result.Exists = true;
            result.FormatInfo = BveAssetFormatRegistry.GetOrUnknown(resolved);
            return result;
        }

        string safeLocal;
        bool localIsSafe = BveScenarioReferenceResolver.TryNormalizeTreePath(
            localCandidate, out safeLocal);
        string safeRoot;
        bool rootIsSafe = BveScenarioReferenceResolver.TryNormalizeTreePath(
            normalizedReference, out safeRoot);

        result.ResolvedPath = localIsSafe ? safeLocal :
            (rootIsSafe ? safeRoot : string.Empty);
        result.FormatInfo = BveAssetFormatRegistry.GetOrUnknown(
            result.ResolvedPath.Length > 0 ? result.ResolvedPath : assetReference);
        result.Diagnostic = "素材ファイルが見つかりません: " +
            (result.ResolvedPath.Length > 0 ? result.ResolvedPath : assetReference);
        return result;
    }

    private static bool TryFind(string candidate, ISet<string> lookup, out string actualPath)
    {
        actualPath = string.Empty;
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(candidate, out normalized))
            return false;

        HashSet<string> indexedLookup = lookup as HashSet<string>;
        if (indexedLookup != null)
            return indexedLookup.TryGetValue(normalized, out actualPath);

        // Defensive fallback for external ISet implementations. BuildLookup
        // normally returns a HashSet, so the hot path above is O(1).
        foreach (string path in lookup)
        {
            if (string.Equals(path, normalized, StringComparison.OrdinalIgnoreCase))
            {
                actualPath = path;
                return true;
            }
        }
        return false;
    }

    private static ISet<string> BuildLookup(ISet<string> paths)
    {
        if (paths == null)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        HashSet<string> indexedPaths = paths as HashSet<string>;
        if (indexedPaths != null &&
            indexedPaths.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
            return indexedPaths;

        var lookup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            string normalized;
            if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                lookup.Add(normalized);
        }
        return lookup;
    }

    private static string GetDirectory(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }
}
