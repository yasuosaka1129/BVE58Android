using System;
using System.Collections.Generic;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

/// <summary>
/// Application-level session for browsing Scenarios and opening a selected
/// scenario in the Unity world. UI code supplies the selected indexes; this
/// class owns the catalog/tree/launch sequence so Android and test adapters
/// follow the same path.
/// </summary>
public sealed class BveScenarioSession
{
    private IBveScenarioTree scenarioTree;
    private readonly List<BveScenarioInfo> scenarios = new List<BveScenarioInfo>();

    public IList<BveScenarioInfo> Scenarios
    {
        get { return scenarios.AsReadOnly(); }
    }

    public bool IsAttached
    {
        get { return scenarioTree != null; }
    }

    public void AttachTree(IBveScenarioTree tree)
    {
        if (tree == null) throw new ArgumentNullException(nameof(tree));
        scenarioTree = tree;
        scenarios.Clear();
    }


    /// <summary>
    /// Attaches a SAF tree URI only when Android confirms that this app already
    /// holds persisted read permission for that exact URI. The folder-picker
    /// flow must call takePersistableUriPermission before invoking this method.
    /// </summary>
    public void AttachPersistedAndroidTreeUri(string treeUriString)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (string.IsNullOrWhiteSpace(treeUriString))
            throw new ArgumentException("SAF Tree URI が空です。", nameof(treeUriString));

        AndroidJavaObject activity = null;
        AndroidJavaObject resolver = null;
        AndroidJavaObject permissions = null;
        AndroidJavaClass uriClass = null;
        AndroidJavaObject requestedUri = null;
        try
        {
            activity = GetCurrentActivity();
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            permissions = resolver.Call<AndroidJavaObject>("getPersistedUriPermissions");
            uriClass = new AndroidJavaClass("android.net.Uri");
            requestedUri = uriClass.CallStatic<AndroidJavaObject>("parse", treeUriString);

            bool found = false;
            int count = permissions.Call<int>("size");
            for (int i = 0; i < count; i++)
            {
                AndroidJavaObject permission = null;
                AndroidJavaObject grantedUri = null;
                try
                {
                    permission = permissions.Call<AndroidJavaObject>("get", i);
                    if (permission == null ||
                        !permission.Call<bool>("isReadPermission"))
                        continue;

                    grantedUri = permission.Call<AndroidJavaObject>("getUri");
                    if (grantedUri == null) continue;
                    bool sameUri = requestedUri.Call<bool>("equals", grantedUri);
                    if (sameUri)
                    {
                        found = true;
                        break;
                    }
                }
                finally
                {
                    if (grantedUri != null) grantedUri.Dispose();
                    if (permission != null) permission.Dispose();
                }
            }

            if (!found)
                throw new UnauthorizedAccessException(
                    "この Scenarios フォルダーへの永続的な読み取り権限がありません。フォルダーを選び直してください。");

            AttachTree(new BveAndroidSafScenarioTree(treeUriString));
        }
        catch (AndroidJavaException ex)
        {
            throw new InvalidOperationException(
                "Android の Scenarios フォルダー権限を確認できませんでした。", ex);
        }
        finally
        {
            if (requestedUri != null) requestedUri.Dispose();
            if (uriClass != null) uriClass.Dispose();
            if (permissions != null) permissions.Dispose();
            if (resolver != null) resolver.Dispose();
            if (activity != null) activity.Dispose();
        }
#else
        throw new PlatformNotSupportedException(
            "SAF Tree URI の権限確認は Android Player 上でのみ利用できます。");
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private static AndroidJavaObject GetCurrentActivity()
    {
        using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            return unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
    }
#endif

    public void DetachTree()
    {
        scenarioTree = null;
        scenarios.Clear();
    }

    public List<BveScenarioInfo> RefreshCatalog()
    {
        if (scenarioTree == null)
            throw new InvalidOperationException("Scenarios フォルダーが選択されていません。");

        List<BveScenarioInfo> scanned = BveScenarioCatalog.Scan(scenarioTree);
        scenarios.Clear();
        scenarios.AddRange(scanned);
        return new List<BveScenarioInfo>(scenarios);
    }

    public BveScenarioWorldLoadResult OpenScenario(
        int scenarioIndex,
        int routeIndex,
        int vehicleIndex,
        BveWorldRuntime world)
    {
        var result = new BveScenarioWorldLoadResult();
        if (scenarioTree == null)
        {
            result.Diagnostics.Add("Scenarios フォルダーが選択されていません。");
            return result;
        }
        if (scenarioIndex < 0 || scenarioIndex >= scenarios.Count)
        {
            result.Diagnostics.Add("シナリオの選択番号が不正です。");
            return result;
        }

        BveScenarioInfo selected = scenarios[scenarioIndex];
        result = BveScenarioWorldLauncher.Open(
            selected, routeIndex, vehicleIndex, scenarioTree, world);
        return result;
    }
}
