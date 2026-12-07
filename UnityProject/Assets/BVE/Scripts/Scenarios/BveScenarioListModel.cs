using System;
using System.Collections.Generic;

/// <summary>
/// UI-independent scenario list state.
/// Keeps filtering and selection logic out of Unity scene components so the
/// same behavior can be used by touch UI and future keyboard navigation.
/// </summary>
public sealed class BveScenarioListModel
{
    private readonly List<BveScenarioInfo> allScenarios = new List<BveScenarioInfo>();
    private readonly List<BveScenarioInfo> visibleScenarios = new List<BveScenarioInfo>();
    private string filterText = string.Empty;
    private int selectedIndex = -1;

    public IList<BveScenarioInfo> VisibleScenarios
    {
        get { return visibleScenarios.AsReadOnly(); }
    }

    public BveScenarioInfo SelectedScenario
    {
        get
        {
            if (selectedIndex < 0 || selectedIndex >= visibleScenarios.Count)
                return null;
            return visibleScenarios[selectedIndex];
        }
    }

    public int SelectedIndex { get { return selectedIndex; } }
    public string FilterText { get { return filterText; } }

    /// <summary>Returns the visible-list index for an exact scenario instance.</summary>
    public int IndexOf(BveScenarioInfo scenario)
    {
        if (scenario == null) return -1;
        for (int i = 0; i < visibleScenarios.Count; i++)
            if (object.ReferenceEquals(visibleScenarios[i], scenario))
                return i;
        return -1;
    }

    public void SetScenarios(IEnumerable<BveScenarioInfo> scenarios)
    {
        allScenarios.Clear();
        if (scenarios != null)
        {
            foreach (BveScenarioInfo scenario in scenarios)
            {
                if (scenario != null)
                    allScenarios.Add(scenario);
            }
        }

        RebuildVisibleList();
    }

    public void SetFilter(string value)
    {
        filterText = value ?? string.Empty;
        RebuildVisibleList();
    }

    public bool Select(int index)
    {
        if (index < 0 || index >= visibleScenarios.Count)
            return false;

        selectedIndex = index;
        return true;
    }

    public bool SelectNext()
    {
        if (visibleScenarios.Count == 0) return false;
        int next = selectedIndex < 0 ? 0 : (selectedIndex + 1) % visibleScenarios.Count;
        selectedIndex = next;
        return true;
    }

    public bool SelectPrevious()
    {
        if (visibleScenarios.Count == 0) return false;
        int previous = selectedIndex < 0
            ? visibleScenarios.Count - 1
            : (selectedIndex - 1 + visibleScenarios.Count) % visibleScenarios.Count;
        selectedIndex = previous;
        return true;
    }

    private void RebuildVisibleList()
    {
        BveScenarioInfo previouslySelected = SelectedScenario;
        visibleScenarios.Clear();

        string query = filterText.Trim();
        for (int i = 0; i < allScenarios.Count; i++)
        {
            BveScenarioInfo scenario = allScenarios[i];
            if (Matches(scenario, query))
                visibleScenarios.Add(scenario);
        }

        selectedIndex = -1;
        if (previouslySelected != null)
        {
            for (int i = 0; i < visibleScenarios.Count; i++)
            {
                if (object.ReferenceEquals(visibleScenarios[i], previouslySelected))
                {
                    selectedIndex = i;
                    break;
                }
            }
        }

        if (selectedIndex < 0 && visibleScenarios.Count > 0)
            selectedIndex = 0;
    }

    private static bool Matches(BveScenarioInfo scenario, string query)
    {
        if (string.IsNullOrEmpty(query)) return true;

        return Contains(scenario.Title, query) ||
            Contains(scenario.RouteTitle, query) ||
            Contains(scenario.VehicleTitle, query) ||
            Contains(scenario.Author, query) ||
            Contains(scenario.SourceName, query);
    }

    private static bool Contains(string value, string query)
    {
        return !string.IsNullOrEmpty(value) &&
            value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
