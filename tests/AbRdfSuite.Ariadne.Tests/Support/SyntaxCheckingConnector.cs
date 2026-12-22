using AbRdfSuite.Ariadne.Connectors;
using VDS.RDF.Parsing;

namespace AbRdfSuite.Ariadne.Tests.Support;

/// <summary>
/// Wraps a connector and parses every query and update it is given with dotNetRDF's SPARQL 1.1 parsers before passing it on,
/// so a test fails on any text that is not valid SPARQL 1.1 whichever store sits behind it.
/// </summary>
internal sealed class SyntaxCheckingConnector(IStoreConnector inner) : IStoreConnector
{
    public int Checked { get; private set; }

    public Uri? DefaultGraph => inner.DefaultGraph;

    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        _ = new SparqlQueryParser().ParseFromString(sparqlQuery);
        Checked++;
        return inner.QueryAsync(sparqlQuery, cancellationToken);
    }

    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        _ = new SparqlUpdateParser().ParseFromString(sparqlUpdate);
        Checked++;
        return inner.UpdateAsync(sparqlUpdate, cancellationToken);
    }
}
