using System;
using System.Text;

/// <summary>
/// Shared byte-to-text decoding for BVE scenario and route files.
/// Android uses the platform Charset implementation so Shift_JIS/Windows-31J
/// does not depend on a .NET code-page provider being bundled with the app.
/// </summary>
public static class BveTextEncodingDecoder
{
    /// <summary>
    /// Decodes legacy model/asset text without an explicit encoding field.
    /// BOMs take precedence; otherwise strict UTF-8 is preferred and legacy
    /// Japanese Windows-31J is used only when the byte sequence is invalid UTF-8.
    /// </summary>
    public static string DecodeAuto(byte[] bytes, string legacyEncodingName)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        if (bytes.Length >= 3 &&
            bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return new UTF8Encoding(false, true).GetString(
                bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);

        // Some BVE text files are UTF-16 even when they have no BOM.
        // UTF-16 ASCII headers contain many zero bytes in one byte lane
        // (for example: B\\0v\\0e\\0T\\0s\\0). Detect that pattern before
        // strict UTF-8, which otherwise accepts the NUL bytes as valid text.
        if (LooksLikeUtf16LittleEndian(bytes))
            return Encoding.Unicode.GetString(bytes);
        if (LooksLikeUtf16BigEndian(bytes))
            return Encoding.BigEndianUnicode.GetString(bytes);

        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Decode(bytes, string.IsNullOrWhiteSpace(legacyEncodingName)
                ? "windows-31j" : legacyEncodingName);
        }
    }

    /// <summary>
    /// Detects common BOM-less UTF-16 text files whose ASCII header appears
    /// interleaved with NUL bytes. Shared by BVE Scenario, Route and Vehicle readers.
    /// </summary>
    public static bool IsLikelyUtf16(byte[] bytes)
    {
        return LooksLikeUtf16LittleEndian(bytes) ||
            LooksLikeUtf16BigEndian(bytes);
    }

    private static bool LooksLikeUtf16LittleEndian(byte[] bytes)
    {
        return LooksLikeUtf16ByteOrder(bytes, true);
    }

    private static bool LooksLikeUtf16BigEndian(byte[] bytes)
    {
        return LooksLikeUtf16ByteOrder(bytes, false);
    }

    private static bool LooksLikeUtf16ByteOrder(byte[] bytes, bool littleEndian)
    {
        if (bytes == null || bytes.Length < 8 || (bytes.Length & 1) != 0)
            return false;

        int sampleLength = Math.Min(bytes.Length, 128);
        int zeroExpectedLane = 0;
        int zeroOtherLane = 0;
        int pairs = sampleLength / 2;
        for (int i = 0; i < pairs; i++)
        {
            int expectedIndex = i * 2 + (littleEndian ? 1 : 0);
            int otherIndex = i * 2 + (littleEndian ? 0 : 1);
            if (bytes[expectedIndex] == 0) zeroExpectedLane++;
            if (bytes[otherIndex] == 0) zeroOtherLane++;
        }

        // Require a clear byte-lane imbalance to avoid misclassifying UTF-8,
        // Shift_JIS, or binary data as UTF-16.
        return zeroExpectedLane >= Math.Max(3, (int)Math.Ceiling(pairs * 0.30)) &&
            zeroOtherLane <= (int)Math.Floor(pairs * 0.10);
    }

    public static string Decode(byte[] bytes, string encodingName)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        // BVE table headers are CSV rows, so the encoding field often
        // carries padding commas ("...Table 1.00:Shift_JIS,,,,"). Only the
        // first comma-separated token is the charset name; passing the
        // commas through made decoding throw and silently dropped the
        // whole performance table.
        string name = (encodingName ?? string.Empty).Trim();
        int comma = name.IndexOf(',');
        if (comma >= 0)
            name = name.Substring(0, comma).Trim();
        if (name.Length == 0)
            name = "utf-8";
        string javaName = NormalizeAndroidCharsetName(name);

#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var javaText = new UnityEngine.AndroidJavaObject(
                "java.lang.String", bytes, javaName))
            {
                return javaText.Call<string>("toString");
            }
        }
        catch (Exception ex)
        {
            throw new NotSupportedException(
                "Androidで文字コード '" + name + "' を変換できません。", ex);
        }
#else
        try
        {
            // Unity's Editor runtime may not expose the optional .NET
            // CodePagesEncodingProvider assembly. Request the legacy encoding
            // directly; if this runtime does not support it, the exception below
            // reports the missing encoding instead of preventing compilation.
            string normalized = name.Replace('_', '-').ToLowerInvariant();
            Encoding encoding;
            if (normalized == "windows-31j" || normalized == "windows31j" ||
                normalized == "shift-jis" || normalized == "shiftjis" ||
                normalized == "sjis" || normalized == "cp932" ||
                normalized == "ms-kanji")
                encoding = Encoding.GetEncoding(932);
            else if (normalized == "utf-16" || normalized == "utf16" ||
                normalized == "utf-16le" || normalized == "utf16le" ||
                normalized == "unicode")
                encoding = Encoding.Unicode;
            else if (normalized == "utf-16be" || normalized == "utf16be")
                encoding = Encoding.BigEndianUnicode;
            else if (normalized == "utf-8" || normalized == "utf8")
                encoding = new UTF8Encoding(false, true);
            else
                encoding = Encoding.GetEncoding(name);
            return encoding.GetString(bytes);
        }
        catch (Exception ex)
        {
            throw new NotSupportedException(
                "文字コード '" + name + "' を利用できません。このUnity実行環境に対応する文字コードプロバイダーが必要です。",
                ex);
        }
#endif
    }

    private static string NormalizeAndroidCharsetName(string name)
    {
        string normalized = name.Replace('_', '-').ToLowerInvariant();
        if (normalized == "shift-jis" || normalized == "shiftjis" ||
            normalized == "sjis")
            return "Shift_JIS";

        if (normalized == "cp932" || normalized == "windows-31j" ||
            normalized == "windows31j" || normalized == "ms-kanji")
            return "windows-31j";

        if (normalized == "utf8") return "UTF-8";
        if (normalized == "utf16" || normalized == "utf-16")
            return "UTF-16";
        if (normalized == "utf16le" || normalized == "utf-16le")
            return "UTF-16LE";
        if (normalized == "utf16be" || normalized == "utf-16be")
            return "UTF-16BE";
        if (normalized == "ascii" || normalized == "us-ascii")
            return "US-ASCII";

        return name;
    }
}
