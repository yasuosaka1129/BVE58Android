using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

/// <summary>
/// Read-only Android Storage Access Framework adapter for a user-granted
/// persisted tree URI. The caller must obtain the tree URI and persist read
/// permission before constructing this class. All returned paths are relative
/// to that selected tree; this adapter never writes or deletes user files.
/// </summary>
public sealed class BveAndroidSafScenarioTree : IBveScenarioSelectiveTree, IBveScenarioTreeProgress, IBveScenarioFileSizeProvider
{
    private readonly string treeUriString;
    private readonly Dictionary<string, string> documentUris =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> documentSizes =
        new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
#if UNITY_ANDROID && !UNITY_EDITOR
    private sealed class SafChildEntry
    {
        public string DocumentId;
        public string Uri;
        public bool IsDirectory;
    }

    // Cache only directories actually needed by Scenario references.
    private readonly Dictionary<string, Dictionary<string, SafChildEntry>> childDirectoryCache =
        new Dictionary<string, Dictionary<string, SafChildEntry>>(StringComparer.Ordinal);
#endif
    private bool enumerated;
    private bool rootTextFilesEnumerated;
    private readonly List<string> rootTextFiles = new List<string>();
    private int currentDirectoryProgressPercent;
    private string currentDirectoryPath = string.Empty;
    public int CurrentDirectoryProgressPercent
    {
        get { return currentDirectoryProgressPercent; }
    }
    public string CurrentDirectoryPath
    {
        get { return currentDirectoryPath; }
    }
    private readonly HashSet<string> visitedDirectoryIds =
        new HashSet<string>(StringComparer.Ordinal);

    public BveAndroidSafScenarioTree(string persistedTreeUri)
    {
        if (string.IsNullOrWhiteSpace(persistedTreeUri))
            throw new ArgumentException("SAF の Tree URI が指定されていません。",
                nameof(persistedTreeUri));
#if UNITY_ANDROID && !UNITY_EDITOR
        treeUriString = persistedTreeUri;
#else
        throw new PlatformNotSupportedException(
            "BveAndroidSafScenarioTree は Android Player 上でのみ利用できます。");
#endif
    }

    public IEnumerable<string> EnumerateFilesRecursively()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return EnumerateFilesIncrementally();
#else
        throw new PlatformNotSupportedException(
            "Scenarios の SAF 列挙は Android Player 上でのみ利用できます。");
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    // This iterator keeps all Android SAF/JNI calls on Unity's main thread,
    // but yields after each document so a calling coroutine can update the UI.
    private IEnumerable<string> EnumerateFilesIncrementally()
    {
        if (enumerated)
        {
            foreach (string cachedPath in documentUris.Keys)
                yield return cachedPath;
            yield break;
        }

        AndroidJavaObject activity = null;
        AndroidJavaObject treeUri = null;
        AndroidJavaClass uriClass = null;
        AndroidJavaClass documents = null;
        documentUris.Clear();
        documentSizes.Clear();
        visitedDirectoryIds.Clear();
        try
        {
            activity = GetActivity();
            uriClass = new AndroidJavaClass("android.net.Uri");
            treeUri = uriClass.CallStatic<AndroidJavaObject>("parse", treeUriString);
            documents = new AndroidJavaClass("android.provider.DocumentsContract");
            string rootDocumentId = documents.CallStatic<string>(
                "getTreeDocumentId", treeUri);

            foreach (string path in EnumerateDirectoryIncrementally(
                treeUri, documents, rootDocumentId, string.Empty, 0))
                yield return path;

            enumerated = true;
        }
        finally
        {
            if (documents != null) documents.Dispose();
            if (uriClass != null) uriClass.Dispose();
            if (treeUri != null) treeUri.Dispose();
            if (activity != null) activity.Dispose();
            if (!enumerated)
            {
                documentUris.Clear();
                documentSizes.Clear();
                visitedDirectoryIds.Clear();
            }
        }
    }

