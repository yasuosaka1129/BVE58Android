using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Explicit, optional per-scenario vehicle body-model manifest.
/// Format:
/// BveTs VehicleModels 1.0
/// Car = "Vehicles/car.x"
/// One Car entry is required for each consist car, in front-to-rear order.
/// Paths are relative to the manifest file and must remain inside Scenarios.
/// </summary>
public sealed class BveVehicleModelManifest
{
    public string SourcePath;
    public List<string> CarModelPaths = new List<string>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

public static class BveVehicleModelManifestParser
{
    private const int MaximumCars = 200;
    private const string Header = "BveTs VehicleModels 1.0";

    public static BveVehicleModelManifest Parse(
        string manifestRelativePath, string text)
    {
        var result = new BveVehicleModelManifest
        {
            SourcePath = manifestRelativePath ?? string.Empty
        };
        string manifestPath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            manifestRelativePath, out manifestPath))
        {
            result.Diagnostics.Add("車両モデル一覧ファイルのパスが不正です。");
            return result;
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            result.Diagnostics.Add("車両モデル一覧ファイルが空です。");
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerSeen = false;
        string manifestDirectory = GetDirectory(manifestPath);
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            string line = lines[lineIndex].Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) ||
                line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (!headerSeen)
            {
                if (!string.Equals(line, Header, StringComparison.OrdinalIgnoreCase))
                {
                    result.Diagnostics.Add("1行目の形式ヘッダーが正しくありません: " + Header);
                    return result;
                }
                headerSeen = true;
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                result.Diagnostics.Add((lineIndex + 1) + "行目は key = value の形式ではありません。");
                continue;
            }
            string key = line.Substring(0, equals).Trim();
            string value = line.Substring(equals + 1).Trim();
            if (!string.Equals(key, "Car", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add((lineIndex + 1) + "行目のキーは未対応です: " + key);
                continue;
            }
            if (value.Length >= 2 && value[0] == '"' &&
                value[value.Length - 1] == '"')
                value = value.Substring(1, value.Length - 2);
            if (string.IsNullOrWhiteSpace(value))
            {
                result.Diagnostics.Add((lineIndex + 1) + "行目の車両モデルパスが空です。");
                continue;
            }
            string combined = manifestDirectory.Length == 0
                ? value : manifestDirectory + "/" + value;
            string normalized;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                combined, out normalized))
            {
                result.Diagnostics.Add((lineIndex + 1) +
                    "行目のモデルパスがScenariosフォルダー外を指しています: " + value);
                continue;
            }
            if (result.CarModelPaths.Count >= MaximumCars)
            {
                result.Diagnostics.Add("車両モデルは最大200両までです。");
                break;
            }
            result.CarModelPaths.Add(normalized);
        }

        if (!headerSeen)
            result.Diagnostics.Add("車両モデル一覧の形式ヘッダーがありません。");
        if (result.CarModelPaths.Count == 0)
            result.Diagnostics.Add("Car = model.x の指定が1件もありません。");

        result.IsValid = result.Diagnostics.Count == 0 &&
            result.CarModelPaths.Count > 0;
        return result;
    }

    private static string GetDirectory(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }
}
