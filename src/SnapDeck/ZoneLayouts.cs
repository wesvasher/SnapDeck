namespace SnapDeck;

/// <summary>A named set of zones. One layout at a time is current, and its zones are the ones in use.</summary>
public sealed record ZoneLayout(string Name, List<Zone> Zones, bool IsCurrent = false);

/// <summary>
/// The saved layouts. Every change is saved straight away. If saving throws, the change still
/// applies until SnapDeck closes.
/// </summary>
public sealed class ZoneLayouts(ZoneLayoutStore store, ZoneStore singleSetStore)
{
    public const string FirstName = "My layout";

    private List<ZoneLayout> _all = [new(FirstName, [.. ZoneEditor.DefaultZones], true)];

    /// <summary>Sorted by name. There is always at least one.</summary>
    public IReadOnlyList<ZoneLayout> All => _all;

    public ZoneLayout Current => _all.First(l => l.IsCurrent);

    /// <summary>Reads the layouts, or the single set of zones that versions before layouts saved.</summary>
    public void Load(out string? setAsidePath)
    {
        var layouts = store.Load(out setAsidePath);
        if (layouts is null && setAsidePath is null && singleSetStore.Load(out setAsidePath) is { } zones)
            layouts = [new ZoneLayout(FirstName, zones, true)];
        if (layouts is not { Count: > 0 })
            return;

        // The file can be edited by hand, so make sure names differ and exactly one layout is current.
        var current = Math.Max(0, layouts.FindIndex(l => l.IsCurrent));
        var named = new List<ZoneLayout>();
        for (var i = 0; i < layouts.Count; i++)
        {
            var name = layouts[i].Name;
            for (var number = 2; named.Any(l => IsSameName(l.Name, name)); number++)
                name = $"{layouts[i].Name} ({number})";
            named.Add(layouts[i] with { Name = name, IsCurrent = i == current });
        }
        _all = Sort(named);
    }

    public bool Contains(string name) => _all.Any(l => IsSameName(l.Name, name));

    public void SetZones(IEnumerable<Zone> zones) => ReplaceCurrent(Current with { Zones = [.. zones] });

    public void Rename(string name) => ReplaceCurrent(Current with { Name = name });

    public void Select(string name)
    {
        if (Contains(name))
            Save(_all.Select(l => l with { IsCurrent = IsSameName(l.Name, name) }));
    }

    /// <summary>Adds a copy of the current layout and makes it current.</summary>
    public void AddCopy(string name) =>
        Save([.. _all.Select(l => l with { IsCurrent = false }), new ZoneLayout(name, [.. Current.Zones], true)]);

    /// <summary>Deletes the current layout and moves to the next one. The last layout can't be deleted.</summary>
    public void DeleteCurrent()
    {
        if (_all.Count < 2)
            return;
        var index = _all.IndexOf(Current);
        var others = _all.Where((_, i) => i != index).ToList();
        var next = Math.Min(index, others.Count - 1);
        Save(others.Select((l, i) => l with { IsCurrent = i == next }));
    }

    private void ReplaceCurrent(ZoneLayout layout) => Save(_all.Select(l => l.IsCurrent ? layout : l));

    private void Save(IEnumerable<ZoneLayout> layouts)
    {
        _all = Sort(layouts);
        store.Save(_all);
    }

    private static List<ZoneLayout> Sort(IEnumerable<ZoneLayout> layouts) =>
        layouts.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    private static bool IsSameName(string a, string b) => a.Equals(b, StringComparison.CurrentCultureIgnoreCase);
}
