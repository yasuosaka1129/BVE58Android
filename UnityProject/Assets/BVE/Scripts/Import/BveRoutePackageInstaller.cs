using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Safely installs a BVE route package ZIP into the app's private storage.
    /// The ZIP should contain a BVE Scenario or Map text file and its referenced assets.
    /// </summary>
    public static class BveRoutePackageInstaller
    {
        private const int MaximumEntries = 100000;
        private const long MaximumUncompressedBytes = 2L * 1024L * 1024L * 1024L;

        public sealed class InstallResult
        {
            public bool Success;
            public string InstallDirectory;
            public string EntryPointPath;
            public readonly List<string> RouteFiles = new List<string>();
            public readonly List<string> Diagnostics = new List<string>();
        }

        /// <summary>
        /// Extracts a ZIP below persistentDataPath/BVE/Imported and finds route entry points.
        /// Pass a ZIP path obtained from an Android document picker or copied into app storage.
        /// </summary>
        public static InstallResult InstallZip(string zipPath)
        {
            return InstallZip(zipPath, UnityEngine.Application.persistentDataPath);
        }

        /// <summary>
        /// Worker-thread-safe overload. The caller supplies the Unity persistent-data path
        /// captured on the main thread before starting background extraction.
        /// </summary>
        public static InstallResult InstallZip(string zipPath, string persistentDataPath)
        {
            var result = new InstallResult();
            string installDirectory = null;

            try
            {
                if (String.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
                    throw new FileNotFoundException("BVEデータのZIPファイルが見つかりません。", zipPath);

                if (String.IsNullOrWhiteSpace(persistentDataPath))
                    throw new InvalidOperationException("アプリの保存先が取得できません。");
                string importRoot = Path.Combine(
                    persistentDataPath, "BVE", "Imported");
                Directory.CreateDirectory(importRoot);

                string packageName = SanitizeName(Path.GetFileNameWithoutExtension(zipPath));
                string uniqueName = packageName + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                installDirectory = Path.Combine(importRoot, uniqueName);
                Directory.CreateDirectory(installDirectory);

                long totalBytes = 0;
                long totalWrittenBytes = 0;
                int entryCount = 0;
                var extractedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                using (var zipStream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        entryCount++;
                        if (entryCount > MaximumEntries)
                            throw new InvalidDataException("ZIP内のファイル数が上限を超えています。");

                        string normalized = (entry.FullName ?? String.Empty).Replace('\\', '/');
                        if (String.IsNullOrWhiteSpace(normalized) ||
                            normalized.StartsWith("/", StringComparison.Ordinal) ||
                            normalized.IndexOf(':') >= 0)
                            throw new InvalidDataException("ZIP内に不正なファイルパスがあります: " + entry.FullName);

                        bool isDirectory = normalized.EndsWith("/", StringComparison.Ordinal);
                        string[] pathParts = normalized.Split('/');
                        var safeParts = new List<string>(pathParts.Length);
                        for (int partIndex = 0; partIndex < pathParts.Length; partIndex++)
                        {
                            string part = pathParts[partIndex];
                            if (part.Length == 0 || part == ".") continue;
                            if (part == "..")
                                throw new InvalidDataException("ZIP内に親フォルダを参照するパスがあります: " + entry.FullName);
                            safeParts.Add(part);
                        }
                        string relativePath = String.Join("/", safeParts.ToArray());
                        if (relativePath.Length == 0) continue;

                        string destination = Path.GetFullPath(Path.Combine(
                            installDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar)));
                        string rootPrefix = Path.GetFullPath(installDirectory) + Path.DirectorySeparatorChar;
                        if (!destination.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("ZIPの展開先が許可されたフォルダ外です: " + entry.FullName);

                        // Reject Unix symbolic-link entries rather than following or recreating them.
                        int unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
                        if (unixFileType == 0xA000)
                            throw new InvalidDataException("ZIP内のシンボリックリンクには対応していません。");

                        if (isDirectory)
                        {
                            Directory.CreateDirectory(destination);
                            continue;
                        }

                        if (!extractedNames.Add(relativePath))
                            throw new InvalidDataException("ZIP内に同じ名前のファイルが重複しています: " + relativePath);

                        totalBytes += entry.Length;
                        if (entry.Length < 0 || totalBytes > MaximumUncompressedBytes)
                            throw new InvalidDataException("ZIPの展開サイズが上限を超えています。");

                        string parent = Path.GetDirectoryName(destination);
                        if (!String.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                        using (Stream input = entry.Open())
                        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
                        {
                            byte[] buffer = new byte[81920];
                            long entryWrittenBytes = 0;
                            int bytesRead;
                            while ((bytesRead = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                entryWrittenBytes += bytesRead;
                                totalWrittenBytes += bytesRead;
                                if (entryWrittenBytes > entry.Length ||
                                    totalWrittenBytes > MaximumUncompressedBytes)
                                    throw new InvalidDataException("ZIPの実際の展開サイズが上限を超えています。");
                                output.Write(buffer, 0, bytesRead);
                            }
                            if (entryWrittenBytes != entry.Length)
                                throw new InvalidDataException("ZIP内のファイルサイズが一致しません: " + relativePath);
                        }
                    }
                }

                FindRouteFiles(installDirectory, result.RouteFiles);
                if (result.RouteFiles.Count == 0)
                    throw new InvalidDataException("ZIP内にBVE ScenarioまたはBVE MapのTXTファイルが見つかりません。");

                result.EntryPointPath = SelectEntryPoint(result.RouteFiles);
                result.InstallDirectory = installDirectory;
                result.Success = true;
                result.Diagnostics.Add("展開したファイル数: " + entryCount);
                result.Diagnostics.Add("読み込み候補: " + result.RouteFiles.Count);
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Diagnostics.Add(ex.GetType().Name + ": " + ex.Message);
                if (!String.IsNullOrEmpty(installDirectory) && Directory.Exists(installDirectory))
                {
                    try { Directory.Delete(installDirectory, true); }
                    catch (Exception cleanupError)
                    {
                        result.Diagnostics.Add("一時フォルダを削除できませんでした: " + cleanupError.Message);
                    }
                }
                return result;
            }
        }

        private static void FindRouteFiles(string root, List<string> output)
        {
            string[] allFiles = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            var files = new List<string>();
            for (int fileIndex = 0; fileIndex < allFiles.Length; fileIndex++)
                if (String.Equals(Path.GetExtension(allFiles[fileIndex]), ".txt",
                    StringComparison.OrdinalIgnoreCase))
                    files.Add(allFiles[fileIndex]);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                string firstLine = ReadFirstLine(files[i]);

                if (firstLine.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase) ||
                    firstLine.StartsWith("BveTs Map", StringComparison.OrdinalIgnoreCase))
                    output.Add(files[i]);
            }
        }

        private static string SelectEntryPoint(List<string> routeFiles)
        {
            for (int i = 0; i < routeFiles.Count; i++)
            {
                string firstLine = ReadFirstLine(routeFiles[i]);
                if (firstLine.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase))
                    return routeFiles[i];
            }
            return routeFiles[0];
        }

        private static string ReadFirstLine(string path)
        {
            byte[] bytes;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int length = (int)Math.Min(stream.Length, 65536L);
                bytes = new byte[length];
                int offset = 0;
                while (offset < length)
                {
                    int read = stream.Read(bytes, offset, length - offset);
                    if (read <= 0) break;
                    offset += read;
                }
                if (offset != length) Array.Resize(ref bytes, offset);
            }

            int start = 0;
            Encoding encoding;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                encoding = new UTF8Encoding(true, true);
                start = 3;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                encoding = new UnicodeEncoding(false, true, true);
                start = 2;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                encoding = new UnicodeEncoding(true, true, true);
                start = 2;
            }
            else
            {
                try
                {
                    encoding = new UTF8Encoding(false, true);
                    encoding.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    encoding = Encoding.GetEncoding(932);
                }
            }

            string text = encoding.GetString(bytes, start, bytes.Length - start);
            int newline = text.IndexOfAny(new[] { '\r', '\n' });
            return (newline >= 0 ? text.Substring(0, newline) : text)
                .TrimStart('\uFEFF').Trim();
        }

        private static string SanitizeName(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return "BVE_Route";
            char[] invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                bool isInvalid = false;
                for (int j = 0; j < invalid.Length; j++)
                    if (value[i] == invalid[j]) { isInvalid = true; break; }
                if (!isInvalid && !Char.IsControl(value[i])) builder.Append(value[i]);
            }
            string name = builder.ToString().Trim();
            return name.Length == 0 ? "BVE_Route" : name.Substring(0, Math.Min(name.Length, 48));
        }
    }
}
