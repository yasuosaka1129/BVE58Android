using System;
using System.Collections.Generic;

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
