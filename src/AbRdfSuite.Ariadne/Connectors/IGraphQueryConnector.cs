using VDS.RDF;

namespace AbRdfSuite.Ariadne.Connectors;

/// <summary>
/// A connector that can also run SPARQL CONSTRUCT and DESCRIBE queries, which answer with a graph and not a table.
/// Kept apart from <see cref="IStoreConnector"/> so existing implementations are unaffected.
/// </summary>
public interface IGraphQueryConnector
{
    /// <summary>Runs a SPARQL CONSTRUCT or DESCRIBE query.</summary>
    /// <param name="sparqlQuery">The query text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resulting graph.</returns>
    Task<IGraph> QueryGraphAsync(string sparqlQuery, CancellationToken cancellationToken = default);
}
