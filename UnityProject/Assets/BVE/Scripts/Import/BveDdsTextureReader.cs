using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Decodes the legacy BC1/DXT1 and BC3/DXT5 DDS formats used by the inspected route assets.
    /// The first mip level is decoded to RGBA32; mip chains and DX10 DDS headers are not handled.
    /// </summary>
    public static class BveDdsTextureReader
    {
        private const int HeaderSize = 128;
        private sealed class CacheEntry
        {
            public Texture2D Texture;
            public int References;
            public bool HasTransparency;
        }
        private static readonly Dictionary<string, CacheEntry> Cache =
            new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);

        public static Texture2D Load(string path, out string error)
        {
            error = null;
            if (String.IsNullOrEmpty(path) || !File.Exists(path))
            {
                error = "DDS file not found: " + path;
                return null;
            }

            string cacheKey;
            try { cacheKey = Path.GetFullPath(path); }
            catch (Exception ex) { error = "Invalid DDS path: " + ex.Message; return null; }
            CacheEntry cached;
            if (Cache.TryGetValue(cacheKey, out cached))
            {
                cached.References++;
                return cached.Texture;
            }

            byte[] bytes;
            try { bytes = File.ReadAllBytes(cacheKey); }
            catch (Exception ex)
            {
                error = "Cannot read DDS file: " + ex.Message;
                return null;
            }

            if (bytes.Length < HeaderSize || bytes[0] != (byte)'D' ||
                bytes[1] != (byte)'D' || bytes[2] != (byte)'S' || bytes[3] != (byte)' ')
            {
                error = "Invalid DDS header.";
                return null;
            }

            int headerSize = ReadInt32(bytes, 4);
            int height = ReadInt32(bytes, 12);
            int width = ReadInt32(bytes, 16);
            if (headerSize != 124 || width <= 0 || height <= 0 ||
                width > 16384 || height > 16384)
            {
                error = "Unsupported DDS dimensions or header.";
                return null;
            }

            string fourCc = System.Text.Encoding.ASCII.GetString(bytes, 84, 4);
            bool dxt1 = fourCc == "DXT1";
            bool dxt5 = fourCc == "DXT5";
            if (!dxt1 && !dxt5)
            {
                error = "Unsupported DDS compression: " + fourCc;
                return null;
            }

            int blockBytes = dxt1 ? 8 : 16;
            int blocksWide = (width + 3) / 4;
            int blocksHigh = (height + 3) / 4;
            long required = (long)HeaderSize + (long)blocksWide * blocksHigh * blockBytes;
            if (required > bytes.Length)
            {
                error = "DDS pixel data is truncated.";
                return null;
            }

            var pixels = new Color32[width * height];
            int offset = HeaderSize;
            for (int by = 0; by < blocksHigh; by++)
            {
                for (int bx = 0; bx < blocksWide; bx++)
                {
                    if (dxt1)
                        DecodeDxt1Block(bytes, offset, width, height, bx, by, pixels, false);
                    else
                        DecodeDxt5Block(bytes, offset, width, height, bx, by, pixels);
                    offset += blockBytes;
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            texture.name = Path.GetFileName(path);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            bool hasTransparency = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 255)
                {
                    hasTransparency = true;
                    break;
                }
            }

            Cache[cacheKey] = new CacheEntry {
                Texture = texture, References = 1, HasTransparency = hasTransparency
            };
            return texture;
        }

        /// <summary>Returns whether the cached DDS base level contains any non-opaque pixels.</summary>
        public static bool HasTransparency(string path)
        {
            if (String.IsNullOrEmpty(path)) return false;
            string cacheKey;
            try { cacheKey = Path.GetFullPath(path); }
            catch { return false; }
            CacheEntry entry;
            return Cache.TryGetValue(cacheKey, out entry) && entry.HasTransparency;
        }

        public static void Release(string path)
        {
            if (String.IsNullOrEmpty(path)) return;
            string cacheKey;
            try { cacheKey = Path.GetFullPath(path); }
            catch { return; }

            CacheEntry entry;
            if (!Cache.TryGetValue(cacheKey, out entry)) return;
            entry.References--;
            if (entry.References > 0) return;

            Cache.Remove(cacheKey);
            if (entry.Texture != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(entry.Texture);
                else UnityEngine.Object.DestroyImmediate(entry.Texture);
            }
        }

        private static void DecodeDxt1Block(byte[] data, int offset, int width, int height,
            int blockX, int blockY, Color32[] output, bool forceFourColor)
        {
            ushort c0 = ReadUInt16(data, offset);
            ushort c1 = ReadUInt16(data, offset + 2);
            uint indices = ReadUInt32(data, offset + 4);
            Color32[] palette = BuildColorPalette(c0, c1, forceFourColor);

            for (int py = 0; py < 4; py++)
            {
                for (int px = 0; px < 4; px++)
                {
                    int x = blockX * 4 + px;
                    int y = blockY * 4 + py;
                    if (x >= width || y >= height) continue;
                    int pixelIndex = py * 4 + px;
                    int paletteIndex = (int)((indices >> (pixelIndex * 2)) & 3);
                    WritePixel(width, height, x, y, palette[paletteIndex], output);
                }
            }
        }

        private static void DecodeDxt5Block(byte[] data, int offset, int width, int height,
            int blockX, int blockY, Color32[] output)
        {
            byte alpha0 = data[offset];
            byte alpha1 = data[offset + 1];
            ulong alphaBits = ReadUInt48(data, offset + 2);
            byte[] alphaPalette = BuildAlphaPalette(alpha0, alpha1);

            ushort c0 = ReadUInt16(data, offset + 8);
            ushort c1 = ReadUInt16(data, offset + 10);
            uint colorBits = ReadUInt32(data, offset + 12);
            Color32[] colorPalette = BuildColorPalette(c0, c1, true);

            for (int py = 0; py < 4; py++)
            {
                for (int px = 0; px < 4; px++)
                {
                    int x = blockX * 4 + px;
                    int y = blockY * 4 + py;
                    if (x >= width || y >= height) continue;
                    int pixelIndex = py * 4 + px;
                    int colorIndex = (int)((colorBits >> (pixelIndex * 2)) & 3);
                    int alphaIndex = (int)((alphaBits >> (pixelIndex * 3)) & 7);
                    Color32 color = colorPalette[colorIndex];
                    color.a = alphaPalette[alphaIndex];
                    WritePixel(width, height, x, y, color, output);
                }
            }
        }

        private static Color32[] BuildColorPalette(ushort c0, ushort c1, bool forceFourColor)
        {
            Color32 a = Decode565(c0);
            Color32 b = Decode565(c1);
            var palette = new Color32[4];
            palette[0] = a;
            palette[1] = b;

            if (c0 > c1 || forceFourColor)
            {
                palette[2] = Mix(a, b, 2, 1, 3);
                palette[3] = Mix(a, b, 1, 2, 3);
            }
            else
            {
                palette[2] = Mix(a, b, 1, 1, 2);
                palette[3] = new Color32(0, 0, 0, 0);
            }
            return palette;
        }

        private static byte[] BuildAlphaPalette(byte a0, byte a1)
        {
            var alpha = new byte[8];
            alpha[0] = a0;
            alpha[1] = a1;
            if (a0 > a1)
            {
                for (int i = 2; i < 8; i++)
                    alpha[i] = (byte)(((8 - i) * a0 + (i - 1) * a1) / 7);
            }
            else
            {
                for (int i = 2; i < 6; i++)
                    alpha[i] = (byte)(((6 - i) * a0 + (i - 1) * a1) / 5);
                alpha[6] = 0;
                alpha[7] = 255;
            }
            return alpha;
        }

        private static Color32 Decode565(ushort value)
        {
            byte r = (byte)(((value >> 11) & 31) * 255 / 31);
            byte g = (byte)(((value >> 5) & 63) * 255 / 63);
            byte b = (byte)((value & 31) * 255 / 31);
            return new Color32(r, g, b, 255);
        }

        private static Color32 Mix(Color32 a, Color32 b, int aWeight, int bWeight, int divisor)
        {
            return new Color32(
                (byte)((a.r * aWeight + b.r * bWeight) / divisor),
                (byte)((a.g * aWeight + b.g * bWeight) / divisor),
                (byte)((a.b * aWeight + b.b * bWeight) / divisor), 255);
        }

        private static void WritePixel(int width, int height, int x, int y,
            Color32 color, Color32[] output)
        {
            // DDS block rows are top-down; Unity's SetPixels32 array starts at the bottom row.
            int destinationY = height - 1 - y;
            output[destinationY * width + x] = color;
        }

        private static ushort ReadUInt16(byte[] data, int offset)
        {
            return (ushort)(data[offset] | (data[offset + 1] << 8));
        }

        private static uint ReadUInt32(byte[] data, int offset)
        {
            return (uint)(data[offset] |
                (data[offset + 1] << 8) |
                (data[offset + 2] << 16) |
                (data[offset + 3] << 24));
        }

        private static ulong ReadUInt48(byte[] data, int offset)
        {
            ulong value = 0;
            for (int i = 0; i < 6; i++)
                value |= (ulong)data[offset + i] << (8 * i);
            return value;
        }

        private static int ReadInt32(byte[] data, int offset)
        {
            return (int)ReadUInt32(data, offset);
        }
    }
}
