namespace AbRdfSuite.Ariadne.Connectors;

/// <summary>
/// Access to a triple store through the W3C SPARQL 1.1 Protocol. Replaces the legacy <c>IMorseDbConnector</c>:
/// no store-specific members, no hidden transaction state, async with cancellation.
/// </summary>
public interface IStoreConnector
{
    /// <summary>Gets the graph used as the default graph for queries, or <see langword="null"/> for the store default.</summary>
    Uri? DefaultGraph { get; }

    /// <summary>Runs a SPARQL SELECT or ASK query.</summary>
    /// <param name="sparqlQuery">The query text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The tabular result.</returns>
    Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default);

    /// <summary>Runs a SPARQL 1.1 Update request. Multiple operations separated by <c>;</c> are sent as one request.</summary>
    /// <param name="sparqlUpdate">The update text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default);
}
