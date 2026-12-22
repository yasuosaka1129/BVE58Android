using System;
using System.Text;

/// <summary>
/// Minimal DDS container metadata reader for BVE shared texture packs.
/// It validates the legacy DDS header and identifies common block-compressed
/// (DXT1/3/5) and uncompressed RGB(A) formats; it does not decode pixels or
/// upload a Unity Texture2D.
/// </summary>
[Serializable]
public sealed class BveDdsTextureInfo
{
    public int Width;
    public int Height;
    public int MipMapCount;
    public string FourCc;
    public bool HasDx10Header;
    public int DataOffset;
    public long CompressedDataSize;
    public string Diagnostic;
    // Uncompressed RGB(A) layout (DDPF_RGB). FourCc is empty for these.
    public bool IsUncompressedRgb;
    public int RgbBitCount;
    public uint RedMask;
    public uint GreenMask;
    public uint BlueMask;
    public uint AlphaMask;
    // Bytes per row of the base level, including any row padding.
    public int Pitch;
}

public static class BveDdsTextureHeader
{
    private const int MinimumHeaderLength = 128;
    private const int MaximumDimension = 16384;
    private const uint DdsdPitch = 0x8u;
    private const uint DdpfAlphaPixels = 0x1u;
    private const uint DdpfFourCc = 0x4u;
    private const uint DdpfRgb = 0x40u;

    public static bool TryRead(byte[] bytes, out BveDdsTextureInfo info)
    {
        info = new BveDdsTextureInfo();
        if (bytes == null || bytes.Length < MinimumHeaderLength)
        {
            info.Diagnostic = "DDSファイルが短すぎるか null です。";
            return false;
        }

        if (bytes[0] != (byte)'D' || bytes[1] != (byte)'D' ||
            bytes[2] != (byte)'S' || bytes[3] != (byte)' ')
        {
            info.Diagnostic = "DDSマジック 'DDS ' がありません。";
            return false;
        }

        uint headerSize = ReadUInt32(bytes, 4);
        uint headerFlags = ReadUInt32(bytes, 8);
        uint height = ReadUInt32(bytes, 12);
        uint width = ReadUInt32(bytes, 16);
        uint pitchOrLinearSize = ReadUInt32(bytes, 20);
        uint pixelFormatSize = ReadUInt32(bytes, 76);
        uint pixelFormatFlags = ReadUInt32(bytes, 80);
        uint mipMapCount = ReadUInt32(bytes, 28);

        if (headerSize != 124 || pixelFormatSize != 32 ||
            width == 0 || height == 0 ||
            width > MaximumDimension || height > MaximumDimension)
        {
            info.Diagnostic = "DDSヘッダーのサイズまたは画像寸法が不正、もしくは上限を超えています。";
            return false;
        }

        int maximumMipCount = 1;
        uint largestDimension = Math.Max(width, height);
        while (largestDimension > 1)
        {
            largestDimension >>= 1;
            maximumMipCount++;
        }
        uint effectiveMipCount = mipMapCount == 0 ? 1 : mipMapCount;
        if (effectiveMipCount > maximumMipCount)
        {
            info.Diagnostic = "DDSのミップマップ数が画像寸法に対して多すぎます。";
            return false;
        }

        bool hasFourCc = (pixelFormatFlags & DdpfFourCc) != 0;
        if (!hasFourCc)
            return TryReadUncompressedRgb(bytes, info, width, height,
                headerFlags, pitchOrLinearSize, pixelFormatFlags,
                effectiveMipCount);

        string fourCc = Encoding.ASCII.GetString(bytes, 84, 4);
        if (fourCc != "DXT1" && fourCc != "DXT3" &&
            fourCc != "DXT5" && fourCc != "DX10")
        {
            info.Diagnostic = "未対応のDDS FourCCです: " + fourCc;
            return false;
        }

        int headerLength = MinimumHeaderLength;
        if (fourCc == "DX10")
        {
            if (bytes.Length < MinimumHeaderLength + 20)
            {
                info.Diagnostic = "DDS DX10拡張ヘッダーが不足しています。";
                return false;
            }
            info.Diagnostic = "DX10拡張形式のピクセルデコードは未対応です。";
            return false;
        }

        long blockBytes = fourCc == "DXT1" ? 8L : 16L;
        long requiredBytes = 0L;
        uint mipWidth = width;
        uint mipHeight = height;
        for (uint level = 0; level < effectiveMipCount; level++)
        {
            long blocksWide = Math.Max(1L, ((long)mipWidth + 3L) / 4L);
            long blocksHigh = Math.Max(1L, ((long)mipHeight + 3L) / 4L);
            requiredBytes += blocksWide * blocksHigh * blockBytes;
            mipWidth = Math.Max(1u, mipWidth / 2u);
            mipHeight = Math.Max(1u, mipHeight / 2u);
        }
        if (bytes.Length - headerLength < requiredBytes)
        {
            info.Diagnostic = "DDSの圧縮画像データまたはミップマップデータが不足しています。";
            return false;
        }

        info.Width = (int)width;
        info.Height = (int)height;
        info.MipMapCount = (int)effectiveMipCount;
        info.FourCc = fourCc;
        info.HasDx10Header = false;
        info.DataOffset = headerLength;
        info.CompressedDataSize = requiredBytes;
        return true;
    }

