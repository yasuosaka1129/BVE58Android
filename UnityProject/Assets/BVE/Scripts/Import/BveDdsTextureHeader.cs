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
    public string Diagnostic;
}

public static class BveDdsTextureHeader
{
    private const int MinimumHeaderLength = 128;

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
            width > int.MaxValue || height > int.MaxValue)
        {
            info.Diagnostic = "DDSヘッダーのサイズまたは画像寸法が不正です。";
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

        if (fourCc == "DX10" && bytes.Length < MinimumHeaderLength + 20)
        {
            info.Diagnostic = "DDS DX10拡張ヘッダーが不足しています。";
            return false;
        }

        info.Width = (int)width;
        info.Height = (int)height;
        info.MipMapCount = mipMapCount == 0 ? 1 :
            (mipMapCount > int.MaxValue ? 0 : (int)mipMapCount);
        info.FourCc = fourCc;
        info.HasDx10Header = fourCc == "DX10";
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
