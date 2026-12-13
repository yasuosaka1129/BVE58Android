using System;
using System.Reflection;
using System.IO;
using System.Text;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Provides the legacy Japanese encoding used by many BVE 5 text assets.
    /// Registers System.Text.Encoding.CodePages when that optional assembly is present.
    /// </summary>
    public static class BveTextEncoding
    {
        private static bool providerRegistrationAttempted;

        /// <summary>
        /// Reads a BVE text asset using a BOM or the optional encoding suffix on its
        /// first-line format header. Without either, UTF-8 is preferred and CP932 is
        /// retained as a compatibility fallback for older Japanese route packages.
        /// </summary>
        public static string ReadAllText(string path)
        {
            string encodingName;
            return ReadAllText(path, out encodingName);
        }

        public static string ReadAllText(string path, out string detectedEncodingName)
        {
            if (String.IsNullOrWhiteSpace(path))
                throw new ArgumentException("File path is required.", nameof(path));

            byte[] bytes = File.ReadAllBytes(path);
            int offset = 0;
            Encoding bomEncoding = null;
            bool utf16Bom = false;

            if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE &&
                bytes[2] == 0x00 && bytes[3] == 0x00)
            {
                bomEncoding = Encoding.UTF32;
                offset = 4;
            }
            else if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 &&
                bytes[2] == 0xFE && bytes[3] == 0xFF)
            {
                bomEncoding = new UTF32Encoding(true, true);
                offset = 4;
            }
            else if (bytes.Length >= 3 && bytes[0] == 0xEF &&
                bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                bomEncoding = new UTF8Encoding(false, true);
                offset = 3;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                bomEncoding = Encoding.Unicode;
                utf16Bom = true;
                offset = 2;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                bomEncoding = Encoding.BigEndianUnicode;
                utf16Bom = true;
                offset = 2;
            }

            string header;
            if (utf16Bom || (offset == 4 && bomEncoding != null))
            {
                string preliminary = bomEncoding.GetString(bytes, offset, bytes.Length - offset);
                int newline = preliminary.IndexOfAny(new[] { '\r', '\n' });
                header = newline >= 0 ? preliminary.Substring(0, newline) : preliminary;
            }
            else
            {
                int end = offset;
                while (end < bytes.Length && bytes[end] != 0x0A && bytes[end] != 0x0D)
                    end++;
                header = Encoding.ASCII.GetString(bytes, offset, end - offset);
            }
            header = header.TrimStart('\uFEFF').Trim();

            string declaredEncoding = null;
            if (header.StartsWith("BveTs ", StringComparison.OrdinalIgnoreCase))
            {
                int colon = header.IndexOf(':');
                if (colon >= 0)
                {
                    string suffix = header.Substring(colon + 1).Trim();
                    int commentStart = suffix.IndexOfAny(new[] { ';', '#' });
                    if (commentStart >= 0) suffix = suffix.Substring(0, commentStart);
                    declaredEncoding = suffix.Trim();
                }
            }

            Encoding selected;
            if (!String.IsNullOrEmpty(declaredEncoding))
            {
                selected = GetEncoding(declaredEncoding);
                detectedEncodingName = declaredEncoding;
            }
            else if (bomEncoding != null)
            {
                selected = bomEncoding;
                detectedEncodingName = bomEncoding.WebName;
            }
            else
            {
                try
                {
                    new UTF8Encoding(false, true).GetString(bytes);
                    selected = new UTF8Encoding(false, true);
                    detectedEncodingName = "UTF-8";
                }
                catch
                {
                    selected = GetCp932();
                    detectedEncodingName = "Shift-JIS (CP932 fallback)";
                }
            }

            return selected.GetString(bytes, offset, bytes.Length - offset);
        }

        public static string[] ReadAllLines(string path)
        {
            string encodingName;
            return ReadAllLines(path, out encodingName);
        }

        public static string[] ReadAllLines(string path, out string detectedEncodingName)
        {
            string text = ReadAllText(path, out detectedEncodingName);
            return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        public static Encoding GetEncoding(string name)
        {
            if (String.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Encoding name is required.", nameof(name));

            string normalizedName = name.Trim();
            if (normalizedName.Equals("shift_jis", StringComparison.OrdinalIgnoreCase) ||
                normalizedName.Equals("shift-jis", StringComparison.OrdinalIgnoreCase) ||
                normalizedName.Equals("sjis", StringComparison.OrdinalIgnoreCase) ||
                normalizedName.Equals("cp932", StringComparison.OrdinalIgnoreCase) ||
                normalizedName.Equals("windows-31j", StringComparison.OrdinalIgnoreCase) ||
                normalizedName.Equals("ms_kanji", StringComparison.OrdinalIgnoreCase) ||
                normalizedName.Equals("x-sjis", StringComparison.OrdinalIgnoreCase))
                return GetCp932();

            try
            {
                return Encoding.GetEncoding(normalizedName);
            }
            catch (Exception firstError)
            {
                TryRegisterCodePagesProvider();
                try
                {
                    return Encoding.GetEncoding(name);
                }
                catch (Exception secondError)
                {
                    // Some BVE add-ons use the underscore form from the file-format
                    // documentation (for example ISO_8859-1) instead of the IANA label.
                    string normalized = normalizedName.Replace('_', '-');
                    if (!String.Equals(normalized, normalizedName, StringComparison.Ordinal))
                    {
                        try { return Encoding.GetEncoding(normalized); }
                        catch { }
                    }

                    throw new NotSupportedException(
                        "指定された文字コードを利用できません: " + name +
                        "。System.Text.Encoding.CodePages の導入が必要な場合があります。",
                        secondError ?? firstError);
                }
            }
        }

        public static Encoding GetCp932()
        {
            try
            {
                return Encoding.GetEncoding(932);
            }
            catch (Exception firstError)
            {
                TryRegisterCodePagesProvider();
                try
                {
                    return Encoding.GetEncoding(932);
                }
                catch (Exception secondError)
                {
                    throw new NotSupportedException(
                        "この実行環境ではCP932（Shift-JIS）を利用できません。" +
                        " System.Text.Encoding.CodePages の導入とAndroid実機での確認が必要です。",
                        secondError ?? firstError);
                }
            }
        }

        private static void TryRegisterCodePagesProvider()
        {
            if (providerRegistrationAttempted) return;
            providerRegistrationAttempted = true;

            try
            {
                Type providerType = Type.GetType(
                    "System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", false);
                if (providerType == null) return;

                PropertyInfo instanceProperty = providerType.GetProperty(
                    "Instance", BindingFlags.Public | BindingFlags.Static);
                if (instanceProperty == null) return;
                object provider = instanceProperty.GetValue(null, null);
                if (provider == null) return;

                MethodInfo[] methods = typeof(Encoding).GetMethods(
                    BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo method = methods[i];
                    if (!String.Equals(method.Name, "RegisterProvider", StringComparison.Ordinal))
                        continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1 ||
                        !parameters[0].ParameterType.IsInstanceOfType(provider))
                        continue;
                    method.Invoke(null, new[] { provider });
                    return;
                }
            }
            catch
            {
                // The public readers report a clear unsupported-platform error if registration failed.
            }
        }
    }
}
