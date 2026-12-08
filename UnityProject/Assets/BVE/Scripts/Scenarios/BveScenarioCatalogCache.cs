using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Persistent, per-selected-folder cache for parsed scenario and Vehicle.txt
/// metadata. It avoids repeating SAF traversal and text parsing for seven days.
/// A manual refresh always rebuilds the cache.
/// </summary>
[Serializable]
public sealed class BveScenarioCatalogCacheData
{
    public string TreeUri;
    public int SchemaVersion;
    public long SavedAtUtcTicks;
    public BveScenarioInfo[] Scenarios;
    public BveVehicleCatalogEntry[] Vehicles;
    public string[] Diagnostics;
}

public static class BveScenarioCatalogCache
{
    private const int CurrentSchemaVersion = 3;
    private const double MaximumAgeHours = 24.0 * 7.0;
    private const string CacheFileName = "bve_scenario_catalog_cache.json";

    private static string CachePath
    {
        get { return Path.Combine(Application.persistentDataPath, CacheFileName); }
    }

    public static bool TryLoad(string treeUri, out BveScenarioCatalogCacheData data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(treeUri)) return false;
        try
        {
            string path = CachePath;
            if (!File.Exists(path)) return false;
            FileInfo file = new FileInfo(path);
            if (file.Length <= 0 || file.Length > 64L * 1024L * 1024L)
                return false;

            BveScenarioCatalogCacheData loaded =
                JsonUtility.FromJson<BveScenarioCatalogCacheData>(
                    File.ReadAllText(path));
            if (loaded == null ||
                loaded.SchemaVersion != CurrentSchemaVersion ||
                !string.Equals(loaded.TreeUri, treeUri, StringComparison.Ordinal) ||
                loaded.SavedAtUtcTicks <= 0 ||
                loaded.Scenarios == null || loaded.Vehicles == null)
                return false;

            long ageTicks = DateTime.UtcNow.Ticks - loaded.SavedAtUtcTicks;
            if (ageTicks < 0 ||
                TimeSpan.FromTicks(ageTicks).TotalHours > MaximumAgeHours)
                return false;

            data = loaded;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[BVE Scenario Cache] キャッシュを利用できません: " + ex.Message);
            return false;
        }
    }

    public static void Save(
        string treeUri,
        IList<BveScenarioInfo> scenarios,
        IList<BveVehicleCatalogEntry> vehicles,
        IList<string> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(treeUri) || scenarios == null || vehicles == null)
            return;

        try
        {
            var data = new BveScenarioCatalogCacheData
            {
                TreeUri = treeUri,
                SchemaVersion = CurrentSchemaVersion,
                SavedAtUtcTicks = DateTime.UtcNow.Ticks,
                Scenarios = CopyScenarios(scenarios),
                Vehicles = CopyVehicles(vehicles),
                Diagnostics = CopyStrings(diagnostics)
            };
            string path = CachePath;
            string temporaryPath = path + ".tmp";
            string json = JsonUtility.ToJson(data);
            File.WriteAllText(temporaryPath, json);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporaryPath, path);
            Debug.Log("[BVE Scenario Cache] " + data.Scenarios.Length +
                " 件のシナリオ情報を保存しました。");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[BVE Scenario Cache] 保存できません: " + ex.Message);
        }
    }

    private static BveScenarioInfo[] CopyScenarios(IList<BveScenarioInfo> source)
    {
        var result = new BveScenarioInfo[source.Count];
        for (int i = 0; i < source.Count; i++) result[i] = source[i];
        return result;
    }

    private static BveVehicleCatalogEntry[] CopyVehicles(
        IList<BveVehicleCatalogEntry> source)
    {
        var result = new BveVehicleCatalogEntry[source.Count];
        for (int i = 0; i < source.Count; i++) result[i] = source[i];
        return result;
    }

    private static string[] CopyStrings(IList<string> source)
    {
        if (source == null) return new string[0];
        var result = new string[source.Count];
        for (int i = 0; i < source.Count; i++) result[i] = source[i];
        return result;
    }
}
