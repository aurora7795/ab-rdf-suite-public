using System.Globalization;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.AppCore;

/// <summary>
/// Keeps the pictures of entity types in the store as well as on this computer, so a picture set on one computer
/// shows on any other that connects to the same store. Each picture is one <c>foaf:depiction</c> statement on the
/// entity type, holding a <c>data:</c> URI. The local <see cref="TypeImageStore"/> stays the cache the client draws from.
/// </summary>
public static class TypeImageSync
{
    /// <summary>The predicate that holds a type's picture.</summary>
    public const string Depiction = "http://xmlns.com/foaf/0.1/depiction";

    /// <summary>The largest picture file that is kept in the store, in bytes.</summary>
    public const int MaximumBytes = 192 * 1024;

    private const string DataPrefix = "data:image/";

    /// <summary>Writes a picture to the store for an entity type, replacing the old one.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="typeIri">The full IRI of the entity type.</param>
    /// <param name="picturePath">The picture file.</param>
    /// <returns>A task that completes when the store has the picture.</returns>
    /// <exception cref="FormatException">The file is not a known picture type, or is larger than <see cref="MaximumBytes"/>.</exception>
    public static async Task PushAsync(IStoreConnector connector, string typeIri, string picturePath)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentException.ThrowIfNullOrWhiteSpace(typeIri);
        ArgumentException.ThrowIfNullOrWhiteSpace(picturePath);
        var bytes = await File.ReadAllBytesAsync(picturePath).ConfigureAwait(false);
        if (bytes.Length > MaximumBytes)
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"The picture is {bytes.Length / 1024} KB; the store keeps pictures up to {MaximumBytes / 1024} KB. Choose a smaller one."));
        }

        var mime = MimeFor(Path.GetExtension(picturePath)) ?? throw new FormatException("Choose a PNG, JPEG, GIF, BMP or WebP picture.");
        await RemoveAsync(connector, typeIri).ConfigureAwait(false);
        var literal = SparqlTerms.Literal(DataPrefix + mime + ";base64," + Convert.ToBase64String(bytes));
        await connector.UpdateAsync($"INSERT DATA {{ {SparqlTerms.Iri(typeIri)} {SparqlTerms.Iri(Depiction)} {literal} . }}").ConfigureAwait(false);
    }

    /// <summary>Removes the picture of an entity type from the store.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="typeIri">The full IRI of the entity type.</param>
    /// <returns>A task that completes when the picture is gone.</returns>
    public static async Task RemoveAsync(IStoreConnector connector, string typeIri)
    {
        ArgumentNullException.ThrowIfNull(connector);
        var pattern = $"{SparqlTerms.Iri(typeIri)} {SparqlTerms.Iri(Depiction)} ?picture .";
        await connector.UpdateAsync($"DELETE WHERE {{ {pattern} }}").ConfigureAwait(false);
        await connector.UpdateAsync($"DELETE WHERE {{ GRAPH ?g {{ {pattern} }} }}").ConfigureAwait(false);
    }

    /// <summary>
    /// Brings the local pictures and the store's together: pictures the store has are written to the local folder
    /// (the store wins), and local pictures for types the store has none for are written to the store.
    /// </summary>
    /// <param name="connector">The store.</param>
    /// <param name="images">The local pictures.</param>
    /// <param name="typeIris">The full IRIs of the entity types that exist in the store; local pictures of other types are left alone.</param>
    /// <returns>How many pictures were fetched from the store and how many were sent to it.</returns>
    public static async Task<(int Fetched, int Sent)> SyncAsync(IStoreConnector connector, TypeImageStore images, IEnumerable<string> typeIris)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(typeIris);
        var pattern = $"?type {SparqlTerms.Iri(Depiction)} ?picture . FILTER(STRSTARTS(STR(?picture), {SparqlTerms.Literal(DataPrefix)}))";
        var found = await connector.QueryAsync($"SELECT DISTINCT ?type ?picture WHERE {{ {{ {pattern} }} UNION {{ GRAPH ?g {{ {pattern} }} }} }}").ConfigureAwait(false);
        var remote = new HashSet<string>(StringComparer.Ordinal);
        var fetched = 0;
        foreach (var row in found.Rows)
        {
            if (row.GetValueOrDefault("type") is not { Length: > 0 } type || row.GetValueOrDefault("picture") is not { } picture || !TryDecode(picture, out var extension, out var bytes))
            {
                continue;
            }

            remote.Add(type);
            if (images.Get(type) is { } existing && File.ReadAllBytes(existing).AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            images.SetBytes(type, extension, bytes);
            fetched++;
        }

        var sent = 0;
        foreach (var type in typeIris.Distinct(StringComparer.Ordinal))
        {
            if (!remote.Contains(type) && images.Get(type) is { } local && new FileInfo(local).Length <= MaximumBytes)
            {
                await PushAsync(connector, type, local).ConfigureAwait(false);
                sent++;
            }
        }

        return (fetched, sent);
    }

    private static string? MimeFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "png",
        ".jpg" or ".jpeg" => "jpeg",
        ".gif" => "gif",
        ".bmp" => "bmp",
        ".webp" => "webp",
        _ => null,
    };

    private static bool TryDecode(string dataUri, out string extension, out byte[] bytes)
    {
        extension = string.Empty;
        bytes = [];
        var comma = dataUri.IndexOf(";base64,", StringComparison.Ordinal);
        if (!dataUri.StartsWith(DataPrefix, StringComparison.Ordinal) || comma < 0)
        {
            return false;
        }

        var mime = dataUri[DataPrefix.Length..comma];
        extension = mime == "jpeg" ? ".jpg" : "." + mime;
        if (mime is not ("png" or "jpeg" or "gif" or "bmp" or "webp"))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(dataUri[(comma + ";base64,".Length)..]);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