    private IEnumerable<string> EnumerateDirectoryIncrementally(
        AndroidJavaObject treeUri, AndroidJavaClass documents,
        string parentDocumentId, string parentPath, int depth)
    {
        if (depth > 64)
            throw new IOException("Scenarios のフォルダー階層が深すぎます。");
        if (documentUris.Count >= 200000)
            throw new IOException("Scenarios 内のファイル数が20万件を超えました。");
        if (!visitedDirectoryIds.Add(parentDocumentId))
            yield break;

        AndroidJavaObject activity = null;
        AndroidJavaObject resolver = null;
        AndroidJavaObject childrenUri = null;
        AndroidJavaObject cursor = null;
        try
        {
            activity = GetActivity();
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            childrenUri = documents.CallStatic<AndroidJavaObject>(
                "buildChildDocumentsUriUsingTree", treeUri, parentDocumentId);
            string[] projection = { "document_id", "_display_name", "mime_type", "_size" };
            cursor = resolver.Call<AndroidJavaObject>(
                "query", childrenUri, projection, null, null, null);
            if (cursor == null)
                throw new IOException("Scenarios のフォルダー内容を取得できませんでした。");

            int idColumn = cursor.Call<int>("getColumnIndex", "document_id");
            int nameColumn = cursor.Call<int>("getColumnIndex", "_display_name");
            int typeColumn = cursor.Call<int>("getColumnIndex", "mime_type");
            int sizeColumn = cursor.Call<int>("getColumnIndex", "_size");
            if (idColumn < 0 || nameColumn < 0 || typeColumn < 0)
                throw new IOException("SAF provider が必要なファイル情報を返しません。");

            currentDirectoryPath = parentPath;
            int directoryEntryCount = cursor.Call<int>("getCount");
            currentDirectoryProgressPercent = directoryEntryCount <= 0 ? 100 : 0;
            while (cursor.Call<bool>("moveToNext"))
            {
                int position = cursor.Call<int>("getPosition") + 1;
                currentDirectoryProgressPercent = directoryEntryCount <= 0 ? 100 :
                    Math.Min(100, position * 100 / directoryEntryCount);
                if (documentUris.Count >= 200000)
                    throw new IOException("Scenarios 内のファイル数が20万件を超えました。");
                string documentId = cursor.Call<string>("getString", idColumn);
                string displayName = cursor.Call<string>("getString", nameColumn);
                string mimeType = cursor.Call<string>("getString", typeColumn);
                long sizeBytes = sizeColumn >= 0 && !cursor.Call<bool>("isNull", sizeColumn)
                    ? cursor.Call<long>("getLong", sizeColumn) : -1L;
                if (string.IsNullOrWhiteSpace(documentId) ||
                    string.IsNullOrWhiteSpace(displayName) ||
                    displayName == "." || displayName == ".." ||
                    displayName.IndexOf('/') >= 0 || displayName.IndexOf('\\') >= 0)
                    continue;

                string relativePath = parentPath.Length == 0
                    ? displayName : parentPath + "/" + displayName;
                bool isDirectory = string.Equals(mimeType,
                    "vnd.android.document/directory", StringComparison.OrdinalIgnoreCase);
                if (isDirectory)
                {
                    foreach (string childPath in EnumerateDirectoryIncrementally(
                        treeUri, documents, documentId, relativePath, depth + 1))
                        yield return childPath;
                }
                else
                {
                    AndroidJavaObject documentUri = documents.CallStatic<AndroidJavaObject>(
                        "buildDocumentUriUsingTree", treeUri, documentId);
                    if (documentUri == null) continue;
                    string uriString;
                    try { uriString = documentUri.Call<string>("toString"); }
                    finally { documentUri.Dispose(); }

                    string normalized;
                    if (TryNormalizeRelativePath(relativePath, out normalized))
                    {
                        documentUris[normalized] = uriString;
                        if (sizeBytes >= 0) documentSizes[normalized] = sizeBytes;
                        yield return normalized;
                    }
                }
            }
        }
        finally
        {
            if (cursor != null) cursor.Dispose();
            if (childrenUri != null) childrenUri.Dispose();
            if (resolver != null) resolver.Dispose();
            if (activity != null) activity.Dispose();
        }
    }
#endif

