using System;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Minimal RIFF/WAVE decoder (PCM 8/16/24/32-bit and IEEE float,
    /// including WAVE_FORMAT_EXTENSIBLE). Vehicle sounds are decoded from
    /// the bytes read through the scenario tree instead of round-tripping
    /// through a cache file and UnityWebRequest: on device that path failed
    /// silently for every clip, so no motor/rolling/horn sound was audible
    /// and nothing on screen said why (2026-12-22).
    /// </summary>
    public static class BveWavDecoder
    {
        public sealed class Result
        {
            public float[] Samples; // interleaved by channel
            public int Channels;
            public int SampleRate;
            public int Frames { get { return Channels > 0 && Samples != null ? Samples.Length / Channels : 0; } }
        }

        public static bool TryDecode(byte[] bytes, out Result result, out string diagnostic)
        {
            result = null;
            diagnostic = string.Empty;
            if (bytes == null || bytes.Length < 44 ||
                !HasTag(bytes, 0, "RIFF") || !HasTag(bytes, 8, "WAVE"))
            {
                diagnostic = "WAVヘッダーが不正です";
                return false;
            }

            int format = -1, channels = 0, sampleRate = 0, bitsPerSample = 0;
            int dataOffset = -1, dataLength = 0;
            int offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                string tag = TagAt(bytes, offset);
                long chunkSize = ReadU32(bytes, offset + 4);
                int chunkStart = offset + 8;
                if (chunkStart + chunkSize > bytes.Length)
                    chunkSize = bytes.Length - chunkStart;
                if (tag == "fmt " && chunkSize >= 16)
                {
                    format = ReadU16(bytes, chunkStart);
                    channels = ReadU16(bytes, chunkStart + 2);
                    sampleRate = (int)ReadU32(bytes, chunkStart + 4);
                    bitsPerSample = ReadU16(bytes, chunkStart + 14);
                    // WAVE_FORMAT_EXTENSIBLE: real format is the first
                    // two bytes of the SubFormat GUID at offset 24.
                    if (format == 0xFFFE && chunkSize >= 40)
                        format = ReadU16(bytes, chunkStart + 24);
                }
                else if (tag == "data")
                {
                    dataOffset = chunkStart;
                    dataLength = (int)chunkSize;
                    if (format >= 0) break;
                }
                offset = chunkStart + (int)chunkSize + ((chunkSize & 1) == 1 ? 1 : 0);
            }

            if (format < 0 || dataOffset < 0 || channels <= 0 || channels > 8 ||
                sampleRate <= 0 || bitsPerSample <= 0)
            {
                diagnostic = "WAVのfmt/dataチャンクが見つかりません";
                return false;
            }
            if (format != 1 && format != 3)
            {
                diagnostic = "未対応のWAV形式です (format=" + format + ")";
                return false;
            }

            int bytesPerSample = (bitsPerSample + 7) / 8;
            int frameBytes = bytesPerSample * channels;
            int frames = frameBytes > 0 ? dataLength / frameBytes : 0;
            if (frames <= 0)
            {
                diagnostic = "WAVデータが空です";
                return false;
            }

            float[] samples = new float[frames * channels];
            for (int i = 0; i < samples.Length; i++)
            {
                int p = dataOffset + i * bytesPerSample;
                float value;
                if (format == 3)
                {
                    value = bitsPerSample == 64
                        ? (float)BitConverter.ToDouble(bytes, p)
                        : BitConverter.ToSingle(bytes, p);
                }
                else if (bitsPerSample == 8)
                    value = (bytes[p] - 128) / 128f;
                else if (bitsPerSample == 16)
                    value = (short)(bytes[p] | (bytes[p + 1] << 8)) / 32768f;
                else if (bitsPerSample == 24)
                {
                    int v = bytes[p] | (bytes[p + 1] << 8) | (bytes[p + 2] << 16);
                    if ((v & 0x800000) != 0) v -= 0x1000000;
                    value = v / 8388608f;
                }
                else if (bitsPerSample == 32)
                    value = (int)ReadU32(bytes, p) / 2147483648f;
                else
                {
                    diagnostic = "未対応のWAVビット深度です (" + bitsPerSample + ")";
                    return false;
                }
                samples[i] = value < -1f ? -1f : (value > 1f ? 1f : value);
            }

            result = new Result
            {
                Samples = samples,
                Channels = channels,
                SampleRate = sampleRate
            };
            return true;
        }

        private static bool HasTag(byte[] bytes, int offset, string tag)
        {
            return TagAt(bytes, offset) == tag;
        }

        private static string TagAt(byte[] bytes, int offset)
        {
            if (offset < 0 || offset + 4 > bytes.Length) return string.Empty;
            return new string(new[]
            {
                (char)bytes[offset], (char)bytes[offset + 1],
                (char)bytes[offset + 2], (char)bytes[offset + 3]
            });
        }

        private static int ReadU16(byte[] bytes, int offset)
        {
            return bytes[offset] | (bytes[offset + 1] << 8);
        }

        private static uint ReadU32(byte[] bytes, int offset)
        {
            return (uint)(bytes[offset] | (bytes[offset + 1] << 8) |
                (bytes[offset + 2] << 16) | (bytes[offset + 3] << 24));
        }
    }
}
