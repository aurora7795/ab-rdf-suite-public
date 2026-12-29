using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Transfer;
using VDS.RDF;

namespace AbRdfSuite.AppCore;

/// <summary>What an import or export did, for the status line.</summary>
/// <param name="Succeeded">Whether it worked.</param>
/// <param name="Message">One line for the user; on failure it says the store was not changed when that is so.</param>
public sealed record TransferOutcome(bool Succeeded, string Message);

/// <summary>Imports RDF files into a store and exports store data to files, for the clients' Import and Export buttons. Holds no UI types.</summary>
public static class RdfFileTransfer
{
    /// <summary>The file name patterns the pickers offer.</summary>
    public static IReadOnlyList<string> Patterns { get; } = ["*.ttl", "*.nq", "*.jsonld"];

    /// <summary>Reads a file and adds its triples to the store.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="path">The file; its extension (<c>.ttl</c>, <c>.nq</c>, <c>.jsonld</c>) gives the syntax.</param>
    /// <param name="graph">The graph IRI that receives every triple, or blank to use the graph the file names (or the default graph).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The outcome. A file that does not parse changes nothing in the store.</returns>
    public static async Task<TransferOutcome> ImportAsync(IStoreConnector connector, string path, string? graph, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connector);
        var name = Path.GetFileName(path);
        if (!TryGraph(graph, out var target, out var problem))
        {
            return new TransferOutcome(false, problem);
        }

        if (RdfTransfer.FormatOf(path) is not { } format)
        {
            return new TransferOutcome(false, "Cannot import " + name + ": use a .ttl, .nq or .jsonld file.");
        }

        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            var count = await new RdfTransfer(connector).ImportAsync(text, format, target, cancellationToken).ConfigureAwait(false);
            var changed = RdfTransfer.FindChangedIris(text, format, 3);
            var warning = changed.Count == 0
                ? string.Empty
                : " Warning: the parser stores some IRIs in another form, for example <" + changed[0].Written + "> as <" + changed[0].Stored + ">. Queries must use the stored form.";
            return new TransferOutcome(true, $"Imported {count:N0} triple{(count == 1 ? string.Empty : "s")} from {name}" + (target is null ? "." : " into " + target + ".") + warning);
        }
        catch (RdfException ex)
        {
            return new TransferOutcome(false, $"Could not read {name}: {ex.Message} Nothing was imported.");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return new TransferOutcome(false, $"Import of {name} failed: {Reason(ex)}");
        }
    }

    /// <summary>Writes every triple of a graph, or of the whole store, to a file.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="path">The file to write; its extension gives the syntax.</param>
    /// <param name="graph">The graph IRI to read, or blank for the default graph and every named graph.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The outcome.</returns>
    public static Task<TransferOutcome> ExportGraphAsync(IStoreConnector connector, string path, string? graph, CancellationToken cancellationToken = default) =>
        ExportAsync(path, graph, (transfer, format, target) => transfer.ExportGraphAsync(format, target, cancellationToken), connector, "the data");

    /// <summary>Writes the data of one entity type to a file.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="path">The file to write; its extension gives the syntax.</param>
    /// <param name="entityNamespace">The namespace of the entity type.</param>
    /// <param name="entityName">The entity type.</param>
    /// <param name="graph">The graph IRI to read, or blank for every graph.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The outcome.</returns>
    public static Task<TransferOutcome> ExportEntityTypeAsync(IStoreConnector connector, string path, string entityNamespace, string entityName, string? graph, CancellationToken cancellationToken = default) =>
        ExportAsync(path, graph, (transfer, format, target) => transfer.ExportEntitiesAsync(entityNamespace, entityName, format, target, cancellationToken), connector, entityName);

    private static async Task<TransferOutcome> ExportAsync(string path, string? graph, Func<RdfTransfer, RdfFormat, Uri?, Task<string>> read, IStoreConnector connector, string what)
    {
        ArgumentNullException.ThrowIfNull(connector);
        var name = Path.GetFileName(path);
        if (!TryGraph(graph, out var target, out var problem))
        {
            return new TransferOutcome(false, problem);
        }

        if (RdfTransfer.FormatOf(path) is not { } format)
        {
            return new TransferOutcome(false, "Cannot write " + name + ": use a .ttl, .nq or .jsonld file name.");
        }

        try
        {
            var text = await read(new RdfTransfer(connector), format, target).ConfigureAwait(false);
            await File.WriteAllTextAsync(path, text, new System.Text.UTF8Encoding(false)).ConfigureAwait(false);
            return new TransferOutcome(true, $"Exported {what} to {name}.");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return new TransferOutcome(false, $"Export to {name} failed: {Reason(ex)}");
        }
    }

    private static bool TryGraph(string? text, out Uri? graph, out string problem)
    {
        graph = null;
        problem = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri))
        {
            graph = uri;
            return true;
        }

        problem = "The graph must be an absolute IRI such as http://example.org/graph, or blank.";
        return false;
    }

    // An HTTP timeout surfaces as a cancellation, so a cancellation is reported as either.
    private static string Reason(Exception ex) => ex is OperationCanceledException ? "it was cancelled or the store did not answer in time." : ex.Message;

    private static bool IsExpected(Exception ex) =>
        ex is OperationCanceledException or IOException or UnauthorizedAccessException or StoreException or AriadneGeneralException or HttpRequestException or NotSupportedException or InvalidOperationException;
}