    /// <summary>
    /// Lists only .txt files directly inside the selected Scenarios folder.
    /// Subdirectories are deliberately not traversed during home-screen scan.
    /// </summary>
    public IEnumerable<string> EnumerateRootTextFiles()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return EnumerateRootTextFilesInternal();
#else
        throw new PlatformNotSupportedException(
            "Scenarios の SAF 列挙は Android Player 上でのみ利用できます。");
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private IEnumerable<string> EnumerateRootTextFilesInternal()
    {
        if (rootTextFilesEnumerated)
        {
            for (int i = 0; i < rootTextFiles.Count; i++)
                yield return rootTextFiles[i];
            yield break;
        }

        AndroidJavaObject activity = null;
        AndroidJavaObject treeUri = null;
        AndroidJavaObject resolver = null;
        AndroidJavaObject childrenUri = null;
        AndroidJavaObject cursor = null;
        AndroidJavaClass uriClass = null;
        AndroidJavaClass documents = null;
        rootTextFiles.Clear();
        try
        {
            activity = GetActivity();
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            uriClass = new AndroidJavaClass("android.net.Uri");
            treeUri = uriClass.CallStatic<AndroidJavaObject>("parse", treeUriString);
            documents = new AndroidJavaClass("android.provider.DocumentsContract");
            string rootId = documents.CallStatic<string>("getTreeDocumentId", treeUri);
            childrenUri = documents.CallStatic<AndroidJavaObject>(
                "buildChildDocumentsUriUsingTree", treeUri, rootId);
            string[] projection = { "document_id", "_display_name", "mime_type", "_size" };
            cursor = resolver.Call<AndroidJavaObject>(
                "query", childrenUri, projection, null, null, null);
            if (cursor == null)
                throw new IOException("Scenarios 直下のファイル一覧を取得できません。");
            int idColumn = cursor.Call<int>("getColumnIndex", "document_id");
            int nameColumn = cursor.Call<int>("getColumnIndex", "_display_name");
            int typeColumn = cursor.Call<int>("getColumnIndex", "mime_type");
            int sizeColumn = cursor.Call<int>("getColumnIndex", "_size");
            if (idColumn < 0 || nameColumn < 0 || typeColumn < 0)
                throw new IOException("SAF provider が必要なファイル情報を返しません。");

            int count = cursor.Call<int>("getCount");
            int position = 0;
            while (cursor.Call<bool>("moveToNext"))
            {
                position++;
                currentDirectoryPath = string.Empty;
                currentDirectoryProgressPercent = count <= 0 ? 100 :
                    Math.Min(100, position * 100 / count);
                string documentId = cursor.Call<string>("getString", idColumn);
                string name = cursor.Call<string>("getString", nameColumn);
                string mimeType = cursor.Call<string>("getString", typeColumn);
                long sizeBytes = sizeColumn >= 0 && !cursor.Call<bool>("isNull", sizeColumn)
                    ? cursor.Call<long>("getLong", sizeColumn) : -1L;
                if (string.IsNullOrWhiteSpace(documentId) ||
                    string.IsNullOrWhiteSpace(name) ||
                    string.Equals(mimeType, "vnd.android.document/directory",
                        StringComparison.OrdinalIgnoreCase) ||
                    !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    continue;

                AndroidJavaObject documentUri = documents.CallStatic<AndroidJavaObject>(
                    "buildDocumentUriUsingTree", treeUri, documentId);
                if (documentUri == null) continue;
                string uriString;
                try { uriString = documentUri.Call<string>("toString"); }
                finally { documentUri.Dispose(); }

                string normalized;
                if (!TryNormalizeRelativePath(name, out normalized)) continue;
                documentUris[normalized] = uriString;
                if (sizeBytes >= 0) documentSizes[normalized] = sizeBytes;
                rootTextFiles.Add(normalized);
                yield return normalized;
            }
            rootTextFilesEnumerated = true;
        }
        finally
        {
            if (cursor != null) cursor.Dispose();
            if (childrenUri != null) childrenUri.Dispose();
            if (documents != null) documents.Dispose();
            if (uriClass != null) uriClass.Dispose();
            if (treeUri != null) treeUri.Dispose();
            if (resolver != null) resolver.Dispose();
            if (activity != null) activity.Dispose();
            if (!rootTextFilesEnumerated) rootTextFiles.Clear();
        }
    }
#endif

    public bool TryGetFileSize(string relativePath, out long sizeBytes)
    {
        string normalized;
        sizeBytes = -1L;
        if (!TryNormalizeRelativePath(relativePath, out normalized)) return false;
        return documentSizes.TryGetValue(normalized, out sizeBytes);
    }

    /// <summary>Checks one exact Scenarios-relative path without indexing sibling folders.</summary>
    public bool FileExists(string relativePath)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        string normalized;
        if (!TryNormalizeRelativePath(relativePath, out normalized)) return false;
        if (documentUris.ContainsKey(normalized)) return true;
        string uri = ResolveDocumentUri(normalized);
        if (string.IsNullOrEmpty(uri)) return false;
        documentUris[normalized] = uri;
        return true;
#else
        throw new PlatformNotSupportedException(
            "Scenarios の SAF 読み込みは Android Player 上でのみ利用できます。");
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private string ResolveDocumentUri(string normalizedPath)
    {
        string[] segments = normalizedPath.Split('/');
        AndroidJavaObject activity = null;
        AndroidJavaObject resolver = null;
        AndroidJavaObject treeUri = null;
        AndroidJavaClass uriClass = null;
        AndroidJavaClass documents = null;
        try
        {
            activity = GetActivity();
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            uriClass = new AndroidJavaClass("android.net.Uri");
            treeUri = uriClass.CallStatic<AndroidJavaObject>("parse", treeUriString);
            documents = new AndroidJavaClass("android.provider.DocumentsContract");
            string parentId = documents.CallStatic<string>("getTreeDocumentId", treeUri);

            for (int segmentIndex = 0; segmentIndex < segments.Length; segmentIndex++)
            {
                Dictionary<string, SafChildEntry> children;
                if (!childDirectoryCache.TryGetValue(parentId, out children))
                {
                    children = QueryChildDirectory(resolver, treeUri, documents, parentId);
                    childDirectoryCache[parentId] = children;
                }

                SafChildEntry entry;
                if (!children.TryGetValue(segments[segmentIndex], out entry))
                    return null;

                bool isLast = segmentIndex == segments.Length - 1;
                if (isLast) return entry.IsDirectory ? null : entry.Uri;
                if (!entry.IsDirectory || string.IsNullOrWhiteSpace(entry.DocumentId))
                    return null;
                parentId = entry.DocumentId;
            }
            return null;
        }
        catch (AndroidJavaException ex)
        {
            throw new IOException("参照先のファイル情報を取得できません: " + normalizedPath, ex);
        }
        finally
        {
            if (documents != null) documents.Dispose();
            if (uriClass != null) uriClass.Dispose();
            if (treeUri != null) treeUri.Dispose();
            if (resolver != null) resolver.Dispose();
            if (activity != null) activity.Dispose();
        }
    }

    private Dictionary<string, SafChildEntry> QueryChildDirectory(
        AndroidJavaObject resolver, AndroidJavaObject treeUri,
        AndroidJavaClass documents, string parentDocumentId)
    {
        var children = new Dictionary<string, SafChildEntry>(
            StringComparer.OrdinalIgnoreCase);
        AndroidJavaObject childrenUri = null;
        AndroidJavaObject cursor = null;
        try
        {
            childrenUri = documents.CallStatic<AndroidJavaObject>(
                "buildChildDocumentsUriUsingTree", treeUri, parentDocumentId);
            string[] projection = { "document_id", "_display_name", "mime_type" };
            cursor = resolver.Call<AndroidJavaObject>(
                "query", childrenUri, projection, null, null, null);
            if (cursor == null)
                throw new IOException("Scenarios のフォルダー内容を取得できません: " + parentDocumentId);

            int idColumn = cursor.Call<int>("getColumnIndex", "document_id");
            int nameColumn = cursor.Call<int>("getColumnIndex", "_display_name");
            int typeColumn = cursor.Call<int>("getColumnIndex", "mime_type");
            if (idColumn < 0 || nameColumn < 0 || typeColumn < 0)
                throw new IOException("SAF provider が必要なファイル情報を返しません。");

            while (cursor.Call<bool>("moveToNext"))
            {
                string documentId = cursor.Call<string>("getString", idColumn);
                string name = cursor.Call<string>("getString", nameColumn);
                string mimeType = cursor.Call<string>("getString", typeColumn);
                if (string.IsNullOrWhiteSpace(documentId) ||
                    string.IsNullOrWhiteSpace(name) || name == "." || name == ".." ||
                    name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
                    continue;

                bool isDirectory = string.Equals(mimeType,
                    "vnd.android.document/directory", StringComparison.OrdinalIgnoreCase);
                AndroidJavaObject documentUri = documents.CallStatic<AndroidJavaObject>(
                    "buildDocumentUriUsingTree", treeUri, documentId);
                if (documentUri == null) continue;
                string uriString;
                try { uriString = documentUri.Call<string>("toString"); }
                finally { documentUri.Dispose(); }

                children[name] = new SafChildEntry
                {
                    DocumentId = documentId,
                    Uri = uriString,
                    IsDirectory = isDirectory
                };
            }
            return children;
        }
        finally
        {
            if (cursor != null) cursor.Dispose();
            if (childrenUri != null) childrenUri.Dispose();
        }
    }

#endif

    public byte[] ReadAllBytes(string relativePath)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        string normalized;
        if (!TryNormalizeRelativePath(relativePath, out normalized))
            throw new IOException("Scenarios 外を指す不正な相対パスです: " + relativePath);

        string documentUriString;
        if (!documentUris.TryGetValue(normalized, out documentUriString))
        {
            documentUriString = ResolveDocumentUri(normalized);
            if (string.IsNullOrEmpty(documentUriString))
                throw new FileNotFoundException("Scenarios 内にファイルがありません: " + normalized);
            documentUris[normalized] = documentUriString;
        }

        AndroidJavaClass safReader = null;
        try
        {
            // Stream bytes in buffered Java code and cross the JNI boundary once.
            // Calling InputStream.read() from C# once per byte caused millions of
            // JNI calls for large route files and was a major loading bottleneck.
            safReader = new AndroidJavaClass(
                "com.bve58android.unity.BveSafUnityPlayerActivity");
            byte[] bytes = safReader.CallStatic<byte[]>("readDocumentBytes", documentUriString);
            if (bytes == null)
                throw new IOException("SAF ファイルの読み込み結果が null です: " + normalized);
            if (bytes.Length > 536870912)
                throw new IOException("ファイルが512MBの上限を超えています: " + normalized);
            return bytes;
        }
        catch (AndroidJavaException ex)
        {
            throw new IOException("SAF ファイルを読み込めません: " + normalized, ex);
        }
        finally
        {
            if (safReader != null) safReader.Dispose();
        }
#else
        throw new PlatformNotSupportedException(
            "Scenarios の SAF 読み込みは Android Player 上でのみ利用できます。");
#endif
    }

    public static bool TryNormalizeRelativePath(string path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path)) return false;

