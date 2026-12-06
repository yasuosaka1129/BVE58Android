using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BVE.Unity.Import;

/// <summary>
/// Copies selected SAF audio documents into an app-private cache so Unity's
/// existing file-URI audio decoder can read them. Cache filenames are hashes
/// of Scenarios-relative paths; user-supplied paths are never used as disk paths.
/// </summary>
public static class BveVehicleSoundAssetCache
{
    private const int MaximumAudioBytes = 64 * 1024 * 1024;
    private const long MaximumTotalBytes = 256L * 1024L * 1024L;

    public static void CacheEntries(
        IBveScenarioTree tree,
        IList<BveVehicleSoundEntry> entries,
        string cacheDirectory,
        IList<string> diagnostics)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        if (entries == null) return;
        if (string.IsNullOrWhiteSpace(cacheDirectory))
            throw new ArgumentException("音声キャッシュ先が指定されていません。",
                nameof(cacheDirectory));

        string root = Path.GetFullPath(cacheDirectory);
        Directory.CreateDirectory(root);
        long totalBytes = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            BveVehicleSoundEntry entry = entries[i];
            if (entry == null || !entry.Exists ||
                string.IsNullOrWhiteSpace(entry.ResolvedPath))
                continue;

            string extension = Path.GetExtension(entry.ResolvedPath);
            if (!IsSupportedAudioExtension(extension))
            {
                entry.Exists = false;
                entry.Diagnostic = "未対応の音声形式です: " + extension;
                AddDiagnostic(diagnostics, entry.Diagnostic);
                continue;
            }

            byte[] bytes;
            try
            {
                bytes = tree.ReadAllBytes(entry.ResolvedPath);
            }
            catch (Exception ex)
            {
                entry.Exists = false;
                entry.Diagnostic = "音声ファイルを読み込めません: " + ex.Message;
                AddDiagnostic(diagnostics, entry.Diagnostic);
                continue;
            }

            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaximumAudioBytes ||
                totalBytes + (bytes == null ? 0 : bytes.Length) > MaximumTotalBytes)
            {
                entry.Exists = false;
                entry.Diagnostic = "音声ファイルが空、またはキャッシュ容量上限を超えています。";
                AddDiagnostic(diagnostics, entry.Diagnostic);
                continue;
            }

            string destination = Path.GetFullPath(
                Path.Combine(root, HashPath(entry.ResolvedPath) + extension.ToLowerInvariant()));
            string rootPrefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(),
                StringComparison.Ordinal) ? root : root + Path.DirectorySeparatorChar;
            if (!destination.StartsWith(rootPrefix, StringComparison.Ordinal))
            {
                entry.Exists = false;
                entry.Diagnostic = "音声キャッシュ先が不正です。";
                AddDiagnostic(diagnostics, entry.Diagnostic);
                continue;
            }

            string temporary = destination + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(destination)) File.Delete(destination);
                File.Move(temporary, destination);
                totalBytes += bytes.Length;
                entry.ResolvedPath = destination;
                entry.Exists = true;
                entry.Diagnostic = string.Empty;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch { }
                entry.Exists = false;
                entry.Diagnostic = "音声キャッシュを作成できません: " + ex.Message;
                AddDiagnostic(diagnostics, entry.Diagnostic);
            }
        }
    }

    private static bool IsSupportedAudioExtension(string extension)
    {
        return string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".aif", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".aiff", StringComparison.OrdinalIgnoreCase);
    }

    private static string HashPath(string path)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(path ?? string.Empty));
            var builder = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                builder.Append(hash[i].ToString("x2"));
            return builder.ToString();
        }
    }

    private static void AddDiagnostic(IList<string> diagnostics, string message)
    {
        if (diagnostics != null) diagnostics.Add(message);
    }
}
