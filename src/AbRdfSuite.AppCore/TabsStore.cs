using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>One editor tab as kept between runs: no result and no secret.</summary>
/// <param name="Title">The tab title.</param>
/// <param name="ProfileName">The name of the connection the tab uses.</param>
/// <param name="QueryText">The text in the editor.</param>
/// <param name="Syntax">The highlighting name.</param>
public sealed record EditorTabState(string Title, string ProfileName, string QueryText, string Syntax);

/// <summary>The open tabs and which one is in front.</summary>
/// <param name="Tabs">The tabs, left to right.</param>
/// <param name="Active">The index of the tab in front.</param>
public sealed record TabsSession(IReadOnlyList<EditorTabState> Tabs, int Active);

/// <summary>Reads and writes a <see cref="TabsSession"/> as a JSON file, apart from the shared workspace file.</summary>
public sealed class TabsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="TabsStore"/> class.</summary>
    /// <param name="path">The file to use. Its folder is created on the first save.</param>
    public TabsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the per-user default location of the tabs file.</summary>
    /// <returns>A path under the user's application data folder.</returns>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "robinsparql-tabs.json");

    /// <summary>Loads the session, or <see langword="null"/> when the file is missing, empty or cannot be read.</summary>
    /// <returns>The session, or <see langword="null"/>.</returns>
    public TabsSession? Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var loaded = JsonSerializer.Deserialize<TabsSession>(File.ReadAllText(path), Options);
            return loaded is { Tabs.Count: > 0 } ? loaded : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Writes the session; the file is replaced in one step.</summary>
    /// <param name="session">The session to save.</param>
    public void Save(TabsSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(session, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
