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
    public BveVehiclePerformanceLoader.Result Performance;
    public BvePanel2ConfigDocument Panel2;
    public BveVehicleSoundConfigLoader.Result Sound;
    public readonly Dictionary<string, BveResolvedReference> References =
        new Dictionary<string, BveResolvedReference>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Diagnostics = new List<string>();

    public bool HasValidVehicleHeader
    {
        get { return Vehicle != null &&
            BveVehicleFileParser.IsSupportedHeader(Vehicle.Header); }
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
        var selectiveTree = tree as IBveScenarioSelectiveTree;
        if (selectiveTree == null)
        {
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
        List<BveResolvedReference> resolved = selectiveTree == null
            ? BveScenarioReferenceResolver.Resolve(normalizedVehiclePath, declarations, available)
            : BveScenarioReferenceResolver.Resolve(normalizedVehiclePath, declarations, selectiveTree);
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

        BveVehicleFileReference legacyAts = result.Vehicle.Get("Ats");
        BveVehicleFileReference ats64 = result.Vehicle.Get("Ats64");
        BveVehicleFileReference ats32 = result.Vehicle.Get("Ats32");
        if (legacyAts != null || ats64 != null || ats32 != null)
            result.Diagnostics.Add("ATSプラグインの参照は確認対象ですが、Windows用DLLはAndroid上で実行しません。");

        LoadRequiredDependency(tree, result, "Parameters");
        LoadRequiredDependency(tree, result, "PerformanceCurve");
        LoadOptionalDependencies(tree, result, available, selectiveTree);
        return result;
    }

    private static void LoadOptionalDependencies(
        IBveScenarioTree tree, BveVehicleDependencyResult result, ISet<string> available,
        IBveScenarioSelectiveTree selectiveTree)
    {
        BveResolvedReference performanceReference;
        if (result.References.TryGetValue("PerformanceCurve", out performanceReference) &&
            performanceReference != null && performanceReference.Exists)
        {
            try
            {
                result.Performance = BveVehiclePerformanceLoader.Load(
                    tree, performanceReference.ResolvedPath);
                if (result.Performance != null)
                    result.Diagnostics.AddRange(result.Performance.Diagnostics);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add("性能テーブルの読み込みに失敗しました: " + ex.Message);
            }
        }

        BveResolvedReference panelReference;
        if (result.References.TryGetValue("Panel", out panelReference) &&
            panelReference != null && panelReference.Exists)
        {
            try
            {
                result.Panel2 = BvePanel2ConfigLoader.Load(tree, panelReference.ResolvedPath);
                if (result.Panel2 != null)
                {
                    result.Diagnostics.AddRange(result.Panel2.Diagnostics);
                    if (result.Panel2.IsValid)
                    {
                        VerifyPanelImage(result.Panel2.DaytimeBackgroundPath, available, selectiveTree, result.Diagnostics);
                        VerifyPanelImage(result.Panel2.NighttimeBackgroundPath, available, selectiveTree, result.Diagnostics);
                        for (int i = 0; i < result.Panel2.Elements.Count; i++)
                        {
                            BvePanel2Element element = result.Panel2.Elements[i];
                            VerifyPanelImage(element.DaytimeImagePath, available, selectiveTree, result.Diagnostics);
                            VerifyPanelImage(element.NighttimeImagePath, available, selectiveTree, result.Diagnostics);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add("Panel の読み込みに失敗しました: " + ex.Message);
            }
        }

        BveResolvedReference soundReference;
        if (result.References.TryGetValue("Sound", out soundReference) &&
            soundReference != null && soundReference.Exists)
        {
            try
            {
                result.Sound = BveVehicleSoundConfigLoader.Load(tree, soundReference.ResolvedPath);
                if (result.Sound != null)
                    result.Diagnostics.AddRange(result.Sound.Diagnostics);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add("Sound の読み込みに失敗しました: " + ex.Message);
            }
        }
    }

    private static void VerifyPanelImage(
        string path, ISet<string> available, IBveScenarioSelectiveTree selectiveTree,
        List<string> diagnostics)
    {
        if (string.IsNullOrEmpty(path)) return;
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(path, out normalized))
        {
            diagnostics.Add("Panel の画像パスが Scenarios の範囲外です: " + path);
            return;
        }
        bool exists = selectiveTree != null
            ? selectiveTree.FileExists(normalized)
            : available != null && available.Contains(normalized);
        if (!exists) diagnostics.Add("Panel の画像ファイルが見つかりません: " + normalized);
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
        if (BveTextEncodingDecoder.IsLikelyUtf16(bytes))
            return BveTextEncodingDecoder.DecodeAuto(bytes, "windows-31j");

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