        string value = path.Trim().Replace('\\', '/');
        if (value.StartsWith("/", StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            (value.Length >= 2 && char.IsLetter(value[0]) && value[1] == ':'))
            return false;

        string[] segments = value.Split('/');
        var clean = new List<string>();
        for (int i = 0; i < segments.Length; i++)
        {
            string segment = segments[i].Trim();
            if (segment.Length == 0 || segment == ".") continue;
            if (segment == ".." || segment.IndexOf(':') >= 0 ||
                segment.IndexOf('\0') >= 0)
                return false;
            clean.Add(segment);
        }

        normalized = string.Join("/", clean.ToArray());
        return normalized.Length > 0;
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private void EnsureEnumerated()
    {
        if (enumerated) return;
        enumerated = true;

        AndroidJavaObject activity = null;
        AndroidJavaObject treeUri = null;
        AndroidJavaClass uriClass = null;
        AndroidJavaClass documents = null;
        try
        {
            activity = GetActivity();
            uriClass = new AndroidJavaClass("android.net.Uri");
            treeUri = uriClass.CallStatic<AndroidJavaObject>("parse", treeUriString);
            documents = new AndroidJavaClass("android.provider.DocumentsContract");
            string rootDocumentId = documents.CallStatic<string>(
                "getTreeDocumentId", treeUri);
            visitedDirectoryIds.Clear();
            EnumerateDirectory(treeUri, documents, rootDocumentId, string.Empty, 0);
        }
        catch (Exception ex)
        {
            // Enumeration can fail not only at the Android bridge, but also
            // when a provider returns malformed metadata or safety limits are
            // exceeded. Never leave a partially populated cache marked valid.
            documentUris.Clear();
            visitedDirectoryIds.Clear();
            enumerated = false;
            if (ex is IOException)
                throw;
            throw new IOException(
                "Scenarios の SAF フォルダーを列挙できません。読み取り権限とフォルダー内容を確認してください。",
                ex);
        }
        finally
        {
            if (documents != null) documents.Dispose();
            if (uriClass != null) uriClass.Dispose();
            if (treeUri != null) treeUri.Dispose();
            if (activity != null) activity.Dispose();
        }
    }

    private void EnumerateDirectory(
        AndroidJavaObject treeUri,
        AndroidJavaClass documents,
        string parentDocumentId,
        string parentPath,
        int depth)
    {
        if (depth > 64)
            throw new IOException("Scenarios のフォルダー階層が深すぎます。");
        if (documentUris.Count >= 200000)
            throw new IOException("Scenarios 内のファイル数が上限を超えています。");
        // Some document providers can expose aliases or cyclic directory
        // references. Visit each document directory at most once.
        if (!visitedDirectoryIds.Add(parentDocumentId)) return;

        AndroidJavaObject activity = null;
        AndroidJavaObject resolver = null;
        AndroidJavaObject childrenUri = null;
        AndroidJavaObject cursor = null;
        try
        {
            activity = GetActivity();
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            childrenUri = documents.CallStatic<AndroidJavaObject>(
                "buildChildDocumentsUriUsingTree", treeUri, parentDocumentId);

            // DocumentsContract.Document.COLUMN_DISPLAY_NAME is "_display_name".
            // "display_name" is not the standard SAF column name and causes
            // getColumnIndex() to return -1 on Android's DocumentsProvider.
            string[] projection =
            {
                "document_id",
                "_display_name",
                "mime_type"
            };
            cursor = resolver.Call<AndroidJavaObject>(
                "query", childrenUri, projection, null, null, null);
            if (cursor == null)
                throw new IOException("Scenarios のフォルダー内容を Android のファイル管理機能から取得できませんでした。別のファイル管理アプリでフォルダーを選び直してください。");

            int idColumn = cursor.Call<int>("getColumnIndex", "document_id");
            int nameColumn = cursor.Call<int>("getColumnIndex", "_display_name");
            int typeColumn = cursor.Call<int>("getColumnIndex", "mime_type");
            if (idColumn < 0 || nameColumn < 0 || typeColumn < 0)
                throw new IOException("SAF provider が必要なファイル情報を返しません。");

            while (cursor.Call<bool>("moveToNext"))
            {
                if (documentUris.Count >= 200000)
                    throw new IOException("Scenarios 内のファイル数が20万件を超えました。");
                string documentId = cursor.Call<string>("getString", idColumn);
                string displayName = cursor.Call<string>("getString", nameColumn);
                string mimeType = cursor.Call<string>("getString", typeColumn);
                if (string.IsNullOrWhiteSpace(documentId) ||
                    string.IsNullOrWhiteSpace(displayName) ||
                    displayName == "." || displayName == ".." ||
                    displayName.IndexOf('/') >= 0 ||
                    displayName.IndexOf('\\') >= 0)
                    continue;

                string relativePath = parentPath.Length == 0
                    ? displayName
                    : parentPath + "/" + displayName;

                AndroidJavaObject documentUri = documents.CallStatic<AndroidJavaObject>(
                    "buildDocumentUriUsingTree", treeUri, documentId);
                if (documentUri == null) continue;

                string documentUriString;
                try
                {
                    documentUriString = documentUri.Call<string>("toString");
                }
                finally
                {
                    documentUri.Dispose();
                }

                if (string.Equals(mimeType, "vnd.android.document/directory",
                    StringComparison.OrdinalIgnoreCase))
                {
                    EnumerateDirectory(treeUri, documents, documentId, relativePath, depth + 1);
                }
                else
                {
                    string normalized;
                    if (TryNormalizeRelativePath(relativePath, out normalized))
                        documentUris[normalized] = documentUriString;
                }
            }
        }
        catch (AndroidJavaException ex)
        {
            throw new IOException("Scenarios の子ファイルを列挙できません。", ex);
        }
        finally
        {
            if (cursor != null) cursor.Dispose();
            if (childrenUri != null) childrenUri.Dispose();
            if (resolver != null) resolver.Dispose();
            if (activity != null) activity.Dispose();
        }
    }

    private static AndroidJavaObject GetActivity()
    {
        using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayerForGameActivity"))
            return unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
    }
#endif
}
