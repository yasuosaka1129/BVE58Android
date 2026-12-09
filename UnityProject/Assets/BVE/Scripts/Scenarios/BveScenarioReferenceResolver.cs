using System;
using System.Collections.Generic;

/// <summary>
/// Result of resolving one scenario-relative file reference.
/// This class only resolves paths inside the selected Scenarios tree; it never
/// accesses the filesystem directly.
/// </summary>
[Serializable]
public sealed class BveResolvedReference
{
    public string OriginalPath;
    public string ResolvedPath;
    public float Weight;
    public bool Exists;
    public string Diagnostic;
}

/// <summary>
/// Resolves Route, Vehicle, and Image references relative to the scenario file.
/// The caller supplies the paths found by IBveScenarioTree, keeping Android SAF
/// and Editor filesystem implementations separate.
/// </summary>
public static class BveScenarioReferenceResolver
{
    public static List<BveResolvedReference> Resolve(
        string scenarioRelativePath,
        IList<BveScenarioReference> references,
        IBveScenarioSelectiveTree tree)
    {
        var results = new List<BveResolvedReference>();
        if (references == null) return results;
        string normalizedScenarioPath;
        bool validScenarioPath = TryNormalizeTreePath(scenarioRelativePath, out normalizedScenarioPath);
        string scenarioDirectory = validScenarioPath ? GetDirectory(normalizedScenarioPath) : string.Empty;
        for (int i = 0; i < references.Count; i++)
        {
            BveScenarioReference reference = references[i];
            if (reference == null) continue;
            var result = new BveResolvedReference { OriginalPath = reference.Path ?? string.Empty, Weight = reference.Weight };
            if (!validScenarioPath)
            {
                result.Diagnostic = "シナリオファイルの相対パスが不正です。";
                results.Add(result);
                continue;
            }
            string normalizedReference;
            if (!TryNormalizeReference(reference.Path, out normalizedReference))
            {
                result.Diagnostic = "絶対パスまたは Scenarios フォルダー外を指す参照は使用できません: " + reference.Path;
                results.Add(result);
                continue;
            }
            string combined = scenarioDirectory.Length == 0 ? normalizedReference : scenarioDirectory + "/" + normalizedReference;
            string resolved;
            if (!TryNormalizeTreePath(combined, out resolved))
            {
                result.Diagnostic = "参照先が Scenarios フォルダーの範囲外です: " + reference.Path;
                results.Add(result);
                continue;
            }
            result.ResolvedPath = resolved;
            try { result.Exists = tree != null && tree.FileExists(resolved); }
            catch (Exception ex)
            {
                result.Diagnostic = "参照先を確認できません: " + resolved + " (" + ex.Message + ")";
                results.Add(result);
                continue;
            }
            if (!result.Exists) result.Diagnostic = "参照先ファイルが見つかりません: " + resolved;
            results.Add(result);
        }
        return results;
    }

    public static List<BveResolvedReference> Resolve(
        string scenarioRelativePath,
        IList<BveScenarioReference> references,
        ISet<string> availableRelativePaths)
    {
        var results = new List<BveResolvedReference>();
        if (references == null) return results;

        string normalizedScenarioPath;
        bool validScenarioPath = TryNormalizeTreePath(
            scenarioRelativePath, out normalizedScenarioPath);
        string scenarioDirectory = validScenarioPath
            ? GetDirectory(normalizedScenarioPath)
            : string.Empty;
        var available = BuildLookup(availableRelativePaths);

        for (int i = 0; i < references.Count; i++)
        {
            BveScenarioReference reference = references[i];
            if (reference == null) continue;

            var result = new BveResolvedReference
            {
                OriginalPath = reference.Path ?? string.Empty,
                Weight = reference.Weight
            };

            if (!validScenarioPath)
            {
                result.Diagnostic = "シナリオファイルの相対パスが不正です。";
                results.Add(result);
                continue;
            }

            string normalizedReference;
            if (!TryNormalizeReference(reference.Path, out normalizedReference))
            {
                result.Diagnostic = "絶対パスまたは Scenarios フォルダー外を指す参照は使用できません: " + reference.Path;
                results.Add(result);
                continue;
            }

            string combined = scenarioDirectory.Length == 0
                ? normalizedReference
                : scenarioDirectory + "/" + normalizedReference;

            string resolved;
            if (!TryNormalizeTreePath(combined, out resolved))
            {
                result.Diagnostic = "参照先が Scenarios フォルダーの範囲外です: " + reference.Path;
                results.Add(result);
                continue;
            }

            result.ResolvedPath = resolved;
            result.Exists = available.Contains(resolved);
            if (!result.Exists)
                result.Diagnostic = "参照先ファイルが見つかりません: " + resolved;

            results.Add(result);
        }

        return results;
    }

    public static bool TryNormalizeReference(string path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path)) return false;

        string value = path.Trim().Trim('"').Replace('\\', '/');
        if (value.StartsWith("/", StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            (value.Length >= 2 && char.IsLetter(value[0]) && value[1] == ':'))
            return false;

        string[] segments = value.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].IndexOf(':') >= 0) return false;
        }

        // Keep ".." segments until the scenario directory is prepended.
        // The combined path is then checked against the Scenarios root.
        normalized = value;
        return normalized.Length > 0;
    }

    public static bool TryNormalizeTreePath(string path, out string normalized)
    {
        normalized = string.Empty;
        if (path == null) return false;

        string value = path.Replace('\\', '/');
        var parts = new List<string>();
        string[] segments = value.Split('/');

        for (int i = 0; i < segments.Length; i++)
        {
            string segment = segments[i].Trim();
            if (segment.Length == 0 || segment == ".") continue;
            if (segment == "..")
            {
                if (parts.Count == 0) return false;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            if (segment.IndexOf(':') >= 0) return false;
            parts.Add(segment);
        }

        normalized = string.Join("/", parts.ToArray());
        return normalized.Length > 0;
    }

    private static string NormalizeTreePath(string path)
    {
        string normalized;
        return TryNormalizeTreePath(path, out normalized) ? normalized : string.Empty;
    }

    private static string GetDirectory(string path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }

    private static HashSet<string> BuildLookup(ISet<string> paths)
    {
        var lookup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (paths == null) return lookup;

        foreach (string path in paths)
        {
            string normalized;
            if (TryNormalizeTreePath(path, out normalized))
                lookup.Add(normalized);
        }

        return lookup;
    }
}
