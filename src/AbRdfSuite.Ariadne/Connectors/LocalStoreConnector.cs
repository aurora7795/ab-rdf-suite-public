using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Query;
using VDS.RDF.Query.Datasets;
using VDS.RDF.Update;
using VDS.RDF.Writing;

namespace AbRdfSuite.Ariadne.Connectors;

/// <summary>
/// <see cref="IStoreConnector"/> over an in-process quad store, optionally kept in an N-Quads file. Needs no server, so it suits
/// offline use, demos and tests. Replaces the legacy <c>CsvFileDbConnector</c>, which despite its name held N-Triples.
/// </summary>
/// <remarks>
/// Queries and updates are SPARQL 1.1, run by dotNetRDF's in-memory engine, so they behave as they do against a server.
/// The whole store lives in memory; with a file, every successful update rewrites the file (written to a temporary file first, then moved over the original).
/// A query's default graph holds only the triples outside named graphs, unless the connector is made with <c>unionDefaultGraph</c>,
/// which suits people writing their own queries. Updates always follow the first rule.
/// The connector is safe to share between threads: operations run one at a time. Several processes must not share one file.
/// </remarks>
public sealed class LocalStoreConnector : IStoreConnector, IGraphQueryConnector, IDisposable
{
    private readonly object gate = new();
    private readonly string? path;
    private readonly TripleStore store = new();
    private readonly InMemoryDataset dataset;
    private readonly InMemoryDataset queryDataset;
    private readonly LeviathanQueryProcessor queries;
    private readonly LeviathanUpdateProcessor updates;

    /// <summary>Initializes a new instance of the <see cref="LocalStoreConnector"/> class.</summary>
    /// <param name="path">The N-Quads file to load and keep up to date, or <see langword="null"/> for a store that lives only in memory. The file is created on the first update if it does not exist.</param>
    /// <param name="unionDefaultGraph">Whether a query without a <c>GRAPH</c> clause also matches the triples in named graphs.</param>
    public LocalStoreConnector(string? path = null, bool unionDefaultGraph = false)
    {
        this.path = path;
        if (path is not null && File.Exists(path) && new FileInfo(path).Length > 0)
        {
            new NQuadsParser().Load(store, path);
        }

        dataset = new InMemoryDataset(store, unionDefaultGraph: false);
        queryDataset = unionDefaultGraph ? new InMemoryDataset(store, unionDefaultGraph: true) : dataset;
        queries = new LeviathanQueryProcessor(queryDataset);
        updates = new LeviathanUpdateProcessor(dataset);
    }

    /// <inheritdoc />
    public Uri? DefaultGraph => null;

    /// <inheritdoc />
    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sparqlQuery);
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            var query = new SparqlQueryParser().ParseFromString(sparqlQuery);
            if (queries.ProcessQuery(query) is not SparqlResultSet set)
            {
                throw new InvalidOperationException("Only SELECT and ASK queries are supported.");
            }

            if (query.QueryType == SparqlQueryType.Ask)
            {
                return Task.FromResult(new QueryResult([], [], set.Result, set));
            }

            var variables = set.Variables.ToList();
            var rows = set.Results
                .Select(result => (IReadOnlyDictionary<string, string?>)variables.ToDictionary(v => v, v => Text(result.HasValue(v) ? result[v] : null)))
                .ToList();
            return Task.FromResult(new QueryResult(variables, rows, ResultSet: set));
        }
    }

    /// <inheritdoc />
    public Task<IGraph> QueryGraphAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sparqlQuery);
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            var query = new SparqlQueryParser().ParseFromString(sparqlQuery);
            if (queries.ProcessQuery(query) is not IGraph graph)
            {
                throw new InvalidOperationException("The query did not produce a graph.");
            }

            return Task.FromResult(graph);
        }
    }

    /// <inheritdoc />
    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sparqlUpdate);
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            // Parsing the whole request first means a syntax error changes nothing.
            var commands = new SparqlUpdateParser().ParseFromString(sparqlUpdate);
            updates.ProcessCommandSet(commands);
            Save();
        }

        return Task.CompletedTask;
    }

    /// <summary>Releases the in-memory store.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            queries.Dispose();
            if (queryDataset != dataset)
            {
                queryDataset.Dispose();
            }

            dataset.Dispose();
            store.Dispose();
        }
    }

    private static string? Text(INode? node) => node switch
    {
        null => null,
        IUriNode uri => uri.Uri.AbsoluteUri,
        ILiteralNode literal => literal.Value,
        IBlankNode blank => "_:" + blank.InternalID,
        _ => node.ToString(),
    };

    private void Save()
    {
        if (path is null)
        {
            return;
        }

        var temporary = path + ".tmp";
        using (var writer = new StreamWriter(temporary, append: false, new System.Text.UTF8Encoding(false)))
        {
            new NQuadsWriter().Save(store, writer);
        }

        File.Move(temporary, path, overwrite: true);
    }
}
