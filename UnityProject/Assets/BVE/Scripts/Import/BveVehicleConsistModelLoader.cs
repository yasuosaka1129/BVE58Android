using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Reads explicitly selected per-car text-.x model paths from the attached
/// Scenarios tree. Paths are Scenarios-relative; no model path is guessed from
/// Vehicle.txt because that format has no universal body-model reference.
/// </summary>
public static class BveVehicleConsistModelLoader
{
    private const int MaximumModelBytes = 64 * 1024 * 1024;
    private const int MaximumCars = 200;

    public static bool TryLoadTextModels(
        IBveScenarioTree scenarioTree,
        string[] scenarioRelativeModelPaths,
        out BveXModel[] models,
        out List<string> diagnostics)
    {
        models = null;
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

        var loaded = new BveXModel[scenarioRelativeModelPaths.Length];
        for (int i = 0; i < scenarioRelativeModelPaths.Length; i++)
        {
            string normalizedPath;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                scenarioRelativeModelPaths[i], out normalizedPath))
            {
                diagnostics.Add((i + 1) + "両目のモデルパスが不正です。");
                return false;
            }
            if (!available.Contains(normalizedPath))
            {
                diagnostics.Add((i + 1) + "両目のモデルがScenarios内にありません: " +
                    normalizedPath);
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = scenarioTree.ReadAllBytes(normalizedPath);
            }
            catch (Exception ex)
            {
                diagnostics.Add((i + 1) + "両目のモデルを読み込めません: " +
                    normalizedPath + " (" + ex.Message + ")");
                return false;
            }
            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaximumModelBytes)
            {
                diagnostics.Add((i + 1) + "両目のモデルが空、またはサイズ上限を超えています: " +
                    normalizedPath);
                return false;
            }

            string text;
            try
            {
                // DirectX text .x may contain legacy Japanese filenames.
                text = BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");
            }
            catch (Exception ex)
            {
                diagnostics.Add((i + 1) + "両目のモデル文字コードを変換できません: " +
                    normalizedPath + " (" + ex.Message + ")");
                return false;
            }

            BveXModel parsed = BveXModelParser.Parse(text);
            if (parsed == null || !parsed.IsValid)
            {
                if (parsed != null && parsed.Diagnostics != null)
                    diagnostics.AddRange(parsed.Diagnostics);
                diagnostics.Add((i + 1) + "両目のテキスト .x モデルを解析できません: " +
                    normalizedPath);
                return false;
            }
            loaded[i] = parsed;
        }

        models = loaded;
        return true;
    }
}
