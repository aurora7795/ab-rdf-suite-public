using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VDS.RDF;
using VDS.RDF.Query;
using VDS.RDF.Update;

namespace AbRdfSuite.Ariadne.Connectors;

/// <summary>
/// <see cref="IStoreConnector"/> for any SPARQL 1.1 Protocol endpoint (Apache Jena Fuseki, Oxigraph, GraphDB, Virtuoso and others).
/// Authentication, timeouts and TLS are configured on the supplied <see cref="HttpClient"/>; this class stores no credentials.
/// </summary>
public sealed partial class SparqlHttpConnector : IStoreConnector, IGraphQueryConnector
{
    private readonly SparqlQueryClient queryClient;
    private readonly SparqlUpdateClient updateClient;
    private readonly ILogger logger;

    /// <summary>Initializes a new instance of the <see cref="SparqlHttpConnector"/> class.</summary>
    /// <param name="httpClient">Client used for all requests. Owned by the caller.</param>
    /// <param name="queryEndpoint">The SPARQL query endpoint.</param>
    /// <param name="updateEndpoint">The SPARQL update endpoint; defaults to <paramref name="queryEndpoint"/>.</param>
    /// <param name="defaultGraph">Optional default graph for queries.</param>
    /// <param name="logger">Optional logger.</param>
    public SparqlHttpConnector(
        HttpClient httpClient,
        Uri queryEndpoint,
        Uri? updateEndpoint = null,
        Uri? defaultGraph = null,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(queryEndpoint);

        DefaultGraph = defaultGraph;
        this.logger = logger ?? NullLogger.Instance;
        queryClient = new SparqlQueryClient(httpClient, queryEndpoint);
        if (defaultGraph is not null)
        {
            queryClient.DefaultGraphs.Add(defaultGraph.AbsoluteUri);
        }

        updateClient = new SparqlUpdateClient(httpClient, updateEndpoint ?? queryEndpoint);
    }

    /// <inheritdoc/>
    public Uri? DefaultGraph { get; }

    /// <inheritdoc/>
    public async Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sparqlQuery);
        LogQuery(sparqlQuery);

        SparqlResultSet results;
        try
        {
            results = await queryClient.QueryWithResultSetAsync(sparqlQuery, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RdfException or HttpRequestException)
        {
            throw new StoreException("The SPARQL query failed: " + ex.Message, ex);
        }

        if (results.ResultsType == SparqlResultsType.Boolean)
        {
            return new QueryResult([], [], results.Result, ResultSet: results);
        }

        var variables = results.Variables.ToList();
        var rows = new List<IReadOnlyDictionary<string, string?>>(results.Count);
        foreach (var solution in results)
        {
            var row = new Dictionary<string, string?>(variables.Count);
            foreach (var variable in variables)
            {
                row[variable] = solution.TryGetValue(variable, out var node) ? NodeText(node) : null;
            }

            rows.Add(row);
        }

        return new QueryResult(variables, rows, ResultSet: results);
    }

    /// <inheritdoc/>
    public async Task<IGraph> QueryGraphAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sparqlQuery);
        LogQuery(sparqlQuery);

        try
        {
            return await queryClient.QueryWithResultGraphAsync(sparqlQuery, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RdfException or HttpRequestException)
        {
            throw new StoreException("The SPARQL query failed: " + ex.Message, ex);
        }
    }

    /// <inheritdoc/>
    public async Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sparqlUpdate);
        LogUpdate(sparqlUpdate);

        try
        {
            await updateClient.UpdateAsync(sparqlUpdate, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RdfException or HttpRequestException)
        {
            throw new StoreException("The SPARQL update failed: " + ex.Message, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Executing SPARQL query: {Query}")]
    private partial void LogQuery(string query);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Executing SPARQL update: {Update}")]
    private partial void LogUpdate(string update);

    private static string? NodeText(INode? node) => node switch
    {
        null => null,
        IUriNode uri => uri.Uri.AbsoluteUri,
        ILiteralNode literal => literal.Value,
        IBlankNode blank => "_:" + blank.InternalID,
        _ => node.ToString(),
    };
}
