using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Reports;

/// <summary>Ownership reports over the entity graph. Port of the legacy <c>AriadneReports</c>.</summary>
/// <remarks>
/// An entity "owns" every IRI reachable from it by following statements whose object is an IRI, ignoring <c>rdf:type</c>.
/// The legacy engine followed these statements with a loop that did not remember what it had visited, so a cycle never ended
/// and an entity reachable twice was listed twice. Each IRI is now listed once, however it is reached. The reports are
/// computed in the store with a SPARQL 1.1 property path.
/// </remarks>
public sealed class ReportService
{
    private const string NotType = "(!" + "<" + SchemaVocabulary.RdfType + ">)+";

    private readonly IStoreConnector _connector;

    /// <summary>Initializes a new instance of the <see cref="ReportService"/> class.</summary>
    /// <param name="connector">The store to report on.</param>
    public ReportService(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _connector = connector;
    }

    /// <summary>Lists everything an entity owns, directly or through other entities.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The IRIs owned, sorted. The entity itself is never listed, even when a cycle leads back to it.</returns>
    public Task<IReadOnlyList<string>> GetOwnedAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        return SelectAsync($"{entity} {NotType} ?x . FILTER (isIRI(?x) && ?x != {entity})", cancellationToken);
    }

    /// <summary>Lists the owners of an entity, directly or through other entities.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The entity's own IRI first, then every IRI that owns it, sorted.</returns>
    public async Task<IReadOnlyList<string>> GetOwnersAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var iri = DdlContext.Resolve(entityNamespace, uid);
        var owners = await SelectAsync($"?x {NotType} {SparqlTerms.Iri(iri)} . FILTER (isIRI(?x))", cancellationToken).ConfigureAwait(false);
        return [iri, .. owners.Where(owner => owner != iri)];
    }

    private async Task<IReadOnlyList<string>> SelectAsync(string pattern, CancellationToken cancellationToken)
    {
        var query = $"SELECT DISTINCT ?x WHERE {{ {DdlContext.Anywhere(pattern)} }}";
        var result = await _connector.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        return [.. result.Rows.Select(row => row["x"]).OfType<string>().Order(StringComparer.Ordinal)];
    }
}
