using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BVE.Unity.Import
{
    [Serializable]
    public sealed class BvePanelElement
    {
        public string Type;
        public string Subject = "true";
        public int Layer;
        public readonly Dictionary<string, string> Values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> ImagePaths =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    [Serializable]
    public sealed class BvePanelDocument
    {
        public string FilePath;
        public string Header;
        public string TextEncodingName = "UTF-8";
        public readonly Dictionary<string, string> BaseSettings =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<BvePanelElement> Elements = new List<BvePanelElement>();
        public readonly List<string> Diagnostics = new List<string>();
        public int Resolution = 1024;
        public string DaytimeImagePath;
        public string NighttimeImagePath;
    }

    /// <summary>
    /// Reads BVE Trainsim Instrument Panel 2.00/2.01 settings, including the optional
    /// encoding suffix in the file header, and validates referenced images.
    /// This parser creates a platform-neutral description; Unity rendering is a separate step.
    /// </summary>
    public sealed class BvePanelParser
    {
        private static readonly string[] ImageKeys =
        {
            "DaytimeImage", "NighttimeImage"
        };

        public BvePanelDocument Load(string panelFilePath, string vehicleRootDirectory)
        {
            var result = new BvePanelDocument();
            if (String.IsNullOrWhiteSpace(panelFilePath) || !File.Exists(panelFilePath))
            {
                result.Diagnostics.Add("ERROR: 運転台パネルファイルが見つかりません。");
                return result;
            }

            string fullPath = Path.GetFullPath(panelFilePath);
            string root = String.IsNullOrWhiteSpace(vehicleRootDirectory)
                ? Path.GetDirectoryName(fullPath) : Path.GetFullPath(vehicleRootDirectory);
            result.FilePath = fullPath;

            string[] lines;
            string detectedEncodingName;
            try { lines = ReadLines(fullPath, out detectedEncodingName); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("ERROR: パネルファイルを読み込めません: " + ex.Message);
                return result;
            }

            result.TextEncodingName = detectedEncodingName;
            int first = FirstMeaningfulLine(lines);
            string header = first >= 0
                ? lines[first].TrimStart('\uFEFF').Trim()
                : String.Empty;
            result.Header = header;

            // BVE panel files in the wild use both 2.00 and 2.01 headers.
            // Their common section/key syntax is compatible with this reader, so do not
            // reject a 2.00 panel merely because the renderer was first developed for 2.01.
            bool supportedHeader = StartsWithHeaderVersion(header, "BveTs Instrument Panel 2.00") ||
                StartsWithHeaderVersion(header, "BveTs Instrument Panel 2.01");
            if (!supportedHeader)
            {
                result.Diagnostics.Add(String.IsNullOrEmpty(header)
                    ? "WARNING: パネルファイルの形式ヘッダーが空です。"
                    : "WARNING: 未対応または不明なパネル形式ヘッダーです: " + header +
                      " (共通セクションの解析は続行します)");
            }

            string sectionName = String.Empty;
            BvePanelElement current = null;
            for (int i = first + 1; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    sectionName = line.Substring(1, line.Length - 2).Trim();
                    if (sectionName.Equals("This", StringComparison.OrdinalIgnoreCase))
                    {
                        if (current != null) result.Elements.Add(current);
                        current = null;
                        if (result.BaseSettings.Count > 0)
                            result.Diagnostics.Add("WARNING: [This] セクションが複数あります。最初の設定を優先します。");
                    }
                    else if (IsElementSection(sectionName))
                    {
                        if (current != null) result.Elements.Add(current);
                        current = new BvePanelElement { Type = sectionName };
                    }
                    else
                    {
                        if (current != null) result.Elements.Add(current);
                        current = null;
                        result.Diagnostics.Add("INFO: 未対応のパネルセクションを読み飛ばしました: " + sectionName);
                    }
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0) continue;

                if (sectionName.Equals("This", StringComparison.OrdinalIgnoreCase))
                {
                    if (!result.BaseSettings.ContainsKey(key)) result.BaseSettings.Add(key, value);
                }
                else if (current != null)
                {
                    current.Values[key] = value;
                    if (key.Equals("Subject", StringComparison.OrdinalIgnoreCase))
                        current.Subject = value;
                    else if (key.Equals("Layer", StringComparison.OrdinalIgnoreCase))
                    {
                        int layer;
                        if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out layer))
                            current.Layer = layer;
                    }
                }
            }
            if (current != null) result.Elements.Add(current);

            string resolution;
            if (result.BaseSettings.TryGetValue("Resolution", out resolution))
            {
                int parsed;
                if (Int32.TryParse(resolution, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed > 0)
                    result.Resolution = parsed;
                else result.Diagnostics.Add("WARNING: [This] Resolution の値が不正です。");
            }

            result.DaytimeImagePath = ResolveImage(result, root, Path.GetDirectoryName(fullPath), "This", "DaytimeImage");
            result.NighttimeImagePath = ResolveImage(result, root, Path.GetDirectoryName(fullPath), "This", "NighttimeImage");

            for (int i = 0; i < result.Elements.Count; i++)
            {
                BvePanelElement element = result.Elements[i];
                for (int k = 0; k < ImageKeys.Length; k++)
                {
                    string key = ImageKeys[k];
                    string declared;
                    if (!element.Values.TryGetValue(key, out declared) || String.IsNullOrWhiteSpace(declared))
                        continue;
                    string resolved = ResolveAssetPath(root, Path.GetDirectoryName(fullPath), declared);
                    element.ImagePaths[key] = resolved ?? String.Empty;
                    if (resolved == null || !File.Exists(resolved))
                        result.Diagnostics.Add("WARNING: パネル画像が見つからないか車両フォルダ外です: " +
                            element.Type + "." + key + " = " + declared);
                }
                if (element.Type.Equals("PilotLamp", StringComparison.OrdinalIgnoreCase) ||
                    element.Type.Equals("Needle", StringComparison.OrdinalIgnoreCase) ||
                    element.Type.Equals("DigitalNumber", StringComparison.OrdinalIgnoreCase))
                {
                    if (!element.ImagePaths.ContainsKey("DaytimeImage"))
                        result.Diagnostics.Add("WARNING: " + element.Type + " に DaytimeImage がありません。");
                }
            }

            if (String.IsNullOrEmpty(result.DaytimeImagePath))
                result.Diagnostics.Add("WARNING: パネルのベース DaytimeImage が指定されていません。");
            result.Diagnostics.Add("INFO: パネル文字コード=" + result.TextEncodingName + "。");
            result.Diagnostics.Add("INFO: 運転台パネル設定を読み込みました。計器要素=" +
                result.Elements.Count + " 件。");
            return result;
        }

        private static bool StartsWithHeaderVersion(string header, string expected)
        {
            if (String.IsNullOrEmpty(header) || header.Length < expected.Length ||
                !String.Equals(header.Substring(0, expected.Length), expected,
                    StringComparison.OrdinalIgnoreCase))
                return false;

            // The BVE header permits an optional ":encoding" suffix with no spaces,
            // for example "BveTs Instrument Panel 2.01:shift_jis".
            if (header.Length == expected.Length) return true;
            if (header[expected.Length] != ':') return false;
            string encodingName = header.Substring(expected.Length + 1).Trim();
            if (encodingName.Length == 0) return false;
            for (int i = 0; i < encodingName.Length; i++)
                if (Char.IsWhiteSpace(encodingName[i])) return false;
            return true;
        }

        private static bool IsElementSection(string name)
        {
            return name.Equals("PilotLamp", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Needle", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("DigitalGauge", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("DigitalNumber", StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolveImage(BvePanelDocument result, string root,
            string panelDirectory, string section, string key)
        {
            string value;
            if (!result.BaseSettings.TryGetValue(key, out value)) return null;
            string path = ResolveAssetPath(root, panelDirectory, value);
            if (path == null || !File.Exists(path))
                result.Diagnostics.Add("WARNING: [This] " + key + " が見つからないか車両フォルダ外です: " + value);
            return path;
        }

        private static string ResolveAssetPath(string root, string panelDirectory, string declared)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(declared) || Path.IsPathRooted(declared)) return null;
                string normalized = declared.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                string path = Path.GetFullPath(Path.Combine(panelDirectory, normalized));
                string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar;
                if (!path.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return null;
                return path;
            }
            catch { return null; }
        }

        private static int FirstMeaningfulLine(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
                if (StripComment(lines[i]).Trim().Length > 0) return i;
            return -1;
        }

        private static string[] ReadLines(string path, out string detectedEncodingName)
        {
            byte[] bytes = File.ReadAllBytes(path);
            int offset = 0;
            bool isUtf16Bom = false;
            Encoding bomEncoding = null;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                bomEncoding = new UTF8Encoding(false, true);
                offset = 3;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                bomEncoding = Encoding.Unicode;
                isUtf16Bom = true;
                offset = 2;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                bomEncoding = Encoding.BigEndianUnicode;
                isUtf16Bom = true;
                offset = 2;
            }

            string rawHeader;
            if (isUtf16Bom)
            {
                string preliminary = bomEncoding.GetString(bytes, offset, bytes.Length - offset);
                int newline = preliminary.IndexOfAny(new[] { '\r', '\n' });
                rawHeader = newline >= 0 ? preliminary.Substring(0, newline) : preliminary;
            }
            else
            {
                int end = offset;
                while (end < bytes.Length && bytes[end] != 0x0A && bytes[end] != 0x0D) end++;
                rawHeader = Encoding.ASCII.GetString(bytes, offset, end - offset);
            }
            rawHeader = rawHeader.TrimStart('\uFEFF').Trim();

            string declaredEncoding = null;
            int colon = rawHeader.IndexOf(':');
            if (colon >= 0)
                declaredEncoding = rawHeader.Substring(colon + 1).Trim();

            Encoding selectedEncoding;
            if (!String.IsNullOrEmpty(declaredEncoding))
            {
                selectedEncoding = ResolveDeclaredEncoding(declaredEncoding);
                detectedEncodingName = declaredEncoding;
            }
            else if (bomEncoding != null)
            {
                selectedEncoding = bomEncoding;
                detectedEncodingName = bomEncoding.WebName;
            }
            else
            {
                try
                {
                    new UTF8Encoding(false, true).GetString(bytes);
                    selectedEncoding = new UTF8Encoding(false, true);
                    detectedEncodingName = "UTF-8";
                }
                catch
                {
                    selectedEncoding = BveTextEncoding.GetCp932();
                    detectedEncodingName = "Shift-JIS (CP932 fallback)";
                }
            }

            string value = selectedEncoding.GetString(bytes, offset, bytes.Length - offset);
            return value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        private static Encoding ResolveDeclaredEncoding(string encodingName)
        {
            string normalized = (encodingName ?? String.Empty).Trim();
            if (normalized.Equals("shift_jis", StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals("shift-jis", StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals("sjis", StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals("cp932", StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals("windows-31j", StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals("ms_kanji", StringComparison.OrdinalIgnoreCase))
                return BveTextEncoding.GetCp932();

            // BVE header examples also use underscore-separated encoding names
            // such as ISO_8859-1; .NET commonly registers the hyphenated IANA label.
            string lookupName = normalized.Replace('_', '-');
            try { return BveTextEncoding.GetEncoding(lookupName); }
            catch { return BveTextEncoding.GetEncoding(normalized); }
        }

        private static string StripComment(string line)
        {
            if (line == null) return String.Empty;
            bool quoted = false;
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == quote) quoted = false;
                }
                else if (c == '"' || c == '\'')
                {
                    quoted = true;
                    quote = c;
                }
                else if (c == '#' || c == ';') return line.Substring(0, i);
            }
            return line;
        }

        private static string Unquote(string value)
        {
            if (value == null) return String.Empty;
            value = value.Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[value.Length - 1] == '"') ||
                 (value[0] == '\'' && value[value.Length - 1] == '\'')))
                return value.Substring(1, value.Length - 2).Trim();
            return value;
        }
    }
}
