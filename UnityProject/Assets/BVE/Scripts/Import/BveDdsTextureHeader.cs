using System;
using System.Text;

/// <summary>
/// Minimal DDS container metadata reader for BVE shared texture packs.
/// It validates the legacy DDS header and identifies common block-compressed
/// formats; it does not decode pixels or upload a Unity Texture2D.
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
}

public static class BveDdsTextureHeader
{
    private const int MinimumHeaderLength = 128;
    private const int MaximumDimension = 16384;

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
        uint height = ReadUInt32(bytes, 12);
        uint width = ReadUInt32(bytes, 16);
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

        string fourCc = Encoding.ASCII.GetString(bytes, 84, 4);
        bool hasFourCc = (pixelFormatFlags & 0x4u) != 0;
        if (!hasFourCc)
        {
            info.Diagnostic = "FourCC以外のDDSピクセル形式は現在未対応です。";
            return false;
        }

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

    private static uint ReadUInt32(byte[] bytes, int offset)
    {
        return (uint)(bytes[offset] |
            (bytes[offset + 1] << 8) |
            (bytes[offset + 2] << 16) |
            (bytes[offset + 3] << 24));
    }
}
