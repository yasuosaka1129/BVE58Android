using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Resolves Structure.Load declarations against the selected Scenarios tree,
/// parses text-mode .x files and creates Unity model objects. This stage does
/// not yet place instances at route coordinates or decode texture pixels.
/// </summary>
public sealed class BveStructureModelLoadResult
{
    public GameObject Root;
    public readonly Dictionary<int, List<GameObject>> Models =
        new Dictionary<int, List<GameObject>>();
    public readonly List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

public static class BveStructureModelLoader
{
    public static BveStructureModelLoadResult Load(
        BveStructureLoadCatalog catalog,
        IBveScenarioTree scenarioTree)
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

        var availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string path in scenarioTree.EnumerateFilesRecursively())
            {
                string normalized;
                if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                    availablePaths.Add(normalized);
            }
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add("Scenarios の素材一覧を取得できません: " + ex.Message);
            return result;
        }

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

                BveAssetReferenceResult reference = BveAssetReferenceResolver.Resolve(
                    declaration.SourcePath, declaration.ModelPath, availablePaths);
                if (reference == null || !reference.Exists)
                {
                    result.Diagnostics.Add("Structure.Load(" + pair.Key +
                        ") のモデルを見つけられません: " + declaration.ModelPath +
                        (reference == null ? string.Empty : " " + reference.Diagnostic));
                    continue;
                }

                try
                {
                    byte[] bytes = scenarioTree.ReadAllBytes(reference.ResolvedPath);
                    if (bytes == null)
                        throw new InvalidOperationException("モデルファイルの読み込み結果が null です。");

                    string header = Encoding.ASCII.GetString(bytes, 0,
                        Math.Min(bytes.Length, 128));
                    // Text .x headers declare token width, not a character encoding.
                    // Keep the default decoder explicit; legacy non-ASCII model text
                    // will be surfaced as a parsing limitation rather than misreading
                    // the token-width marker as a charset name.
                    string modelText = BveTextEncodingDecoder.Decode(bytes, "utf-8");
                    BveXModel parsed = BveXModelParser.Parse(modelText);
                    if (parsed == null || !parsed.IsValid)
                    {
                        if (parsed != null)
                            result.Diagnostics.AddRange(parsed.Diagnostics);
                        else
                            result.Diagnostics.Add("Xモデルの解析結果がありません。");
                        continue;
                    }

                    var instances = new List<GameObject>();
                    for (int meshIndex = 0; meshIndex < parsed.Meshes.Count; meshIndex++)
                    {
                        BveXUnityModelResult model = BveXUnityModelFactory.Create(
                            parsed.Meshes[meshIndex],
                            "Structure " + pair.Key + " Mesh " + meshIndex);
                        result.Diagnostics.AddRange(model.Diagnostics);
                        if (!model.IsValid || model.GameObject == null)
                            continue;
                        model.GameObject.transform.SetParent(root.transform, false);
                        instances.Add(model.GameObject);
                    }

                    if (instances.Count > 0)
                        result.Models[pair.Key] = instances;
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
                result.Root = null;
            }
            return result;
        }
        catch (Exception ex)
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            result.Diagnostics.Add("Structureモデルの生成に失敗しました: " + ex.Message);
            return result;
        }
    }

    private static string DetectTextEncoding(string header)
    {
        string firstLine = header ?? string.Empty;
        int lineEnd = firstLine.IndexOfAny(new[] { '\\r', '\\n' });
        if (lineEnd >= 0) firstLine = firstLine.Substring(0, lineEnd);
        int marker = firstLine.IndexOf("txt", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0 && marker + 3 < firstLine.Length)
        {
            string candidate = firstLine.Substring(marker + 3).Trim();
            if (candidate.Length > 0) return candidate;
        }
        return "utf-8";
    }
}
