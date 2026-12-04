using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BVE.Unity.Simulation;

namespace BVE.Unity.Import
{
    [Serializable]
    public sealed class BveVehicleFileReference
    {
        public string Key;
        public string DeclaredPath;
        public string ResolvedPath;
        public bool Exists;
        public bool IsWindowsPlugin;
    }

    [Serializable]
    public sealed class BveVehicleDocument
    {
        public string VehicleFilePath;
        public string Title;
        public string FormatHeader;
        public readonly List<BveVehicleFileReference> References =
            new List<BveVehicleFileReference>();
        public readonly Dictionary<string, Dictionary<string, string>> PerformanceSections =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Diagnostics = new List<string>();
        public BveVehiclePerformance FallbackPerformance = new BveVehiclePerformance();

        public BveVehicleFileReference FindReference(string key)
        {
            for (int i = 0; i < References.Count; i++)
                if (String.Equals(References[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return References[i];
            return null;
        }
    }

    /// <summary>
    /// Reads the BVE 5 Vehicle 2.00 manifest and follows its declared file references.
    /// This stage inventories and validates dependencies; it does not execute Windows ATS
    /// plug-ins or claim that panel/sound/performance semantics are fully simulated.
    /// </summary>
    public sealed class BveVehicleParser
    {
        private static readonly string[] KnownVehicleKeys =
        {
            "PerformanceCurve", "Parameters", "Panel", "Sound", "MotorNoise",
            "Ats", "Ats32", "Ats64"
        };

        public BveVehicleDocument Load(string vehicleFilePath)
        {
            var result = new BveVehicleDocument();
            if (String.IsNullOrWhiteSpace(vehicleFilePath))
            {
                result.Diagnostics.Add("ERROR: 車両ファイルのパスが指定されていません。");
                return result;
            }

            string fullPath;
            try { fullPath = Path.GetFullPath(vehicleFilePath); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("ERROR: 車両ファイルのパスが不正です: " + ex.Message);
                return result;
            }

            result.VehicleFilePath = fullPath;
            if (!File.Exists(fullPath))
            {
                result.Diagnostics.Add("ERROR: 車両ファイルが見つかりません: " + fullPath);
                return result;
            }

            string[] lines;
            try { lines = ReadLines(fullPath); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("ERROR: 車両ファイルを読み込めません: " + ex.Message);
                return result;
            }

            string header = FirstMeaningfulLine(lines);
            result.FormatHeader = header;
            if (String.IsNullOrEmpty(header) ||
                !header.StartsWith("BveTs Vehicle", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add("WARNING: BveTs Vehicle ヘッダーを確認できません。旧形式または未対応形式の可能性があります。");
            }
            else if (!header.StartsWith("BveTs Vehicle 2.00", StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add("WARNING: Vehicle 2.00 以外の形式です。対応範囲を確認してください: " + header);
            }

            string root = Path.GetDirectoryName(fullPath);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0 || line.StartsWith("BveTs", StringComparison.OrdinalIgnoreCase))
                    continue;

                int equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    result.Diagnostics.Add("INFO: " + Path.GetFileName(fullPath) + ":" +
                        (i + 1) + " をキー=値として解釈できませんでした。");
                    continue;
                }

                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0 || value.Length == 0) continue;
                values[key] = value;
            }

            result.Title = Path.GetFileNameWithoutExtension(fullPath);
            for (int i = 0; i < KnownVehicleKeys.Length; i++)
            {
                string key = KnownVehicleKeys[i];
                string declared;
                if (!values.TryGetValue(key, out declared)) continue;

                bool plugin = key.Equals("Ats", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Ats32", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Ats64", StringComparison.OrdinalIgnoreCase);
                string resolved = ResolveInsideRoot(root, declared);
                var reference = new BveVehicleFileReference
                {
                    Key = key,
                    DeclaredPath = declared,
                    ResolvedPath = resolved ?? String.Empty,
                    Exists = resolved != null && File.Exists(resolved),
                    IsWindowsPlugin = plugin
                };
                result.References.Add(reference);

                if (resolved == null)
                    result.Diagnostics.Add("WARNING: 車両参照パスが車両フォルダ外を指すため除外しました: " + key + " = " + declared);
                else if (!reference.Exists)
                    result.Diagnostics.Add("WARNING: 参照ファイルが見つかりません: " + key + " = " + declared);
                if (plugin)
                    result.Diagnostics.Add("NOTICE: " + key + " はWindows用プラグイン参照です。Androidでは直接実行せず、機能別の代替実装が必要です。");
            }

            BveVehicleFileReference performance = result.FindReference("PerformanceCurve");
            if (performance != null && performance.Exists)
                ReadPerformanceManifest(result, performance.ResolvedPath);

            if (result.FindReference("PerformanceCurve") == null)
                result.Diagnostics.Add("WARNING: PerformanceCurve が指定されていません。仮の車両性能値での動作は実車両特性と一致しません。");

            if (result.FindReference("Parameters") == null)
                result.Diagnostics.Add("INFO: Parameters が指定されていません。車両質量・ブレーキ等は未確定です。");

            return result;
        }

        private static void ReadPerformanceManifest(BveVehicleDocument result, string path)
        {
            string[] lines;
            try { lines = ReadLines(path); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("WARNING: 車両性能ファイルを読めません: " + ex.Message);
                return;
            }

            string section = String.Empty;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    if (!result.PerformanceSections.ContainsKey(section))
                        result.PerformanceSections.Add(section,
                            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0 || section.Length == 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = Unquote(line.Substring(equals + 1).Trim());
                if (key.Length == 0 || value.Length == 0) continue;
                result.PerformanceSections[section][key] = value;

                string resolved = ResolveInsideRoot(Path.GetDirectoryName(path), value);
                if (resolved == null || !File.Exists(resolved))
                    result.Diagnostics.Add("WARNING: 性能テーブル参照が見つかりません: [" +
                        section + "] " + key + " = " + value);
            }

            if (!result.PerformanceSections.ContainsKey("Power"))
                result.Diagnostics.Add("WARNING: 性能ファイルに [Power] セクションがありません。");
            if (!result.PerformanceSections.ContainsKey("Brake"))
                result.Diagnostics.Add("INFO: 性能ファイルに [Brake] セクションがありません。");
        }

        private static string ResolveInsideRoot(string root, string relative)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(root) || String.IsNullOrWhiteSpace(relative))
                    return null;
                string normalized = relative.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(normalized)) return null;
                string rootPath = Path.GetFullPath(root);
                string candidate = Path.GetFullPath(Path.Combine(rootPath, normalized));
                string prefix = rootPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(candidate, rootPath, StringComparison.OrdinalIgnoreCase))
                    return null;
                return candidate;
            }
            catch { return null; }
        }

        private static string[] ReadLines(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            string text;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            else
            {
                try { text = new UTF8Encoding(false, true).GetString(bytes); }
                catch
                {
                    try { text = Encoding.GetEncoding(932).GetString(bytes); }
                    catch { text = Encoding.Default.GetString(bytes); }
                }
            }
            return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        private static string FirstMeaningfulLine(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length > 0) return line;
            }
            return String.Empty;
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
                else if (c == '#' || c == ';')
                    return line.Substring(0, i);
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
