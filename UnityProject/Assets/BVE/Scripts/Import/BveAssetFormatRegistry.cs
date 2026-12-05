using System;
using System.Collections.Generic;
using System.IO;

/// <summary>Broad file-family classification for user-supplied BVE route assets.</summary>
public enum BveAssetKind
{
    Unknown,
    Model,
    Texture,
    Image,
    Audio,
    Material,
    VehicleData,
    RouteData,
    Configuration,
    Animation,
    Archive
}

/// <summary>
/// Describes what the current application can honestly do with a file family.
/// Classification is not a promise that every command using the file is implemented.
/// </summary>
public enum BveAssetSupportLevel
{
    Unsupported,
    RecognizedOnly,
    ParsedData,
    MetadataOnly,
    RuntimePartial
}

[Serializable]
public sealed class BveAssetFormatInfo
{
    public string Extension;
    public BveAssetKind Kind;
    public BveAssetSupportLevel SupportLevel;
    public string Description;
    public string Limitation;
}

public static class BveAssetFormatRegistry
{
    private static readonly Dictionary<string, BveAssetFormatInfo> Formats =
        BuildFormats();

    public static bool TryGet(string pathOrExtension, out BveAssetFormatInfo info)
    {
        info = null;
        if (string.IsNullOrWhiteSpace(pathOrExtension)) return false;

        string extension = pathOrExtension.Trim();
        if (!extension.StartsWith(".", StringComparison.Ordinal))
            extension = Path.GetExtension(extension);
        if (string.IsNullOrEmpty(extension)) return false;

        return Formats.TryGetValue(extension, out info);
    }

    public static BveAssetFormatInfo GetOrUnknown(string pathOrExtension)
    {
        BveAssetFormatInfo info;
        if (TryGet(pathOrExtension, out info)) return info;
        return new BveAssetFormatInfo
        {
            Extension = Path.GetExtension(pathOrExtension ?? string.Empty),
            Kind = BveAssetKind.Unknown,
            SupportLevel = BveAssetSupportLevel.Unsupported,
            Description = "未登録のファイル形式",
            Limitation = "この形式の読み込み処理は登録されていません。"
        };
    }

    public static List<BveAssetFormatInfo> ClassifyPaths(IEnumerable<string> paths)
    {
        var result = new List<BveAssetFormatInfo>();
        if (paths == null) return result;
        foreach (string path in paths)
            result.Add(GetOrUnknown(path));
        return result;
    }

    private static Dictionary<string, BveAssetFormatInfo> BuildFormats()
    {
        var result = new Dictionary<string, BveAssetFormatInfo>(
            StringComparer.OrdinalIgnoreCase);

        Add(result, BveAssetKind.Model, BveAssetSupportLevel.ParsedData,
            "DirectXテキスト3Dモデル", "テキスト形式の .x から頂点・面・法線・UV・基本材質・テクスチャ名を解析できます。Unity Mesh生成、座標系変換、テクスチャ結合、描画は未実装です。",
            ".x");
        Add(result, BveAssetKind.Model, BveAssetSupportLevel.RecognizedOnly,
            "その他の3Dモデル", "この形式のモデルパーサーと描画処理は未実装です。",
            ".obj", ".fbx", ".3ds", ".dae", ".gltf", ".glb", ".stl", ".b3d");

        Add(result, BveAssetKind.Texture, BveAssetSupportLevel.MetadataOnly,
            "テクスチャ", "DDSはヘッダー情報のみ解析します。画素デコードとUnity Texture生成は未実装です。",
            ".dds", ".tga", ".ktx", ".ktx2");

        Add(result, BveAssetKind.Image, BveAssetSupportLevel.RecognizedOnly,
            "画像", "画像の汎用読み込み・表示経路は未実装です。",
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp");

        Add(result, BveAssetKind.Audio, BveAssetSupportLevel.RuntimePartial,
            "音声", "WAV/OGG/MP3/AIFFは車両のHorn/Motor/Runの限定的な再生処理があります。全音声コマンドには未対応です。",
            ".wav", ".ogg", ".mp3", ".aif", ".aiff");

        Add(result, BveAssetKind.Material, BveAssetSupportLevel.RecognizedOnly,
            "材質定義", "モデル材質・テクスチャ参照への接続は未実装です。",
            ".mtl", ".mat");

        Add(result, BveAssetKind.VehicleData, BveAssetSupportLevel.RecognizedOnly,
            "車両データ", "車両定義全体の解析・物理設定への反映は未実装です。",
            ".train", ".vehicle", ".panel", ".sound", ".motor");

        Add(result, BveAssetKind.RouteData, BveAssetSupportLevel.RecognizedOnly,
            "路線データ", "拡張子の分類のみです。各ファイルの構文解析対応は別途判定します。",
            ".map", ".route", ".scenario", ".csv", ".txt");

        Add(result, BveAssetKind.Configuration, BveAssetSupportLevel.RecognizedOnly,
            "設定・定義", "形式ごとの完全なパーサーは未実装です。",
            ".ini", ".cfg", ".conf", ".xml", ".json", ".dat");

        Add(result, BveAssetKind.Animation, BveAssetSupportLevel.RecognizedOnly,
            "アニメーション", "アニメーションの解析と再生は未実装です。",
            ".anim", ".motion", ".bva");

        Add(result, BveAssetKind.Archive, BveAssetSupportLevel.Unsupported,
            "圧縮ファイル", "アーカイブの展開・安全な素材登録処理は未実装です。",
            ".zip", ".7z", ".rar");

        return result;
    }

    private static void Add(
        Dictionary<string, BveAssetFormatInfo> formats,
        BveAssetKind kind,
        BveAssetSupportLevel level,
        string description,
        string limitation,
        params string[] extensions)
    {
        for (int i = 0; i < extensions.Length; i++)
        {
            formats[extensions[i]] = new BveAssetFormatInfo
            {
                Extension = extensions[i],
                Kind = kind,
                SupportLevel = level,
                Description = description,
                Limitation = limitation
            };
        }
    }
}
