using System;
using UnityEngine;

/// <summary>
/// Loads raster texture bytes referenced by text-.x materials.
/// PNG/JPEG use Unity ImageConversion; legacy DXT1/3/5 DDS files are
/// decoded to RGBA32 on the CPU. Only the top DDS mip level is uploaded.
/// </summary>
public static class BveXUnityTextureLoader
{
    private const int MaxEncodedBytes = 32 * 1024 * 1024;
    // Keep CPU-side Color[] expansion bounded for Android memory budgets.
    private const long MaxDecodedPixels = 4194304L;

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
        bool isDds = string.Equals(extension, ".dds", StringComparison.OrdinalIgnoreCase);
        bool isRaster = string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase);
        if (!isDds && !isRaster)
        {
            diagnostic = "対応する画像形式はPNG/JPEG/DDS(DXT1/3/5)です: " + relativePath;
            return false;
        }

        Texture2D candidate = null;
        try
        {
            if (isDds)
            {
                BveDdsTextureInfo info;
                if (!BveDdsTextureHeader.TryRead(bytes, out info))
                {
                    diagnostic = "DDSを読み込めません: " + relativePath + " (" +
                        (info == null ? "ヘッダーが不正です。" : info.Diagnostic) + ")";
                    return false;
                }
                if ((long)info.Width * info.Height > MaxDecodedPixels)
                {
                    diagnostic = "DDSの展開後画像サイズが上限を超えています: " + relativePath;
                    return false;
                }

                Color[] pixels;
                if (!TryDecodeDxtBaseLevel(bytes, info, out pixels, out diagnostic))
                {
                    diagnostic = "DDS画像を展開できません: " + relativePath + " (" + diagnostic + ")";
                    return false;
                }
                candidate = new Texture2D(info.Width, info.Height, TextureFormat.RGBA32, false);
                candidate.SetPixels(pixels);
                candidate.Apply(false, true);
            }
            else
            {
                candidate = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(candidate, bytes, false))
                {
                    diagnostic = "PNG/JPEG画像をデコードできません: " + relativePath;
                    UnityEngine.Object.Destroy(candidate);
                    return false;
                }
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

    private static bool TryDecodeDxtBaseLevel(
        byte[] bytes, BveDdsTextureInfo info,
        out Color[] pixels, out string diagnostic)
    {
        pixels = null;
        diagnostic = string.Empty;
        if (info == null || info.DataOffset < 128 ||
            info.Width <= 0 || info.Height <= 0 ||
            (info.FourCc != "DXT1" && info.FourCc != "DXT3" && info.FourCc != "DXT5"))
        {
            diagnostic = "DDS形式または寸法が未対応です。";
            return false;
        }

        int blockBytes = info.FourCc == "DXT1" ? 8 : 16;
        int blocksWide = (info.Width + 3) / 4;
        int blocksHigh = (info.Height + 3) / 4;
        long required = (long)blocksWide * blocksHigh * blockBytes;
        if (required > bytes.Length - info.DataOffset)
        {
            diagnostic = "先頭ミップマップの圧縮データが不足しています。";
            return false;
        }

        pixels = new Color[info.Width * info.Height];
        int offset = info.DataOffset;
        // Reuse block work buffers; allocating arrays for every 4x4 block
        // creates substantial garbage on large scenery textures.
        Color[] colors = new Color[4];
        byte[] alpha = new byte[16];
        byte[] alphaTable = new byte[8];
        bool hasAlpha = info.FourCc != "DXT1";
        for (int blockY = 0; blockY < blocksHigh; blockY++)
        {
            for (int blockX = 0; blockX < blocksWide; blockX++)
            {
                uint colorIndices;
                if (info.FourCc == "DXT1")
                {
                    DecodeColorBlock(bytes, offset, true, colors, out colorIndices);
                }
                else if (info.FourCc == "DXT3")
                {
                    DecodeDxt3Alpha(bytes, offset, alpha);
                    DecodeColorBlock(bytes, offset + 8, false, colors, out colorIndices);
                }
                else
                {
                    DecodeDxt5Alpha(bytes, offset, alpha, alphaTable);
                    DecodeColorBlock(bytes, offset + 8, false, colors, out colorIndices);
                }

                for (int localY = 0; localY < 4; localY++)
                {
                    for (int localX = 0; localX < 4; localX++)
                    {
                        int x = blockX * 4 + localX;
                        int y = blockY * 4 + localY;
                        if (x >= info.Width || y >= info.Height) continue;
                        int pixelIndex = localY * 4 + localX;
                        int colorIndex = (int)((colorIndices >> (pixelIndex * 2)) & 3u);
                        Color color = colors[colorIndex];
                        if (hasAlpha) color.a = alpha[pixelIndex] / 255f;
                        // DDS rows are top-down; Unity texture pixels are bottom-up.
                        pixels[(info.Height - 1 - y) * info.Width + x] = color;
                    }
                }
                offset += blockBytes;
            }
        }
        return true;
    }

    private static void DecodeColorBlock(
        byte[] bytes, int offset, bool allowTransparent,
        Color[] colors, out uint indices)
    {
        ushort color0 = ReadUInt16(bytes, offset);
        ushort color1 = ReadUInt16(bytes, offset + 2);
        indices = ReadUInt32(bytes, offset + 4);
        Color first = Decode565(color0);
        Color second = Decode565(color1);
        colors[0] = first;
        colors[1] = second;
        if (!allowTransparent || color0 > color1)
        {
            colors[2] = Mix(first, second, 2f / 3f, 1f / 3f, 1f);
            colors[3] = Mix(first, second, 1f / 3f, 2f / 3f, 1f);
        }
        else
        {
            colors[2] = Mix(first, second, 0.5f, 0.5f, 1f);
            colors[3] = new Color(0f, 0f, 0f, 0f);
        }
    }

    private static void DecodeDxt3Alpha(byte[] bytes, int offset, byte[] alpha)
    {
        for (int i = 0; i < 16; i++)
        {
            int packed = bytes[offset + (i >> 1)];
            int nibble = (i & 1) == 0 ? packed & 15 : (packed >> 4) & 15;
            alpha[i] = (byte)(nibble * 17);
        }
    }

    private static void DecodeDxt5Alpha(
        byte[] bytes, int offset, byte[] alpha, byte[] table)
    {
        int a0 = bytes[offset];
        int a1 = bytes[offset + 1];
        table[0] = (byte)a0;
        table[1] = (byte)a1;
        if (a0 > a1)
        {
            for (int i = 1; i <= 6; i++)
                table[i + 1] = (byte)(((7 - i) * a0 + i * a1) / 7);
        }
        else
        {
            for (int i = 1; i <= 4; i++)
                table[i + 1] = (byte)(((5 - i) * a0 + i * a1) / 5);
            table[6] = 0;
            table[7] = 255;
        }

        ulong packed = 0;
        for (int i = 0; i < 6; i++)
            packed |= (ulong)bytes[offset + 2 + i] << (8 * i);
        for (int i = 0; i < 16; i++)
            alpha[i] = table[(int)((packed >> (3 * i)) & 7UL)];
    }

    private static Color Decode565(ushort value)
    {
        float r = ((value >> 11) & 31) / 31f;
        float g = ((value >> 5) & 63) / 63f;
        float b = (value & 31) / 31f;
        return new Color(r, g, b, 1f);
    }

    private static Color Mix(Color a, Color b, float weightA, float weightB, float alpha)
    {
        return new Color(
            a.r * weightA + b.r * weightB,
            a.g * weightA + b.g * weightB,
            a.b * weightA + b.b * weightB,
            alpha);
    }

    private static ushort ReadUInt16(byte[] bytes, int offset)
    {
        return (ushort)(bytes[offset] | (bytes[offset + 1] << 8));
    }

    private static uint ReadUInt32(byte[] bytes, int offset)
    {
        return (uint)(bytes[offset] |
            (bytes[offset + 1] << 8) |
            (bytes[offset + 2] << 16) |
            (bytes[offset + 3] << 24));
    }
}
