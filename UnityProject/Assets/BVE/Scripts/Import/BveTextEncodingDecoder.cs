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

    public static string Decode(byte[] bytes, string encodingName)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        string name = string.IsNullOrWhiteSpace(encodingName)
            ? "utf-8"
            : encodingName.Trim();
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
            Encoding encoding =
                normalized == "windows-31j" || normalized == "windows31j" ||
                normalized == "cp932" || normalized == "ms-kanji"
                    ? Encoding.GetEncoding(932)
                    : Encoding.GetEncoding(name);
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
