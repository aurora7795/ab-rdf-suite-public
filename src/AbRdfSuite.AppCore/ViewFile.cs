using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>An entity in a saved view and where it sits on the canvas.</summary>
/// <param name="Id">The full IRI of the entity.</param>
/// <param name="X">The centre, horizontally.</param>
/// <param name="Y">The centre, vertically.</param>
public sealed record ViewEntity(string Id, double X, double Y);

/// <summary>A saved view: the entities on the canvas and their places. Links are not saved; they are read from the store when the view is opened.</summary>
/// <param name="Name">The view's name.</param>
/// <param name="Entities">The entities.</param>
/// <param name="Version">The file format version.</param>
public sealed record SavedView(string Name, IReadOnlyList<ViewEntity> Entities, int Version = 1);

/// <summary>Reads and writes view files (JSON, one view per file).</summary>
public static class ViewFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Writes a view to a file, replacing it.</summary>
    /// <param name="path">The file.</param>
    /// <param name="view">The view.</param>
    public static void Save(string path, SavedView view)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(view);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(view, Options));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Tells whether a file is a view saved by the first Morse (XML) rather than a JSON view.</summary>
    /// <param name="path">The file.</param>
    /// <returns><see langword="true"/> when it starts like XML.</returns>
    public static bool IsLegacy(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var reader = new StreamReader(path);
        var buffer = new char[64];
        var count = reader.Read(buffer, 0, buffer.Length);
        return LegacyViewFile.LooksLikeXml(new string(buffer, 0, count));
    }

    /// <summary>Reads a view from a file: JSON, or the XML of the first Morse.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The view.</returns>
    /// <exception cref="FormatException">The file is not a view file, or is of a newer version.</exception>
    public static SavedView Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            var text = File.ReadAllText(path);
            if (LegacyViewFile.LooksLikeXml(text))
            {
                return LegacyViewFile.Parse(text, Path.GetFileNameWithoutExtension(path));
            }

            var view = JsonSerializer.Deserialize<SavedView>(text, Options);
            if (view?.Entities is null)
            {
                throw new FormatException("This is not a Morse view file.");
            }

            return view.Version > 1 ? throw new FormatException("This view was saved by a newer version of Morse.") : view;
        }
        catch (JsonException ex)
        {
            throw new FormatException("This is not a Morse view file: " + ex.Message, ex);
        }
    }
}

/// <summary>A short list of files opened or saved recently, newest first, kept in a JSON file.</summary>
public sealed class RecentFiles
{
    private readonly string path;
    private readonly List<string> items;

    /// <summary>Initializes a new instance of the <see cref="RecentFiles"/> class.</summary>
    /// <param name="path">The JSON file holding the list; it need not exist.</param>
    public RecentFiles(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
        items = Read();
    }

    /// <summary>Gets the default list under the user's application data folder.</summary>
    /// <returns>The list.</returns>
    public static RecentFiles Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "recent-views.json"));

    /// <summary>Gets or sets how many files are kept.</summary>
    public int Limit { get; set; } = 10;

    /// <summary>Gets the files, newest first, leaving out ones that no longer exist.</summary>
    public IReadOnlyList<string> Items => [.. items.Where(File.Exists)];

    /// <summary>Puts a file at the top of the list.</summary>
    /// <param name="file">The file.</param>
    public void Add(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        var full = Path.GetFullPath(file);
        items.RemoveAll(i => string.Equals(i, full, StringComparison.Ordinal));
        items.Insert(0, full);
        if (items.Count > Limit)
        {
            items.RemoveRange(Limit, items.Count - Limit);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(items));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list is a convenience; failing to keep it must not fail a save.
        }
    }

    private List<string> Read()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
