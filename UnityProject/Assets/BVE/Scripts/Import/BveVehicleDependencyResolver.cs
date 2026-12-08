using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Result of resolving the direct references declared by a BVE Vehicle 2.00 file.
/// </summary>
public sealed class BveVehicleDependencyResult
{
    public string VehiclePath;
    public BveVehicleFileDocument Vehicle;
    public BveVehicleParametersDocument Parameters;
    public BveVehiclePerformanceFile PerformanceCurve;
    public readonly Dictionary<string, BveResolvedReference> References =
        new Dictionary<string, BveResolvedReference>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();

    public bool HasValidVehicleHeader
    {
        get { return Vehicle != null &&
            string.Equals(Vehicle.Header, "BveTs Vehicle 2.00", StringComparison.OrdinalIgnoreCase); }
    }

    public bool RequiredDependenciesResolved
    {
        get
        {
            BveResolvedReference parameters;
            BveResolvedReference performance;
            return References.TryGetValue("Parameters", out parameters) &&
                parameters != null && parameters.Exists &&
                References.TryGetValue("PerformanceCurve", out performance) &&
                performance != null && performance.Exists;
        }
    }
}

/// <summary>
/// Resolves Vehicle.txt paths relative to the Vehicle file itself, as BVE does.
/// It parses Parameters and PerformanceCurve definitions and verifies optional
/// Panel, Sound, ATS and MotorNoise references without executing native plugins.
/// </summary>
public static class BveVehicleDependencyResolver
{
    private const int MaximumVehicleBytes = 1024 * 1024;
    private const int MaximumDependencyBytes = 16 * 1024 * 1024;

    public static BveVehicleDependencyResult Load(
        IBveScenarioTree tree, string vehiclePath)
    {
        var result = new BveVehicleDependencyResult { VehiclePath = vehiclePath ?? string.Empty };
        if (tree == null)
        {
            result.Diagnostics.Add("Scenarios ツリーが指定されていません。");
            return result;
        }

        string normalizedVehiclePath;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
            vehiclePath, out normalizedVehiclePath))
        {
            result.Diagnostics.Add("Vehicle ファイルの相対パスが不正です。");
            return result;
        }
        result.VehiclePath = normalizedVehiclePath;

        byte[] bytes;
        try { bytes = tree.ReadAllBytes(normalizedVehiclePath); }
        catch (Exception ex)
        {
            result.Diagnostics.Add(normalizedVehiclePath + " を読み込めません: " + ex.Message);
            return result;
        }
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumVehicleBytes)
        {
            result.Diagnostics.Add(normalizedVehiclePath + " が空、またはサイズ上限を超えています。");
            return result;
        }

        try
        {
            result.Vehicle = BveVehicleFileParser.Parse(
                normalizedVehiclePath, DecodeDeclaredText(bytes));
            result.Diagnostics.AddRange(result.Vehicle.Diagnostics);
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add(normalizedVehiclePath + " の文字コードを判定できません: " + ex.Message);
            return result;
        }
        if (!result.HasValidVehicleHeader) return result;

        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string path in tree.EnumerateFilesRecursively())
            {
                string normalized;
                if (BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
                    available.Add(normalized);
            }
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add("Scenarios 内のファイル一覧を取得できません: " + ex.Message);
            return result;
        }

        var keys = new List<string>();
        var declarations = new List<BveScenarioReference>();
        foreach (KeyValuePair<string, BveVehicleFileReference> pair in result.Vehicle.References)
        {
            if (pair.Value == null) continue;
            keys.Add(pair.Key);
            declarations.Add(new BveScenarioReference
            {
                Path = pair.Value.OriginalPath,
                Weight = 1f
            });
        }

        // The base path is Vehicle.txt, not Scenario.txt. This distinction is
        // important when a vehicle package stores its own files in subfolders.
        List<BveResolvedReference> resolved =
            BveScenarioReferenceResolver.Resolve(normalizedVehiclePath, declarations, available);
        for (int i = 0; i < keys.Count; i++)
        {
            BveResolvedReference reference = i < resolved.Count ? resolved[i] : null;
            result.References[keys[i]] = reference;
            BveVehicleFileReference declaration = result.Vehicle.Get(keys[i]);
            if (reference == null) continue;
            declaration.ResolvedPath = reference.ResolvedPath;
            declaration.Exists = reference.Exists;
            declaration.Diagnostic = reference.Diagnostic;
            if (!reference.Exists)
                result.Diagnostics.Add(normalizedVehiclePath + ":" +
                    declaration.LineNumber + " " + keys[i] + ": " + reference.Diagnostic);
        }

        LoadRequiredDependency(tree, result, "Parameters");
        LoadRequiredDependency(tree, result, "PerformanceCurve");
        return result;
    }

    private static void LoadRequiredDependency(
        IBveScenarioTree tree, BveVehicleDependencyResult result, string key)
    {
        BveResolvedReference reference;
        if (!result.References.TryGetValue(key, out reference) ||
            reference == null || !reference.Exists)
        {
            result.Diagnostics.Add(key + " の参照先が見つからないため読み込めません。");
            return;
        }

        byte[] bytes;
        try { bytes = tree.ReadAllBytes(reference.ResolvedPath); }
        catch (Exception ex)
        {
            result.Diagnostics.Add(reference.ResolvedPath + " を読み込めません: " + ex.Message);
            return;
        }
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumDependencyBytes)
        {
            result.Diagnostics.Add(reference.ResolvedPath + " が空、またはサイズ上限を超えています。");
            return;
        }

        try
        {
            string text = DecodeDeclaredText(bytes);
            if (key == "Parameters")
            {
                result.Parameters =
                    BveVehicleParametersParser.Parse(reference.ResolvedPath, text);
                result.Diagnostics.AddRange(result.Parameters.Diagnostics);
                if (!string.Equals(result.Parameters.Header,
                    "BveTs Vehicle Parameters 2.01", StringComparison.OrdinalIgnoreCase))
                    result.Diagnostics.Add(reference.ResolvedPath +
                        " は BveTs Vehicle Parameters 2.01 形式ではありません。");
            }
            else
            {
                result.PerformanceCurve =
                    BveVehiclePerformanceFileParser.Parse(reference.ResolvedPath, text);
                result.Diagnostics.AddRange(result.PerformanceCurve.Diagnostics);
            }
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add(reference.ResolvedPath + " の解析に失敗しました: " + ex.Message);
        }
    }

    private static string DecodeDeclaredText(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        bool hasBom = (bytes.Length >= 3 &&
            bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ||
            (bytes.Length >= 2 &&
            ((bytes[0] == 0xFF && bytes[1] == 0xFE) ||
             (bytes[0] == 0xFE && bytes[1] == 0xFF)));
        if (hasBom)
            return BveTextEncodingDecoder.DecodeAuto(bytes, "utf-8");

        int lineEnd = 0;
        while (lineEnd < bytes.Length && bytes[lineEnd] != 0x0A &&
            bytes[lineEnd] != 0x0D)
            lineEnd++;
        string header = Encoding.ASCII.GetString(bytes, 0, lineEnd).Trim();
        int colon = header.IndexOf(':');
        string encoding = colon < 0 ? "utf-8" : header.Substring(colon + 1).Trim();
        if (encoding.Length == 0)
            throw new FormatException("ファイルヘッダーの文字コード指定が空です。");
        return BveTextEncodingDecoder.Decode(bytes, encoding);
    }
}
