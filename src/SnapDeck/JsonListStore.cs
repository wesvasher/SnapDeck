using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnapDeck;

/// <summary>Keeps a list in a JSON file on this PC.</summary>
public abstract class JsonListStore<T>(string path) where T : class
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    protected static string InDataFolder(string fileName) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapDeck", fileName);

    /// <summary>Checks what the serializer can't, such as nulls inside lists.</summary>
    protected abstract bool IsValid(T item);

    /// <summary>
    /// Reads the list, or returns null if nothing usable is saved. An unreadable file is set aside
    /// rather than overwritten, and <paramref name="setAsidePath"/> says where it went.
    /// </summary>
    public List<T>? Load(out string? setAsidePath)
    {
        setAsidePath = null;
        if (!File.Exists(path))
            return null;

        try
        {
            var items = JsonSerializer.Deserialize<List<T?>>(File.ReadAllText(path), Options);
            if (items is null || items.Any(i => i is null || !IsValid(i)))
                throw new JsonException("The file has missing or invalid entries.");
            return items.OfType<T>().ToList();
        }
        catch (JsonException)
        {
            setAsidePath = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bad";
            File.Move(path, setAsidePath);
            return null;
        }
    }

    public void Save(IEnumerable<T> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write a separate file first, so a crash part way through can't damage the saved list.
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(items, Options));
        File.Move(temporary, path, overwrite: true);
    }
}

public sealed class LayoutStore(string path) : JsonListStore<Layout>(path)
{
    public static string DefaultPath { get; } = InDataFolder("layouts.json");

    protected override bool IsValid(Layout layout) => layout.Windows.All(w => w is not null);
}

/// <summary>The single set of zones that SnapDeck saved before it had designs.</summary>
public sealed class ZoneStore(string path) : JsonListStore<Zone>(path)
{
    public static string DefaultPath { get; } = InDataFolder("zones.json");

    protected override bool IsValid(Zone zone) => Zone.IsUsable(zone);
}

public sealed class ZoneDesignStore(string path) : JsonListStore<ZoneDesign>(path)
{
    public static string DefaultPath { get; } = InDataFolder("zone-designs.json");

    protected override bool IsValid(ZoneDesign design) =>
        !string.IsNullOrWhiteSpace(design.Name) && design.Zones.All(Zone.IsUsable);
}
