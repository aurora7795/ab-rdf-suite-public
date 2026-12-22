using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>One statement that was run: what, where, when, how long and how it ended. It holds no secret.</summary>
/// <param name="Text">The statement as run.</param>
/// <param name="Connection">The name of the connection it ran against.</param>
/// <param name="RunAt">When the run started.</param>
/// <param name="ElapsedMilliseconds">How long the request took.</param>
/// <param name="Succeeded">Whether the store answered; <see langword="false"/> for an error or a cancelled run.</param>
/// <param name="Message">The one-line summary (for example <c>3 row(s).</c>) or the error text.</param>
public sealed record RunRecord(string Text, string Connection, DateTimeOffset RunAt, long ElapsedMilliseconds, bool Succeeded, string Message)
{
    /// <summary>Gets the first non-empty line of the statement, for a list.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Summary => Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;

    /// <summary>Gets one line for a list: time, connection, outcome and the first line of the statement.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Display => string.Create(
        CultureInfo.InvariantCulture,
        $"{RunAt.LocalDateTime:yyyy-MM-dd HH:mm:ss} · {Connection} · {(Succeeded ? "ok" : "failed")} · {ElapsedMilliseconds} ms · {Summary}");
}

/// <summary>The runs of the SPARQL workbench, newest first, with search and removal.</summary>
public sealed class RunHistory
{
    /// <summary>Initializes a new instance of the <see cref="RunHistory"/> class.</summary>
    /// <param name="saved">Runs loaded from a store, newest first.</param>
    public RunHistory(IEnumerable<RunRecord>? saved = null) => Items = new ObservableCollection<RunRecord>(saved ?? []);

    /// <summary>Gets the runs, newest first.</summary>
    public ObservableCollection<RunRecord> Items { get; }

    /// <summary>Gets or sets how many runs are kept.</summary>
    public int Limit { get; set; } = 100;

    /// <summary>Adds a run at the top and drops the oldest beyond <see cref="Limit"/>.</summary>
    /// <param name="record">The run.</param>
    public void Add(RunRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        Items.Insert(0, record);
        Trim();
    }

    /// <summary>Drops the oldest runs beyond <see cref="Limit"/>.</summary>
    public void Trim()
    {
        while (Items.Count > Math.Max(0, Limit))
        {
            Items.RemoveAt(Items.Count - 1);
        }
    }

    /// <summary>Finds runs whose statement, connection or message contains every word of a filter, ignoring case.</summary>
    /// <param name="filter">Words separated by spaces; blank matches everything.</param>
    /// <returns>The matching runs, newest first.</returns>
    public IReadOnlyList<RunRecord> Search(string? filter)
    {
        var words = (filter ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. Items.Where(r => words.All(w =>
            r.Text.Contains(w, StringComparison.OrdinalIgnoreCase)
            || r.Connection.Contains(w, StringComparison.OrdinalIgnoreCase)
            || r.Message.Contains(w, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>Removes one run.</summary>
    /// <param name="record">The run.</param>
    /// <returns><see langword="true"/> when it was in the list.</returns>
    public bool Remove(RunRecord record) => Items.Remove(record);

    /// <summary>Removes every run.</summary>
    public void Clear() => Items.Clear();
}

/// <summary>Reads and writes the runs as a JSON file, apart from the workspace file that Morse shares.</summary>
public sealed class RunHistoryStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="RunHistoryStore"/> class.</summary>
    /// <param name="path">The file to use. Its folder is created on the first save.</param>
    public RunHistoryStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the per-user default location of the run history file.</summary>
    /// <returns>A path under the user's application data folder.</returns>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "run-history.json");

    /// <summary>Loads the runs, or none when the file is missing or cannot be read.</summary>
    /// <returns>The runs, newest first.</returns>
    public IReadOnlyList<RunRecord> Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<RunRecord>>(File.ReadAllText(path), Options) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }

    /// <summary>Writes the runs in one step, so a crash cannot leave half a file.</summary>
    /// <param name="runs">The runs to keep.</param>
    public void Save(IEnumerable<RunRecord> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(runs, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
