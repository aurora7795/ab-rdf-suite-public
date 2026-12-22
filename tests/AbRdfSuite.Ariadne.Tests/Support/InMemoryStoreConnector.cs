using AbRdfSuite.Ariadne.Connectors;
using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Query;
using VDS.RDF.Query.Datasets;
using VDS.RDF.Update;

namespace AbRdfSuite.Ariadne.Tests.Support;

/// <summary>A real SPARQL 1.1 engine over an in-memory quad store. Updates are parsed, so invalid SPARQL fails the test.</summary>
internal sealed class InMemoryStoreConnector : IStoreConnector, IDisposable
{
    private readonly TripleStore _store = new();
    private readonly InMemoryDataset _dataset;
    private readonly LeviathanQueryProcessor _queries;
    private readonly LeviathanUpdateProcessor _updates;

    public InMemoryStoreConnector()
    {
        _dataset = new InMemoryDataset(_store, unionDefaultGraph: false);
        _queries = new LeviathanQueryProcessor(_dataset);
        _updates = new LeviathanUpdateProcessor(_dataset);
    }

    public Uri? DefaultGraph => null;

    public void Dispose()
    {
        _queries.Dispose();
        _dataset.Dispose();
        _store.Dispose();
    }

    public List<string> Updates { get; } = [];

    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        var query = new SparqlQueryParser().ParseFromString(sparqlQuery);
        var result = _queries.ProcessQuery(query);
        if (result is not SparqlResultSet set)
        {
            throw new InvalidOperationException("Only SELECT and ASK queries are supported.");
        }

        if (query.QueryType == VDS.RDF.Query.SparqlQueryType.Ask)
        {
            return Task.FromResult(new QueryResult([], [], set.Result));
        }

        var variables = set.Variables.ToList();
        var rows = set.Results
            .Select(r => (IReadOnlyDictionary<string, string?>)variables.ToDictionary(v => v, v => Text(r.HasValue(v) ? r[v] : null)))
            .ToList();
        return Task.FromResult(new QueryResult(variables, rows));
    }

    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        Updates.Add(sparqlUpdate);
        _updates.ProcessCommandSet(new SparqlUpdateParser().ParseFromString(sparqlUpdate));
        return Task.CompletedTask;
    }

    /// <summary>Loads Turtle or TriG-like data by running an INSERT DATA update.</summary>
    public Task SeedAsync(string insertData) => UpdateAsync(insertData);

    /// <summary>Returns the graph holding a triple, or <see langword="null"/> when it is nowhere.</summary>
    public string? GraphOf(string s, string p, string o)
    {
        foreach (var graph in _store.Graphs)
        {
            if (graph.GetTriplesWithSubjectPredicate(graph.CreateUriNode(new Uri(s)), graph.CreateUriNode(new Uri(p)))
                .Any(t => t.Object is IUriNode u && u.Uri.AbsoluteUri == o))
            {
                return graph.Name is IUriNode name ? name.Uri.AbsoluteUri : string.Empty;
            }
        }

        return null;
    }

    public int TripleCount => _store.Graphs.Sum(g => g.Triples.Count);

    private static string? Text(INode? node) => node switch
    {
        null => null,
        IUriNode u => u.Uri.AbsoluteUri,
        ILiteralNode l => l.Value,
        IBlankNode b => "_:" + b.InternalID,
        _ => node.ToString(),
    };
}
