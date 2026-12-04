using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnapDeck;

/// <summary>Keeps saved layouts in a JSON file on this PC.</summary>
public sealed class LayoutStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapDeck", "layouts.json");

    /// <summary>
    /// Reads the saved layouts. An unreadable file is set aside rather than overwritten, and
    /// <paramref name="setAsidePath"/> says where it went.
    /// </summary>
    public List<Layout> Load(out string? setAsidePath)
    {
        setAsidePath = null;
        if (!File.Exists(path))
            return [];

        try
        {
            var layouts = JsonSerializer.Deserialize<List<Layout?>>(File.ReadAllText(path), Options);

            // The serializer checks properties for null, but not the items in a list.
            if (layouts is null || layouts.Any(l => l is null || l.Windows.Any(w => w is null)))
                throw new JsonException("The file has missing entries.");
            return layouts.OfType<Layout>().ToList();
        }
        catch (JsonException)
        {
            setAsidePath = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bad";
            File.Move(path, setAsidePath);
            return [];
        }
    }

    public void Save(IEnumerable<Layout> layouts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write a separate file first, so a crash part way through can't damage the saved layouts.
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(layouts, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
