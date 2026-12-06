using System;
using UnityEngine;

/// <summary>
/// Loads raster texture bytes referenced by text-.x materials.
/// Unity's built-in ImageConversion path is used for PNG and JPEG only.
/// DDS and other formats remain explicitly unsupported.
/// </summary>
public static class BveXUnityTextureLoader
{
    private const int MaxEncodedBytes = 32 * 1024 * 1024;

    public static bool TryLoad(string relativePath, byte[] bytes,
        out Texture2D texture, out string diagnostic)
    {
        texture = null;
        diagnostic = string.Empty;
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            diagnostic = "テクスチャの相対パスが空です。";
            return false;
        }
        if (bytes == null || bytes.Length == 0)
        {
            diagnostic = "テクスチャファイルが空です: " + relativePath;
            return false;
        }
        if (bytes.Length > MaxEncodedBytes)
        {
            diagnostic = "テクスチャファイルが上限サイズを超えています: " + relativePath;
            return false;
        }

        string extension = System.IO.Path.GetExtension(relativePath);
        if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
        {
            diagnostic = "対応する画像形式はPNG/JPEGのみです: " + relativePath;
            return false;
        }

        Texture2D candidate = null;
        try
        {
            candidate = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(candidate, bytes, false))
            {
                diagnostic = "PNG/JPEG画像をデコードできません: " + relativePath;
                UnityEngine.Object.Destroy(candidate);
                return false;
            }
            candidate.name = System.IO.Path.GetFileName(relativePath);
            candidate.wrapMode = TextureWrapMode.Repeat;
            candidate.filterMode = FilterMode.Bilinear;
            texture = candidate;
            return true;
        }
        catch (Exception ex)
        {
            if (candidate != null)
                UnityEngine.Object.Destroy(candidate);
            diagnostic = "テクスチャ読み込みに失敗しました: " +
                relativePath + " (" + ex.Message + ")";
            return false;
        }
    }
}
