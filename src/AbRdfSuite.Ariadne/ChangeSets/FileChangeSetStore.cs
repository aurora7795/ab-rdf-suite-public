using System.Text.Json;
using System.Text.RegularExpressions;

namespace AbRdfSuite.Ariadne.ChangeSets;

/// <summary>
/// An <see cref="IChangeSetStore"/> that keeps each change set as a JSON file in a folder, so a server that stages changes and an
/// app or command that reviews them can share them. Files are written to a temporary name first and then moved into place.
/// </summary>
public sealed partial class FileChangeSetStore : IChangeSetStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _directory;

    /// <summary>Initializes a new instance of the <see cref="FileChangeSetStore"/> class.</summary>
    /// <param name="directory">The folder. It is created on the first save.</param>
    public FileChangeSetStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <summary>Gets a value indicating whether <paramref name="id"/> has the shape of a change set identifier (and so is safe to use in a file name).</summary>
    /// <param name="id">The text to check.</param>
    /// <returns><see langword="true"/> for identifiers such as <c>cs-1a2b3c4d</c>.</returns>
    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    /// <inheritdoc />
    public async Task SaveAsync(ChangeSet changeSet, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeSet);
        if (!IsValidId(changeSet.Id))
        {
            throw new ArgumentException($"'{changeSet.Id}' is not a change set identifier.", nameof(changeSet));
        }

        Directory.CreateDirectory(_directory);
        var path = PathOf(changeSet.Id);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(changeSet, Json), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
    }

    /// <inheritdoc />
    public async Task<ChangeSet?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!IsValidId(id) || !File.Exists(PathOf(id)))
        {
            return null;
        }

        var text = await File.ReadAllTextAsync(PathOf(id), cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<ChangeSet>(text, Json);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ChangeSet>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        var sets = new List<ChangeSet>();
        foreach (var file in Directory.EnumerateFiles(_directory, "cs-*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (IsValidId(id) && await GetAsync(id, cancellationToken).ConfigureAwait(false) is { } set)
            {
                sets.Add(set);
            }
        }

        return [.. sets.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id, StringComparer.Ordinal)];
    }

    [GeneratedRegex("^cs-[0-9a-f]{8}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IdPattern();

    private string PathOf(string id) => Path.Combine(_directory, id + ".json");
}