    // Legacy uncompressed DDS (DDPF_RGB, optionally DDPF_ALPHAPIXELS), as
    // written by older texture tools: 16/24/32-bit pixels described by
    // channel masks, rows stored top-down with an optional pitch.
    private static bool TryReadUncompressedRgb(byte[] bytes,
        BveDdsTextureInfo info, uint width, uint height,
        uint headerFlags, uint pitchOrLinearSize,
        uint pixelFormatFlags, uint effectiveMipCount)
    {
        if ((pixelFormatFlags & DdpfRgb) == 0)
        {
            info.Diagnostic = "FourCCでもRGBでもないDDSピクセル形式は現在未対応です。";
            return false;
        }

        uint bitCount = ReadUInt32(bytes, 88);
        uint redMask = ReadUInt32(bytes, 92);
        uint greenMask = ReadUInt32(bytes, 96);
        uint blueMask = ReadUInt32(bytes, 100);
        uint alphaMask = ReadUInt32(bytes, 104);
        bool declaresAlpha = (pixelFormatFlags & DdpfAlphaPixels) != 0;
        if (!declaresAlpha) alphaMask = 0;

        if ((bitCount != 16 && bitCount != 24 && bitCount != 32) ||
            !IsValidChannelMask(redMask, bitCount) ||
            !IsValidChannelMask(greenMask, bitCount) ||
            !IsValidChannelMask(blueMask, bitCount) ||
            (alphaMask != 0 && !IsValidChannelMask(alphaMask, bitCount)) ||
            (redMask & greenMask) != 0 || (redMask & blueMask) != 0 ||
            (greenMask & blueMask) != 0 ||
            (alphaMask & (redMask | greenMask | blueMask)) != 0)
        {
            info.Diagnostic = "無圧縮DDSのビット数またはチャンネルマスクが不正です。";
            return false;
        }

        long bytesPerPixel = bitCount / 8;
        long minimumPitch = (long)width * bytesPerPixel;
        long pitch = (headerFlags & DdsdPitch) != 0
            ? pitchOrLinearSize : 0L;
        // Some writers leave the pitch unset or understated; the packed row
        // size is the only safe interpretation then.
        if (pitch < minimumPitch) pitch = minimumPitch;
        if (pitch > Int32.MaxValue)
        {
            info.Diagnostic = "無圧縮DDSの行ピッチが上限を超えています。";
            return false;
        }

        long requiredBytes = 0L;
        uint mipWidth = width;
        uint mipHeight = height;
        for (uint level = 0; level < effectiveMipCount; level++)
        {
            long packedRow = (long)mipWidth * bytesPerPixel;
            long rowBytes = level == 0
                ? pitch
                : Math.Max(packedRow, pitch >> (int)level);
            requiredBytes += rowBytes * mipHeight;
            mipWidth = Math.Max(1u, mipWidth / 2u);
            mipHeight = Math.Max(1u, mipHeight / 2u);
        }
        if (bytes.Length - MinimumHeaderLength < requiredBytes)
        {
            info.Diagnostic = "無圧縮DDSの画像データまたはミップマップデータが不足しています。";
            return false;
        }

        info.Width = (int)width;
        info.Height = (int)height;
        info.MipMapCount = (int)effectiveMipCount;
        info.FourCc = string.Empty;
        info.HasDx10Header = false;
        info.DataOffset = MinimumHeaderLength;
        info.CompressedDataSize = requiredBytes;
        info.IsUncompressedRgb = true;
        info.RgbBitCount = (int)bitCount;
        info.RedMask = redMask;
        info.GreenMask = greenMask;
        info.BlueMask = blueMask;
        info.AlphaMask = alphaMask;
        info.Pitch = (int)pitch;
        return true;
    }

    // A channel mask must be one contiguous run of bits inside the pixel.
    private static bool IsValidChannelMask(uint mask, uint bitCount)
    {
        if (mask == 0) return false;
        if (bitCount < 32 && (mask >> (int)bitCount) != 0) return false;
        uint shifted = mask;
        while ((shifted & 1u) == 0) shifted >>= 1;
        // Contiguous ones become a power of two minus one.
        return (shifted & (shifted + 1u)) == 0;
    }

    private static uint ReadUInt32(byte[] bytes, int offset)
    {
        return (uint)(bytes[offset] |
            (bytes[offset + 1] << 8) |
            (bytes[offset + 2] << 16) |
            (bytes[offset + 3] << 24));
    }
}
