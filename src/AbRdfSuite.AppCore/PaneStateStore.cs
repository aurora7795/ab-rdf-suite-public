using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>Remembers which side panes of the Canvas a person has hidden, in one small JSON file on this computer.</summary>
public sealed class PaneStateStore
{
    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="PaneStateStore"/> class.</summary>
    /// <param name="path">The file; created on the first save.</param>
    public PaneStateStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the default store under the user's application data folder.</summary>
    /// <returns>The store.</returns>
    public static PaneStateStore Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "panes.json"));

    /// <summary>Reads the names of the hidden panes; a missing or damaged file hides none.</summary>
    /// <returns>The hidden pane names.</returns>
    public IReadOnlySet<string> LoadHidden()
    {
        try
        {
            return File.Exists(path)
                ? (JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? []).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>();
        }
    }

    /// <summary>Writes the names of the hidden panes.</summary>
    /// <param name="hidden">The hidden pane names.</param>
    public void SaveHidden(IEnumerable<string> hidden)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(hidden.Order(StringComparer.Ordinal).ToArray()));
    }
}
