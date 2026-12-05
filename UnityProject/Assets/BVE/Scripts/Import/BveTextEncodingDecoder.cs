using System;
using System.Text;

/// <summary>
/// Shared byte-to-text decoding for BVE scenario and route files.
/// Android uses the platform Charset implementation so Shift_JIS/Windows-31J
/// does not depend on a .NET code-page provider being bundled with the app.
/// </summary>
public static class BveTextEncodingDecoder
{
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
            return Encoding.GetEncoding(name).GetString(bytes);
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
