namespace SnapDeck;

/// <summary>A named set of zones. One design at a time is current, and its zones are the ones in use.</summary>
public sealed record ZoneDesign(string Name, List<Zone> Zones, bool IsCurrent = false);

/// <summary>
/// The saved zone designs. Every change is saved straight away. If saving throws, the change still
/// applies until SnapDeck closes.
/// </summary>
public sealed class ZoneDesigns(ZoneDesignStore store, ZoneStore singleSetStore)
{
    public const string FirstName = "My zones";

    private List<ZoneDesign> _all = [new(FirstName, [.. ZoneEditor.DefaultZones], true)];

    /// <summary>Sorted by name. There is always at least one.</summary>
    public IReadOnlyList<ZoneDesign> All => _all;

    public ZoneDesign Current => _all.First(d => d.IsCurrent);

    /// <summary>Reads the designs, or the single set of zones that versions before designs saved.</summary>
    public void Load(out string? setAsidePath)
    {
        var designs = store.Load(out setAsidePath);
        if (designs is null && setAsidePath is null && singleSetStore.Load(out setAsidePath) is { } zones)
            designs = [new ZoneDesign(FirstName, zones, true)];
        if (designs is not { Count: > 0 })
            return;

        // The file can be edited by hand, so make sure names differ and exactly one design is current.
        var current = Math.Max(0, designs.FindIndex(d => d.IsCurrent));
        var named = new List<ZoneDesign>();
        for (var i = 0; i < designs.Count; i++)
        {
            var name = designs[i].Name;
            for (var number = 2; named.Any(d => IsSameName(d.Name, name)); number++)
                name = $"{designs[i].Name} ({number})";
            named.Add(designs[i] with { Name = name, IsCurrent = i == current });
        }
        _all = Sort(named);
    }

    public bool Contains(string name) => _all.Any(d => IsSameName(d.Name, name));

    public void SetZones(IEnumerable<Zone> zones) => ReplaceCurrent(Current with { Zones = [.. zones] });

    public void Rename(string name) => ReplaceCurrent(Current with { Name = name });

    public void Select(string name)
    {
        if (Contains(name))
            Save(_all.Select(d => d with { IsCurrent = IsSameName(d.Name, name) }));
    }

    /// <summary>Adds a copy of the current design and makes it current.</summary>
    public void AddCopy(string name) =>
        Save([.. _all.Select(d => d with { IsCurrent = false }), new ZoneDesign(name, [.. Current.Zones], true)]);

    /// <summary>Deletes the current design and moves to the next one. The last design can't be deleted.</summary>
    public void DeleteCurrent()
    {
        if (_all.Count < 2)
            return;
        var index = _all.IndexOf(Current);
        var others = _all.Where((_, i) => i != index).ToList();
        var next = Math.Min(index, others.Count - 1);
        Save(others.Select((d, i) => d with { IsCurrent = i == next }));
    }

    private void ReplaceCurrent(ZoneDesign design) => Save(_all.Select(d => d.IsCurrent ? design : d));

    private void Save(IEnumerable<ZoneDesign> designs)
    {
        _all = Sort(designs);
        store.Save(_all);
    }

    private static List<ZoneDesign> Sort(IEnumerable<ZoneDesign> designs) =>
        designs.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    private static bool IsSameName(string a, string b) => a.Equals(b, StringComparison.CurrentCultureIgnoreCase);
}
