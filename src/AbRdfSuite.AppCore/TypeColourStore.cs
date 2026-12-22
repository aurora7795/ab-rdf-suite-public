using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>Keeps the hue a user chose for each entity type in one small JSON file on this computer, next to the type pictures.</summary>
public sealed class TypeColourStore
{
    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="TypeColourStore"/> class.</summary>
    /// <param name="path">The file; created on the first save.</param>
    public TypeColourStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the default store under the user's application data folder.</summary>
    /// <returns>The store.</returns>
    public static TypeColourStore Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "type-colours.json"));

    /// <summary>Reads the saved choices; a missing or damaged file gives none.</summary>
    /// <returns>The hue index by lower-case type name.</returns>
    public IReadOnlyDictionary<string, int> Load()
    {
        try
        {
            return File.Exists(path)
                ? (JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(path)) ?? []).Where(p => p.Value is >= 0 and < 8).ToDictionary(p => p.Key, p => p.Value)
                : new Dictionary<string, int>();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Dictionary<string, int>();
        }
    }

    /// <summary>Writes the choices.</summary>
    /// <param name="choices">The hue index by lower-case type name.</param>
    public void Save(IReadOnlyDictionary<string, int> choices)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(choices));
    }
}
