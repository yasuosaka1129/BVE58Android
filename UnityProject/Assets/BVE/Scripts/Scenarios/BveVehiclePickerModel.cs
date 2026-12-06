using System;
using System.Collections.Generic;

/// <summary>
/// UI-independent state for a readable Vehicle.txt selection screen.
/// Supports touch-list selection, text filtering and keyboard navigation
/// without coupling the catalog to a particular Unity UI implementation.
/// </summary>
public sealed class BveVehiclePickerModel
{
    private readonly List<BveVehicleCatalogEntry> allEntries =
        new List<BveVehicleCatalogEntry>();
    private readonly List<BveVehicleCatalogEntry> visibleEntries =
        new List<BveVehicleCatalogEntry>();
    private string filterText = string.Empty;
    private int selectedIndex = -1;

    public IList<BveVehicleCatalogEntry> VisibleEntries
    {
        get { return visibleEntries.AsReadOnly(); }
    }

    public BveVehicleCatalogEntry SelectedEntry
    {
        get
        {
            return selectedIndex >= 0 && selectedIndex < visibleEntries.Count
                ? visibleEntries[selectedIndex] : null;
        }
    }

    public int SelectedIndex { get { return selectedIndex; } }
    public string FilterText { get { return filterText; } }
    public bool HasEntries { get { return visibleEntries.Count > 0; } }

    public string EmptyMessage
    {
        get
        {
            return allEntries.Count == 0
                ? "Scenarios フォルダー内に有効な Vehicle.txt がありません。"
                : "検索条件に一致する Vehicle.txt がありません。";
        }
    }

    public string SelectionSummary
    {
        get
        {
            BveVehicleCatalogEntry entry = SelectedEntry;
            if (entry == null) return "車両が選択されていません。";
            return entry.DisplayName + "\n" + entry.ReadinessLabel +
                "\n" + entry.RelativePath;
        }
    }

    public void SetEntries(IEnumerable<BveVehicleCatalogEntry> entries)
    {
        BveVehicleCatalogEntry previous = SelectedEntry;
        allEntries.Clear();
        if (entries != null)
        {
            foreach (BveVehicleCatalogEntry entry in entries)
                if (entry != null && !string.IsNullOrWhiteSpace(entry.RelativePath))
                    allEntries.Add(entry);
        }
        Rebuild(previous);
    }

    public void SetFilter(string value)
    {
        filterText = value ?? string.Empty;
        Rebuild(SelectedEntry);
    }

    public bool Select(int index)
    {
        if (index < 0 || index >= visibleEntries.Count) return false;
        selectedIndex = index;
        return true;
    }

    public bool SelectNext()
    {
        if (visibleEntries.Count == 0) return false;
        selectedIndex = selectedIndex < 0
            ? 0 : (selectedIndex + 1) % visibleEntries.Count;
        return true;
    }

    public bool SelectPrevious()
    {
        if (visibleEntries.Count == 0) return false;
        selectedIndex = selectedIndex < 0
            ? visibleEntries.Count - 1
            : (selectedIndex - 1 + visibleEntries.Count) % visibleEntries.Count;
        return true;
    }

    private void Rebuild(BveVehicleCatalogEntry previous)
    {
        visibleEntries.Clear();
        string query = filterText.Trim();
        for (int i = 0; i < allEntries.Count; i++)
        {
            BveVehicleCatalogEntry entry = allEntries[i];
            if (query.Length == 0 ||
                Contains(entry.DisplayName, query) ||
                Contains(entry.RelativePath, query) ||
                Contains(entry.ReadinessLabel, query))
                visibleEntries.Add(entry);
        }

        selectedIndex = -1;
        if (previous != null)
        {
            for (int i = 0; i < visibleEntries.Count; i++)
            {
                if (object.ReferenceEquals(previous, visibleEntries[i]))
                {
                    selectedIndex = i;
                    break;
                }
            }
        }
        if (selectedIndex < 0 && visibleEntries.Count > 0)
            selectedIndex = 0;
    }

    private static bool Contains(string value, string query)
    {
        return !string.IsNullOrEmpty(value) &&
            value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
