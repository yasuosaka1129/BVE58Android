using System;
using UnityEngine;

/// <summary>
/// Loads raster texture bytes referenced by DirectX .x materials.
/// PNG/JPEG use Unity ImageConversion; BMP, TGA and DDS (DXT1/3/5 and
/// uncompressed RGB(A)) pixels are decoded to RGBA32. TGA supports
/// 15/16/24/32-bit colour and 8-bit grayscale. The format is sniffed from
/// the file signature when one exists, because BVE texture packs ship e.g.
/// PNG data under a .dds name; the extension only breaks the tie for
/// signature-less formats such as TGA.
/// Decoded RGBA is uploaded with SetPixels32, never LoadRawTextureData:
/// the textures are created with a mip chain, and LoadRawTextureData
/// requires bytes for every mip level, so passing only the base level
/// throws on device and every DDS/BMP/TGA scenery texture silently
/// failed, leaving white untextured silhouettes (2026-12-22).

/// </summary>
public static class BveXUnityTextureLoader
{
    private const int MaxEncodedBytes = 32 * 1024 * 1024;
    // Keep CPU-side Color[] expansion bounded for Android memory budgets.
    private const long MaxDecodedPixels = 4194304L;

    public static bool TryLoad(string relativePath, byte[] bytes,
        out Texture2D texture, out string diagnostic)
    {
        bool ignoredTransparency;
        return TryLoad(relativePath, bytes, out texture,
            out ignoredTransparency, out diagnostic);
    }

    /// <summary>
    /// Loads a texture that stays CPU-readable so the caller can inspect
    /// or rewrite pixels (Panel2 transparent-colour keying). The default
    /// path uploads with makeNoLongerReadable and GetPixels() then throws.
    /// </summary>
    public static bool TryLoadReadable(string relativePath, byte[] bytes,
        out Texture2D texture, out string diagnostic)
    {
        bool ignoredTransparency;
        return TryLoad(relativePath, bytes, true, out texture,
            out ignoredTransparency, out diagnostic);
    }

    /// <summary>
    /// Loads a texture and reports whether its decoded pixels include
    /// transparency. This metadata is used to select a transparent material
    /// render path; alpha bytes must not be silently left on an opaque shader.
    /// </summary>
    public static bool TryLoad(string relativePath, byte[] bytes,
        out Texture2D texture, out bool hasTransparency, out string diagnostic)
    {
        return TryLoad(relativePath, bytes, false, out texture,
            out hasTransparency, out diagnostic);
    }

