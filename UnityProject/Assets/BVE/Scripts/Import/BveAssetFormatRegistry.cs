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

        Add(result, BveAssetKind.Model, BveAssetSupportLevel.RuntimePartial,
            "DirectX 3Dモデル（テキスト/バイナリ/MSZIP圧縮・階層AnimationSet）", "テキストtxt、非圧縮bin、MSZIP圧縮tzip/bzip（32/64bit浮動小数点）の .x を解析できます。Mesh・Frame階層と変換行列・面・法線・UV・頂点カラー・複数材質・共有材質参照を解析し、Unity Mesh生成と対応テクスチャ適用ができます。AnimTicksPerSecondとAnimationSet/AnimationKeyを解析し、階層Frameの回転/拡大率/位置キーをUnity Transformへ再生できます。SkinWeights/XSkinMeshHeaderはFrameボーン解決、モデル座標系bind pose、最大4影響のウェイト正規化、SkinnedMeshRenderer生成に対応し、別階層のボーンへAnimationKeyを適用できます。未対応・制限事項は5影響以上の頂点、CompressedAnimationSet、AnimationOptionsの再生規則、行列キーの厳密なTRS補間、shearを伴う差分変換、Effect/カスタムテンプレートの意味解釈、すべてのDirectX拡張、BVE5.8との描画完全一致です。ループ再生は呼び出し側が指定します。",
            ".x");
        Add(result, BveAssetKind.Model, BveAssetSupportLevel.RecognizedOnly,
            "その他の3Dモデル", "この形式のモデルパーサーと描画処理は未実装です。",
            ".obj", ".fbx", ".3ds", ".dae", ".gltf", ".glb", ".stl", ".b3d");

        Add(result, BveAssetKind.Texture, BveAssetSupportLevel.RuntimePartial,
            "DDSテクスチャ", "DXT1/DXT3/DXT5と無圧縮RGB(A)の先頭ミップをCPU展開し、テキスト .x の材質テクスチャとして適用できます。透明画素は材質のアルファブレンド設定に引き継ぎます。拡張子と中身が違うテクスチャ（.dds名のPNG等）は署名で判定します。DX10 DDS、その他の圧縮形式、下位ミップの完全再現は未対応です。",
            ".dds");
        Add(result, BveAssetKind.Texture, BveAssetSupportLevel.RuntimePartial,
            "TGAテクスチャ", "15/16/24/32bitカラーと8bitグレースケールの無圧縮/RLE形式をRGBA32へ展開できます。16bitカラーの1bitアルファと32bitカラーの8bitアルファに対応します。カラーマップ付き、インターリーブ形式は未対応です。",
            ".tga");
        Add(result, BveAssetKind.Texture, BveAssetSupportLevel.RecognizedOnly,
            "その他のテクスチャ", "拡張子の認識のみです。KTX/KTX2の画素デコードとUnity Texture生成は未実装です。",
            ".ktx", ".ktx2");

        Add(result, BveAssetKind.Image, BveAssetSupportLevel.RuntimePartial,
            "PNG/JPEG/BMP画像", "PNG/JPEGはUnityデコード、BMPは1bit/4bit/8bitパレット（4bitはBI_RGB/RLE4、8bitはBI_RGB/RLE8）、16bit RGB555/ビットフィールドと24/32bit BI_RGB、16/32bit BI_BITFIELDS/BI_ALPHABITFIELDSの画素デコードにより .x の材質テクスチャとして読み込めます。PNGのアルファチャンネルとBMPの明示的なアルファマスクを材質の透過設定に引き継ぎます。汎用画像表示や全BVE画像用途には未対応です。",
            ".png", ".jpg", ".jpeg", ".bmp");
        Add(result, BveAssetKind.Image, BveAssetSupportLevel.RecognizedOnly,
            "その他の画像", "拡張子の認識のみです。BMP/GIF/TIFF/WebPのデコードは未実装です。",
            ".gif", ".tif", ".tiff", ".webp");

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
