using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>What a client remembers between runs: saved connections and query history. It never holds a secret.</summary>
/// <param name="Profiles">The saved connections.</param>
/// <param name="History">Statements run before, newest first.</param>
public sealed record Workspace(IReadOnlyList<ConnectionProfile> Profiles, IReadOnlyList<string> History)
{
    /// <summary>Gets a workspace with the local Fuseki profile and no history.</summary>
    public static Workspace Default { get; } = new([ConnectionProfile.LocalFuseki], []);
}

/// <summary>Reads and writes a <see cref="Workspace"/> as a JSON file.</summary>
public sealed class WorkspaceStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceStore"/> class.</summary>
    /// <param name="path">The file to use. Its folder is created on the first save.</param>
    public WorkspaceStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the per-user default location of the workspace file.</summary>
    /// <returns>A path under the user's application data folder.</returns>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "workspace.json");

    /// <summary>Loads the workspace, or the default one when the file is missing or cannot be read.</summary>
    /// <returns>The workspace; never <see langword="null"/>.</returns>
    public Workspace Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return Workspace.Default;
            }

            var loaded = JsonSerializer.Deserialize<Workspace>(File.ReadAllText(path), Options);
            return loaded is { Profiles.Count: > 0 } ? loaded : Workspace.Default;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            KeepCopyOfUnreadableFile();
            return Workspace.Default;
        }
    }

    /// <summary>Copies a file that could not be read to <c>.unreadable</c> beside it, so the next save does not destroy the only copy.</summary>
    private void KeepCopyOfUnreadableFile()
    {
        try
        {
            File.Copy(path, path + ".unreadable", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The copy is best effort; the original stays in place until the next save.
        }
    }

    /// <summary>Writes the workspace. The file is replaced in one step, so a crash cannot leave half a file.</summary>
    /// <param name="workspace">The workspace to save.</param>
    public void Save(Workspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(workspace, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