    private static bool TryLoad(string relativePath, byte[] bytes,
        bool keepReadable,
        out Texture2D texture, out bool hasTransparency, out string diagnostic)
    {
        texture = null;
        hasTransparency = false;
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
        bool isBmp = string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase);
        bool isTga = string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase);
        bool isRaster = string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase);
        if (!isDds && !isBmp && !isTga && !isRaster)
        {
            diagnostic = "対応する画像形式はPNG/JPEG/BMP/TGA/DDS(DXT1/3/5・無圧縮RGB)です: " + relativePath;
            return false;
        }

        // BVE packs do not always name textures after their real format
        // (the Hankyu pack stores 244 PNG images as ".dds"), and DirectX
        // loads them by content. Trust a recognised signature over the
        // extension; TGA has no signature and keeps the extension.
        if (HasPngSignature(bytes) || HasJpegSignature(bytes))
        {
            isRaster = true;
            isDds = isBmp = isTga = false;
        }
        else if (HasDdsSignature(bytes))
        {
            isDds = true;
            isBmp = isTga = isRaster = false;
        }
        else if (HasBmpSignature(bytes))
        {
            isBmp = true;
            isDds = isTga = isRaster = false;
        }

        Texture2D candidate = null;
        try
        {
            if (isBmp)
            {
                int width, height;
                byte[] rgbaPixels;
                if (!TryDecodeBmp(bytes, out width, out height,
                    out rgbaPixels, out hasTransparency, out diagnostic))
                {
                    diagnostic = "BMP画像を展開できません: " + relativePath + " (" + diagnostic + ")";
                    return false;
                }
                candidate = new Texture2D(width, height, TextureFormat.RGBA32, true);
                UploadRgba(candidate, rgbaPixels);
                candidate.Apply(true, !keepReadable);
            }
            else if (isTga)
            {
                int width, height;
                byte[] rgbaPixels;
                if (!TryDecodeTga(bytes, out width, out height,
                    out rgbaPixels, out hasTransparency, out diagnostic))
                {
                    diagnostic = "TGA画像を展開できません: " + relativePath + " (" + diagnostic + ")";
                    return false;
                }
                candidate = new Texture2D(width, height, TextureFormat.RGBA32, true);
                UploadRgba(candidate, rgbaPixels);
                candidate.Apply(true, !keepReadable);
            }
            else if (isDds)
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

                byte[] rgbaPixels;
                bool decoded = info.IsUncompressedRgb
                    ? TryDecodeUncompressedDdsBaseLevel(bytes, info,
                        out rgbaPixels, out hasTransparency, out diagnostic)
                    : TryDecodeDxtBaseLevel(bytes, info, out rgbaPixels,
                        out hasTransparency, out diagnostic);
                if (!decoded)
                {
                    diagnostic = "DDS画像を展開できません: " + relativePath + " (" + diagnostic + ")";
                    return false;
                }
                candidate = new Texture2D(info.Width, info.Height, TextureFormat.RGBA32, true);
                UploadRgba(candidate, rgbaPixels);
                candidate.Apply(true, !keepReadable);
            }
            else
            {
                candidate = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!ImageConversion.LoadImage(candidate, bytes, false))
                {
                    diagnostic = "PNG/JPEG画像をデコードできません: " + relativePath;
                    UnityEngine.Object.Destroy(candidate);
                    return false;
                }
                // PNG colour types 4/6 carry alpha directly; indexed PNG may
                // carry it through a tRNS chunk. JPEG has no alpha channel.
                hasTransparency = IsPngWithAlpha(bytes);
                // Build the mip chain after LoadImage resizes the texture.
                // This substantially reduces distant-scene texture aliasing.
                candidate.Apply(true, !keepReadable);
            }

            candidate.name = System.IO.Path.GetFileName(relativePath);
            candidate.wrapMode = TextureWrapMode.Repeat;
            candidate.filterMode = FilterMode.Trilinear;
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

    // Canonical CPU->GPU upload. SetPixelData<byte[]> compiled but left
    // scenery textures white on device; SetPixels32 is the documented
    // RGBA32 path and cannot silently mismatch the texture format.
    private static void UploadRgba(Texture2D texture, byte[] rgbaPixels)
    {
        int count = rgbaPixels.Length / 4;
        var pixels = new Color32[count];
        for (int i = 0; i < count; i++)
            pixels[i] = new Color32(
                rgbaPixels[i * 4], rgbaPixels[i * 4 + 1],
                rgbaPixels[i * 4 + 2], rgbaPixels[i * 4 + 3]);
        texture.SetPixels32(pixels);
    }

    private static bool TryDecodeTga(
        byte[] bytes,
        out int width,
        out int height,
        out byte[] rgbaPixels,
        out bool hasTransparency,
        out string diagnostic)
    {
        width = 0;
        height = 0;
        rgbaPixels = null;
        hasTransparency = false;
        diagnostic = string.Empty;

        if (bytes == null || bytes.Length < 18)
        {
            diagnostic = "TGAヘッダーが18バイト未満です。";
            return false;
        }

        int idLength = bytes[0];
        int colourMapType = bytes[1];
        int imageType = bytes[2];
        width = bytes[12] | (bytes[13] << 8);
        height = bytes[14] | (bytes[15] << 8);
        int pixelDepth = bytes[16];
        byte descriptor = bytes[17];
        bool trueColour = imageType == 2 || imageType == 10;
        bool grayscale = imageType == 3 || imageType == 11;
        bool runLengthEncoded = imageType == 10 || imageType == 11;

        if (colourMapType != 0)
        {
            diagnostic = "カラーマップ付きTGAは未対応です。";
            return false;
        }
        if (!trueColour && !grayscale)
        {
            diagnostic = "対応するTGA画像タイプは2/3/10/11です。";
            return false;
        }
        if (width <= 0 || height <= 0 ||
            (long)width * height > MaxDecodedPixels)
        {
            diagnostic = "TGAの画像寸法が不正、または展開サイズ上限を超えています。";
            return false;
        }
        if ((descriptor & 0xc0) != 0)
        {
            diagnostic = "インターリーブされたTGA画像は未対応です。";
            return false;
        }

        int bytesPerPixel;
        if (trueColour && (pixelDepth == 15 || pixelDepth == 16))
            bytesPerPixel = 2;
        else if (trueColour && (pixelDepth == 24 || pixelDepth == 32))
            bytesPerPixel = pixelDepth / 8;
        else if (grayscale && pixelDepth == 8)
            bytesPerPixel = 1;
        else
        {
            diagnostic = "対応するTGA画素形式は15/16/24/32bitカラーまたは8bitグレースケールです。";
            return false;
        }

        int alphaBits = descriptor & 0x0f;
        bool hasAlphaChannel = trueColour &&
            (pixelDepth == 16 && alphaBits == 1 ||
             pixelDepth == 32 && alphaBits == 8);
        if ((!trueColour || pixelDepth == 15 || pixelDepth == 24) &&
                alphaBits != 0 ||
            trueColour && pixelDepth == 16 && alphaBits != 0 && alphaBits != 1 ||
            trueColour && pixelDepth == 32 && alphaBits != 0 && alphaBits != 8)
        {
            diagnostic = "TGAの画素形式とアルファ属性ビット数が一致しません。";
            return false;
        }

        int dataOffset = 18 + idLength;
        if (dataOffset < 18 || dataOffset > bytes.Length)
        {
            diagnostic = "TGAの画像ID領域がファイル範囲外です。";
            return false;
        }

        int pixelCount = checked(width * height);
        rgbaPixels = new byte[checked(pixelCount * 4)];
        int decodedPixels = 0;
        int position = dataOffset;

        while (decodedPixels < pixelCount)
        {
            int packetCount = 1;
            bool runPacket = false;
            if (runLengthEncoded)
            {
                if (position >= bytes.Length)
                {
                    diagnostic = "TGAのRLEパケットヘッダーが途中で切れています。";
                    rgbaPixels = null;
                    return false;
                }
                byte packetHeader = bytes[position++];
                packetCount = (packetHeader & 0x7f) + 1;
                runPacket = (packetHeader & 0x80) != 0;
                if (packetCount > pixelCount - decodedPixels)
                {
                    diagnostic = "TGAのRLEパケットが画像の画素数を超えています。";
                    rgbaPixels = null;
                    return false;
                }
            }
            else
            {
                packetCount = pixelCount - decodedPixels;
            }

            if (runPacket)
            {
                byte red, green, blue, alpha;
                if (!TryReadTgaPixel(bytes, ref position, bytesPerPixel,
                    grayscale, hasAlphaChannel, out red, out green,
                    out blue, out alpha))
                {
                    diagnostic = "TGAのRLE画素データが途中で切れています。";
                    rgbaPixels = null;
                    return false;
                }
                if (alpha < 255) hasTransparency = true;
                for (int i = 0; i < packetCount; i++)
                    WriteTgaPixel(rgbaPixels, decodedPixels++, width, height,
                        descriptor, red, green, blue, alpha);
            }
            else
            {
                for (int i = 0; i < packetCount; i++)
                {
                    byte red, green, blue, alpha;
                    if (!TryReadTgaPixel(bytes, ref position, bytesPerPixel,
                        grayscale, hasAlphaChannel, out red, out green,
                        out blue, out alpha))
                    {
                        diagnostic = "TGAの画素データが途中で切れています。";
                        rgbaPixels = null;
                        return false;
                    }
                    if (alpha < 255) hasTransparency = true;
                    WriteTgaPixel(rgbaPixels, decodedPixels++, width, height,
                        descriptor, red, green, blue, alpha);
                }
            }
        }

        return true;
    }

    private static bool TryReadTgaPixel(
        byte[] bytes,
        ref int position,
        int bytesPerPixel,
        bool grayscale,
        bool hasAlphaChannel,
        out byte red,
        out byte green,
        out byte blue,
        out byte alpha)
    {
        red = green = blue = 0;
        alpha = 255;
        if (position < 0 || position > bytes.Length - bytesPerPixel)
            return false;

        if (grayscale)
        {
            red = green = blue = bytes[position++];
            return true;
        }

        if (bytesPerPixel == 2)
        {
            ushort packed = (ushort)(bytes[position] |
                (bytes[position + 1] << 8));
            position += 2;
            blue = (byte)((((packed & 0x001f) * 255) + 15) / 31);
            green = (byte)(((((packed >> 5) & 0x001f) * 255) + 15) / 31);
            red = (byte)(((((packed >> 10) & 0x001f) * 255) + 15) / 31);
            alpha = hasAlphaChannel && (packed & 0x8000) == 0
                ? (byte)0 : (byte)255;
            return true;
        }

        blue = bytes[position++];
        green = bytes[position++];
        red = bytes[position++];
        if (bytesPerPixel == 4)
        {
            byte sourceAlpha = bytes[position++];
            alpha = hasAlphaChannel ? sourceAlpha : (byte)255;
        }
        return true;
    }

    private static void WriteTgaPixel(
        byte[] rgbaPixels,
        int sourcePixelIndex,
        int width,
        int height,
        byte descriptor,
        byte red,
        byte green,
        byte blue,
        byte alpha)
    {
        int sourceX = sourcePixelIndex % width;
        int sourceY = sourcePixelIndex / width;
        bool rightOrigin = (descriptor & 0x10) != 0;
        bool topOrigin = (descriptor & 0x20) != 0;
        int destinationX = rightOrigin ? width - 1 - sourceX : sourceX;
        // Unity raw texture data is bottom-row first.
        int destinationY = topOrigin ? height - 1 - sourceY : sourceY;
        int destination = (destinationY * width + destinationX) * 4;
        rgbaPixels[destination] = red;
        rgbaPixels[destination + 1] = green;
        rgbaPixels[destination + 2] = blue;
        rgbaPixels[destination + 3] = alpha;
    }

    private static bool TryDecodeBmp(
        byte[] bytes, out int width, out int height,
        out byte[] rgbaPixels, out bool hasTransparency,
        out string diagnostic)
    {
        width = 0;
        height = 0;
        rgbaPixels = null;
        hasTransparency = false;
        diagnostic = string.Empty;
        if (bytes == null || bytes.Length < 54 ||
            bytes[0] != (byte)'B' || bytes[1] != (byte)'M')
        {
            diagnostic = "BMPヘッダーがありません。";
            return false;
        }

        uint pixelOffset = ReadBmpUInt32(bytes, 10);
        uint dibSize = ReadBmpUInt32(bytes, 14);
        int signedWidth = unchecked((int)ReadBmpUInt32(bytes, 18));
        int signedHeight = unchecked((int)ReadBmpUInt32(bytes, 22));
        ushort planes = ReadBmpUInt16(bytes, 26);
        ushort bitsPerPixel = ReadBmpUInt16(bytes, 28);
        uint compression = ReadBmpUInt32(bytes, 30);
        bool useBitfields = compression == 3u || compression == 6u;
        bool useIndexed1 = bitsPerPixel == 1 && compression == 0u;
        bool useRle8 = bitsPerPixel == 8 && compression == 1u;
        bool useRle4 = bitsPerPixel == 4 && compression == 2u;
        bool useIndexed4 = bitsPerPixel == 4 && (compression == 0u || useRle4);
        bool useIndexed8 = bitsPerPixel == 8 && (compression == 0u || useRle8);
        bool useRgb555 = bitsPerPixel == 16 && compression == 0u;
        bool useMasks = useBitfields || useRgb555;
        if (dibSize < 40 || 14L + dibSize > bytes.Length ||
            signedWidth <= 0 || signedHeight == 0 ||
            signedHeight == int.MinValue || planes != 1 ||
            (bitsPerPixel != 1 && bitsPerPixel != 4 && bitsPerPixel != 8 && bitsPerPixel != 16 && bitsPerPixel != 24 && bitsPerPixel != 32) ||
            (compression != 0 && !useRle8 && !useRle4 && !(useBitfields &&
                (bitsPerPixel == 16 || bitsPerPixel == 32))) ||
            ((useRle8 || useRle4) && signedHeight < 0))
        {
            diagnostic = "対応するBMPは1bit/4bit/8bitパレット（4bitはRLE4、8bitはRLE8対応）、16bit RGB555/ビットフィールド、24/32bit無圧縮、または16/32bit BI_BITFIELDS/BI_ALPHABITFIELDS形式です。";
            return false;
        }

        uint redMask = 0;
        uint greenMask = 0;
        uint blueMask = 0;
        uint alphaMask = 0;
        long minimumPixelOffset = 14L + dibSize;
        uint[] palette = null;
        if (useIndexed1 || useIndexed8 || useIndexed4)
        {
            uint declaredColors = ReadBmpUInt32(bytes, 46);
            uint defaultPaletteCount = useIndexed1 ? 2u : useIndexed4 ? 16u : 256u;
            uint maximumPaletteCount = defaultPaletteCount;
            uint paletteCount = declaredColors == 0 ? defaultPaletteCount : declaredColors;
            if (paletteCount == 0 || paletteCount > maximumPaletteCount)
            {
                diagnostic = "BMPのインデックスカラーパレット数が不正です。";
                return false;
            }
            long paletteEnd = minimumPixelOffset + paletteCount * 4L;
            if (paletteEnd > bytes.Length || pixelOffset < paletteEnd)
            {
                diagnostic = "BMPのインデックスカラーパレットが不足、またはピクセル位置より後ろにあります。";
                return false;
            }
            palette = new uint[(int)paletteCount];
            for (int paletteIndex = 0; paletteIndex < palette.Length; paletteIndex++)
            {
                int entry = (int)minimumPixelOffset + paletteIndex * 4;
                // The fourth palette byte is reserved by BI_RGB, not alpha.
                palette[paletteIndex] = (uint)(
                    bytes[entry + 2] |
                    (bytes[entry + 1] << 8) |
                    (bytes[entry] << 16));
            }
            minimumPixelOffset = paletteEnd;
        }
        if (useRgb555)
        {
            // BI_RGB 16-bit pixels are conventionally 5-5-5 with the high
            // bit unused. Treat that bit as reserved, never as alpha.
            redMask = 0x7c00u;
            greenMask = 0x03e0u;
            blueMask = 0x001fu;
        }
        if (useBitfields)
        {
            long maskOffset;
            if (dibSize == 40)
            {
                // BITMAPINFOHEADER stores masks immediately after its header.
                maskOffset = 54;
                int maskCount = compression == 6u ? 4 : 3;
                minimumPixelOffset = Math.Max(minimumPixelOffset,
                    maskOffset + maskCount * 4L);
            }
            else if (dibSize >= 52)
            {
                // V2/V3/V4/V5 headers embed RGB masks at the end of
                // BITMAPINFOHEADER; V3 and later may also contain alpha.
                maskOffset = 54;
            }
            else
            {
                diagnostic = "BMPのビットマスクを持つDIBヘッダーサイズが未対応です。";
                return false;
            }

            long requiredMaskBytes = dibSize == 40 && compression == 6u ? 16L : 12L;
            if (maskOffset + requiredMaskBytes > bytes.Length)
            {
                diagnostic = "BMPのRGB/アルファビットマスクが途中で切れています。";
                return false;
            }
            redMask = ReadBmpUInt32(bytes, (int)maskOffset);
            greenMask = ReadBmpUInt32(bytes, (int)maskOffset + 4);
            blueMask = ReadBmpUInt32(bytes, (int)maskOffset + 8);

            if (dibSize >= 56)
            {
                alphaMask = ReadBmpUInt32(bytes, (int)maskOffset + 12);
            }
            else if (dibSize == 40 && compression == 6u)
            {
                alphaMask = ReadBmpUInt32(bytes, (int)maskOffset + 12);
            }
            else if (dibSize >= 52 && compression == 6u)
            {
                // Some encoders append the fourth mask when using a
                // 52-byte header that has no embedded alpha-mask field.
                long externalAlphaOffset = 14L + dibSize;
                if (externalAlphaOffset + 4 > bytes.Length)
                {
                    diagnostic = "BMPのアルファビットマスクが途中で切れています。";
                    return false;
                }
                alphaMask = ReadBmpUInt32(bytes, (int)externalAlphaOffset);
                minimumPixelOffset = Math.Max(minimumPixelOffset,
                    externalAlphaOffset + 4);
            }

            if (!IsValidBmpChannelMask(redMask) ||
                !IsValidBmpChannelMask(greenMask) ||
                !IsValidBmpChannelMask(blueMask) ||
                (alphaMask != 0 && !IsValidBmpChannelMask(alphaMask)) ||
                (redMask & greenMask) != 0 ||
                (redMask & blueMask) != 0 ||
                (greenMask & blueMask) != 0 ||
                (alphaMask & (redMask | greenMask | blueMask)) != 0 ||
                (bitsPerPixel == 16 &&
                    ((redMask | greenMask | blueMask | alphaMask) & 0xffff0000u) != 0))
            {
                diagnostic = "BMPのRGB/アルファビットマスクが不正、重複、または非連続です。";
                return false;
            }
        }

        width = signedWidth;
        height = Math.Abs(signedHeight);
        if ((long)width * height > MaxDecodedPixels)
        {
            diagnostic = "BMPの展開後画像サイズが上限を超えています。";
            return false;
        }
        long bitsPerRow = (long)width * bitsPerPixel;
        long rowStride = ((bitsPerRow + 31L) / 32L) * 4L;
        long requiredBytes = rowStride * height;
        uint declaredImageSize = ReadBmpUInt32(bytes, 34);
        long pixelDataEnd = bytes.Length;
        if ((useRle8 || useRle4) && declaredImageSize != 0)
        {
            pixelDataEnd = (long)pixelOffset + declaredImageSize;
            if (pixelDataEnd > bytes.Length)
            {
                diagnostic = "BMPの圧縮ピクセルデータサイズがファイル末尾を超えています。";
                return false;
            }
        }
        if (pixelOffset < minimumPixelOffset ||
            pixelOffset > (uint)bytes.Length ||
            (!(useRle8 || useRle4) && requiredBytes > bytes.Length - (long)pixelOffset))
        {
            diagnostic = "BMPのピクセルデータが途中で切れています。";
            return false;
        }

        byte[] rleIndices = null;
        if (useRle8 && !TryDecodeBmpRle8(
            bytes, (int)pixelOffset, (int)pixelDataEnd, width, height, palette.Length,
            out rleIndices, out diagnostic))
        {
            return false;
        }
        if (useRle4 && !TryDecodeBmpRle4(
            bytes, (int)pixelOffset, (int)pixelDataEnd, width, height, palette.Length,
            out rleIndices, out diagnostic))
        {
            return false;
        }

        rgbaPixels = new byte[checked(width * height * 4)];
        int bytesPerPixel = bitsPerPixel / 8;
        for (int sourceY = 0; sourceY < height; sourceY++)
        {
            int destinationY = signedHeight > 0
                ? sourceY : height - 1 - sourceY;
            long rowStart = pixelOffset + rowStride * sourceY;
            for (int x = 0; x < width; x++)
            {
                int pixel = (useRle8 || useRle4) ? 0 : (int)(rowStart +
                    (useIndexed1 ? x / 8L : useIndexed4 ? x / 2L : (long)x * bytesPerPixel));
                int destination = (destinationY * width + x) * 4;
                byte alpha = 255;
                if (useIndexed1 || useIndexed8 || useIndexed4)
                {
                    uint paletteIndex = (useRle8 || useRle4)
                        ? rleIndices[destinationY * width + x]
                        : useIndexed1
                            ? (uint)((bytes[pixel] >> (7 - (x & 7))) & 1)
                            : useIndexed4
                                ? (uint)((x & 1) == 0 ? bytes[pixel] >> 4 : bytes[pixel] & 0x0f)
                                : bytes[pixel];
                    if (paletteIndex >= (uint)palette.Length)
                    {
                        diagnostic = "BMPのピクセルが範囲外のパレット番号を参照しています。";
                        rgbaPixels = null;
                        width = 0;
                        height = 0;
                        return false;
                    }
                    uint color = palette[paletteIndex];
                    rgbaPixels[destination] = (byte)(color & 0xffu);
                    rgbaPixels[destination + 1] = (byte)((color >> 8) & 0xffu);
                    rgbaPixels[destination + 2] = (byte)((color >> 16) & 0xffu);
                }
                else if (useMasks)
                {
                    uint packed = bitsPerPixel == 16
                        ? ReadBmpUInt16(bytes, pixel)
                        : ReadBmpUInt32(bytes, pixel);
                    rgbaPixels[destination] = ExtractBmpChannel(packed, redMask);
                    rgbaPixels[destination + 1] = ExtractBmpChannel(packed, greenMask);
                    rgbaPixels[destination + 2] = ExtractBmpChannel(packed, blueMask);
                    if (alphaMask != 0)
                        alpha = ExtractBmpChannel(packed, alphaMask);
                }
                else
                {
                    rgbaPixels[destination] = bytes[pixel + 2];
                    rgbaPixels[destination + 1] = bytes[pixel + 1];
                    rgbaPixels[destination + 2] = bytes[pixel];
                    // BI_RGB's fourth byte is reserved in common 32-bit BMPs.
                }
                rgbaPixels[destination + 3] = alpha;
                if (alpha < 255) hasTransparency = true;
            }
        }
        return true;
    }

    private static bool TryDecodeBmpRle8(
        byte[] bytes, int offset, int dataEnd, int width, int height, int paletteCount,
        out byte[] indices, out string diagnostic)
    {
        indices = null;
        diagnostic = string.Empty;
        if (bytes == null || offset < 0 || dataEnd < offset || dataEnd > bytes.Length ||
            width <= 0 || height <= 0 || paletteCount <= 0 || paletteCount > 256)
        {
            diagnostic = "BMP RLE8 の入力範囲が不正です。";
            return false;
        }

        byte[] decoded = new byte[checked(width * height)];
        int cursor = offset;
        int x = 0;
        int y = 0;
        bool ended = false;
        while (cursor < dataEnd && !ended)
        {
            if (cursor + 2 > dataEnd)
            {
                diagnostic = "BMP RLE8 のランヘッダーが途中で切れています。";
                return false;
            }
            int count = bytes[cursor++];
            int value = bytes[cursor++];
            if (count != 0)
            {
                if (y >= height || x > width - count || value >= paletteCount)
                {
                    diagnostic = "BMP RLE8 の連続ランが画像範囲またはパレット範囲外です。";
                    return false;
                }
                for (int i = 0; i < count; i++)
                    decoded[y * width + x++] = (byte)value;
                continue;
            }

            if (value == 0) // End of line
            {
                if (y >= height)
                {
                    diagnostic = "BMP RLE8 の行終端が画像範囲外です。";
                    return false;
                }
                x = 0;
                y++;
            }
            else if (value == 1) // End of bitmap
            {
                ended = true;
            }
            else if (value == 2) // Delta
            {
                if (cursor + 2 > dataEnd)
                {
                    diagnostic = "BMP RLE8 の delta 指定が途中で切れています。";
                    return false;
                }
                int dx = bytes[cursor++];
                int dy = bytes[cursor++];
                if (x > width - dx || y > height - 1 - dy)
                {
                    diagnostic = "BMP RLE8 の delta が画像範囲外です。";
                    return false;
                }
                x += dx;
                y += dy;
            }
            else // Absolute mode; value is the number of literal pixels.
            {
                int literalCount = value;
                int paddedCount = literalCount + (literalCount & 1);
                if (y >= height || x > width - literalCount ||
                    cursor + paddedCount > dataEnd)
                {
                    diagnostic = "BMP RLE8 の絶対ランが画像範囲外、または途中で切れています。";
                    return false;
                }
                for (int i = 0; i < literalCount; i++)
                {
                    int paletteIndex = bytes[cursor++];
                    if (paletteIndex >= paletteCount)
                    {
                        diagnostic = "BMP RLE8 の絶対ランが範囲外のパレット番号を参照しています。";
                        return false;
                    }
                    decoded[y * width + x++] = (byte)paletteIndex;
                }
                if ((literalCount & 1) != 0) cursor++;
            }
        }

        if (!ended)
        {
            diagnostic = "BMP RLE8 のビットマップ終端コードがありません。";
            return false;
        }
        indices = decoded;
        return true;
    }

    private static bool TryDecodeBmpRle4(
        byte[] bytes, int offset, int dataEnd, int width, int height, int paletteCount,
        out byte[] indices, out string diagnostic)
    {
        indices = null;
        diagnostic = string.Empty;
        if (bytes == null || offset < 0 || dataEnd < offset || dataEnd > bytes.Length ||
            width <= 0 || height <= 0 || paletteCount <= 0 || paletteCount > 16)
        {
            diagnostic = "BMP RLE4 の入力範囲が不正です。";
            return false;
        }

        byte[] decoded = new byte[checked(width * height)];
        int cursor = offset;
        int x = 0;
        int y = 0;
        bool ended = false;
        while (cursor < dataEnd && !ended)
        {
            if (cursor + 2 > dataEnd)
            {
                diagnostic = "BMP RLE4 のランヘッダーが途中で切れています。";
                return false;
            }

            int count = bytes[cursor++];
            int value = bytes[cursor++];
            if (count != 0)
            {
                if (y >= height || x > width - count)
                {
                    diagnostic = "BMP RLE4 の連続ランが画像範囲外です。";
                    return false;
                }
                int high = (value >> 4) & 0x0f;
                int low = value & 0x0f;
                for (int i = 0; i < count; i++)
                {
                    int paletteIndex = (i & 1) == 0 ? high : low;
                    if (paletteIndex >= paletteCount)
                    {
                        diagnostic = "BMP RLE4 の連続ランが範囲外のパレット番号を参照しています。";
                        return false;
                    }
                    decoded[y * width + x++] = (byte)paletteIndex;
                }
                continue;
            }

            if (value == 0) // End of line
            {
                if (y >= height)
                {
                    diagnostic = "BMP RLE4 の行終端が画像範囲外です。";
                    return false;
                }
                x = 0;
                y++;
            }
            else if (value == 1) // End of bitmap
            {
                ended = true;
            }
            else if (value == 2) // Delta
            {
                if (cursor + 2 > dataEnd)
                {
                    diagnostic = "BMP RLE4 の delta 指定が途中で切れています。";
                    return false;
                }
                int dx = bytes[cursor++];
                int dy = bytes[cursor++];
                if (x > width - dx || y > height - 1 - dy)
                {
                    diagnostic = "BMP RLE4 の delta が画像範囲外です。";
                    return false;
                }
                x += dx;
                y += dy;
            }
            else // Absolute mode: value is the number of literal pixels.
            {
                int literalCount = value;
                int packedBytes = (literalCount + 1) / 2;
                int paddedBytes = packedBytes + (packedBytes & 1);
                if (y >= height || x > width - literalCount ||
                    cursor + paddedBytes > dataEnd)
                {
                    diagnostic = "BMP RLE4 の絶対ランが画像範囲外、または途中で切れています。";
                    return false;
                }

                for (int i = 0; i < literalCount; i++)
                {
                    int packed = bytes[cursor + i / 2];
                    int paletteIndex = (i & 1) == 0
                        ? (packed >> 4) & 0x0f : packed & 0x0f;
                    if (paletteIndex >= paletteCount)
                    {
                        diagnostic = "BMP RLE4 の絶対ランが範囲外のパレット番号を参照しています。";
                        return false;
                    }
                    decoded[y * width + x++] = (byte)paletteIndex;
                }
                cursor += paddedBytes;
            }
        }

        if (!ended)
        {
            diagnostic = "BMP RLE4 のビットマップ終端コードがありません。";
            return false;
        }
        indices = decoded;
        return true;
    }

    private static bool IsValidBmpChannelMask(uint mask)
    {
        if (mask == 0) return false;
        while ((mask & 1u) == 0u) mask >>= 1;
        // A contiguous run of set bits has the form 2^n - 1.
        return (mask & unchecked(mask + 1u)) == 0u;
    }

    private static byte ExtractBmpChannel(uint packed, uint mask)
    {
        if (mask == 0) return 255;
        int shift = 0;
        while (((mask >> shift) & 1u) == 0u) shift++;
        uint maximum = mask >> shift;
        uint value = (packed & mask) >> shift;
        return (byte)(((ulong)value * 255UL + maximum / 2u) / maximum);
    }

    private static ushort ReadBmpUInt16(byte[] bytes, int offset)
    {
        return (ushort)(bytes[offset] | (bytes[offset + 1] << 8));
    }

    private static uint ReadBmpUInt32(byte[] bytes, int offset)
    {
        return (uint)(bytes[offset] |
            (bytes[offset + 1] << 8) |
            (bytes[offset + 2] << 16) |
            (bytes[offset + 3] << 24));
    }

    private static bool HasPngSignature(byte[] bytes)
    {
        return bytes != null && bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 &&
            bytes[2] == 0x4e && bytes[3] == 0x47 &&
            bytes[4] == 0x0d && bytes[5] == 0x0a &&
            bytes[6] == 0x1a && bytes[7] == 0x0a;
    }

    private static bool HasJpegSignature(byte[] bytes)
    {
        return bytes != null && bytes.Length >= 3 &&
            bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff;
    }

    private static bool HasDdsSignature(byte[] bytes)
    {
        return bytes != null && bytes.Length >= 4 &&
            bytes[0] == (byte)'D' && bytes[1] == (byte)'D' &&
            bytes[2] == (byte)'S' && bytes[3] == (byte)' ';
    }

    private static bool HasBmpSignature(byte[] bytes)
    {
        // "BM" alone is weak (a TGA header could start with those bytes),
        // so also require the reserved fields to be zero and a plausible
        // DIB header size, as every BMP writer produces.
        if (bytes == null || bytes.Length < 54 ||
            bytes[0] != (byte)'B' || bytes[1] != (byte)'M' ||
            bytes[6] != 0 || bytes[7] != 0 ||
            bytes[8] != 0 || bytes[9] != 0)
            return false;
        uint dibSize = ReadBmpUInt32(bytes, 14);
        return dibSize >= 40 && 14L + dibSize <= bytes.Length;
    }

    private static bool IsPngWithAlpha(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 26 || !HasPngSignature(bytes))
            return false;

        // IHDR colour type 4 = grayscale+alpha, 6 = RGBA.
        byte colourType = bytes[25];
        if (colourType == 4 || colourType == 6) return true;

        // Indexed-colour PNG stores optional transparency in a tRNS chunk.
        int offset = 8;
        while (offset <= bytes.Length - 12)
        {
            uint length = (uint)(bytes[offset] << 24) |
                (uint)(bytes[offset + 1] << 16) |
                (uint)(bytes[offset + 2] << 8) | bytes[offset + 3];
            if (length > bytes.Length - offset - 12) return false;
            bool isTransparency = bytes[offset + 4] == (byte)'t' &&
                bytes[offset + 5] == (byte)'R' &&
                bytes[offset + 6] == (byte)'N' &&
                bytes[offset + 7] == (byte)'S';
            if (isTransparency) return true;
            bool end = bytes[offset + 4] == (byte)'I' &&
                bytes[offset + 5] == (byte)'E' &&
                bytes[offset + 6] == (byte)'N' &&
                bytes[offset + 7] == (byte)'D';
            offset += (int)length + 12;
            if (end) break;
        }
        return false;
    }

    /// <summary>
    /// Conservative path-only hint for preloaded textures whose alpha metadata
    /// was not retained by an older cache entry.
    /// </summary>
    public static bool MayContainTransparency(string relativePath)
    {
        string extension = System.IO.Path.GetExtension(relativePath ?? string.Empty);
        return string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".dds", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Checks the actual BMP header when an external texture cache has lost
    /// decoded alpha metadata. A .bmp extension alone is insufficient:
    /// BI_RGB files commonly use the fourth byte as reserved data.
    /// </summary>
    public static bool MayContainTransparency(
        string relativePath, byte[] encodedBytes)
    {
        string extension = System.IO.Path.GetExtension(relativePath ?? string.Empty);
        if (!string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase))
            return MayContainTransparency(relativePath);

        return HasExplicitBmpAlphaMask(encodedBytes);
    }

    private static bool HasExplicitBmpAlphaMask(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 54 ||
            bytes[0] != (byte)'B' || bytes[1] != (byte)'M')
            return false;

        uint dibSize = ReadBmpUInt32(bytes, 14);
        ushort bitsPerPixel = ReadBmpUInt16(bytes, 28);
        uint compression = ReadBmpUInt32(bytes, 30);
        if ((bitsPerPixel != 16 && bitsPerPixel != 32) ||
            (compression != 3u && compression != 6u) ||
            dibSize < 40 || 14L + dibSize > bytes.Length)
            return false;

        int alphaMaskOffset;
        if (dibSize >= 56)
        {
            // BITMAPV3INFOHEADER and later embed the alpha mask.
            alphaMaskOffset = 66;
        }
        else if (compression == 6u && dibSize == 40)
        {
            // BI_ALPHABITFIELDS with a 40-byte header stores four masks
            // immediately after the DIB header.
            alphaMaskOffset = 66;
        }
        else if (compression == 6u && dibSize >= 52)
        {
            // A 52-byte DIB header embeds RGB masks and appends alpha.
            long externalAlphaOffset = 14L + dibSize;
            if (externalAlphaOffset > Int32.MaxValue - 4 ||
                externalAlphaOffset + 4 > bytes.Length)
                return false;
            alphaMaskOffset = (int)externalAlphaOffset;
        }
        else
        {
            return false;
        }

        if (alphaMaskOffset < 0 || alphaMaskOffset > bytes.Length - 4)
            return false;
        uint alphaMask = ReadBmpUInt32(bytes, alphaMaskOffset);
        return IsValidBmpChannelMask(alphaMask) &&
            (bitsPerPixel != 16 || (alphaMask & 0xffff0000u) == 0);
    }

    private static bool TryDecodeUncompressedDdsBaseLevel(
        byte[] bytes, BveDdsTextureInfo info,
        out byte[] rgbaPixels, out bool hasTransparency,
        out string diagnostic)
    {
        rgbaPixels = null;
        hasTransparency = false;
        diagnostic = string.Empty;
        if (info == null || !info.IsUncompressedRgb ||
            info.DataOffset < 128 || info.Width <= 0 || info.Height <= 0 ||
            (info.RgbBitCount != 16 && info.RgbBitCount != 24 &&
                info.RgbBitCount != 32))
        {
            diagnostic = "無圧縮DDS形式または寸法が未対応です。";
            return false;
        }

        int bytesPerPixel = info.RgbBitCount / 8;
        long required = (long)info.Pitch * info.Height;
        if (info.Pitch < (long)info.Width * bytesPerPixel ||
            required > bytes.Length - info.DataOffset)
        {
            diagnostic = "無圧縮DDSの先頭ミップマップデータが不足しています。";
            return false;
        }

        rgbaPixels = new byte[checked(info.Width * info.Height * 4)];
        bool anyNonZeroAlpha = false;
        for (int y = 0; y < info.Height; y++)
        {
            int rowOffset = info.DataOffset + y * info.Pitch;
            // DDS rows are top-down; Unity texture pixels are bottom-up.
            int destinationRow = (info.Height - 1 - y) * info.Width * 4;
            for (int x = 0; x < info.Width; x++)
            {
                int offset = rowOffset + x * bytesPerPixel;
                uint pixel = 0;
                for (int i = bytesPerPixel - 1; i >= 0; i--)
                    pixel = (pixel << 8) | bytes[offset + i];
                int destination = destinationRow + x * 4;
                rgbaPixels[destination] =
                    ExtractMaskedChannel(pixel, info.RedMask);
                rgbaPixels[destination + 1] =
                    ExtractMaskedChannel(pixel, info.GreenMask);
                rgbaPixels[destination + 2] =
                    ExtractMaskedChannel(pixel, info.BlueMask);
                byte alpha = info.AlphaMask == 0
                    ? (byte)255
                    : ExtractMaskedChannel(pixel, info.AlphaMask);
                if (alpha != 0) anyNonZeroAlpha = true;
                if (alpha < 255) hasTransparency = true;
                rgbaPixels[destination + 3] = alpha;
            }
        }

        if (info.AlphaMask != 0 && !anyNonZeroAlpha)
        {
            // Writers that never fill the fourth byte leave a declared
            // alpha channel at zero; treating that as fully transparent
            // would make the whole surface invisible, so read it as the
            // reserved byte it is.
            for (int i = 3; i < rgbaPixels.Length; i += 4)
                rgbaPixels[i] = 255;
            hasTransparency = false;
        }
        return true;
    }

    private static byte ExtractMaskedChannel(uint pixel, uint mask)
    {
        if (mask == 0) return 0;
        int shift = 0;
        uint shiftedMask = mask;
        while ((shiftedMask & 1u) == 0)
        {
            shiftedMask >>= 1;
            shift++;
        }
        uint value = (pixel & mask) >> shift;
        uint maximum = shiftedMask;
        return (byte)((value * 255u + maximum / 2u) / maximum);
    }

    private static bool TryDecodeDxtBaseLevel(
        byte[] bytes, BveDdsTextureInfo info,
        out byte[] rgbaPixels, out bool hasTransparency,
        out string diagnostic)
    {
        rgbaPixels = null;
        hasTransparency = false;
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

        rgbaPixels = new byte[checked(info.Width * info.Height * 4)];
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
                        byte alphaValue = hasAlpha ? alpha[pixelIndex] : ToByte(color.a);
                        if (alphaValue < 255) hasTransparency = true;
                        // DDS rows are top-down; Unity texture pixels are bottom-up.
                        int destination = ((info.Height - 1 - y) * info.Width + x) * 4;
                        rgbaPixels[destination] = ToByte(color.r);
                        rgbaPixels[destination + 1] = ToByte(color.g);
                        rgbaPixels[destination + 2] = ToByte(color.b);
                        rgbaPixels[destination + 3] = alphaValue;
                    }
                }
                offset += blockBytes;
            }
        }
        return true;
    }

    private static byte ToByte(float value)
    {
        if (value <= 0f) return 0;
        if (value >= 1f) return 255;
        return (byte)Math.Round(value * 255f, MidpointRounding.AwayFromZero);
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
