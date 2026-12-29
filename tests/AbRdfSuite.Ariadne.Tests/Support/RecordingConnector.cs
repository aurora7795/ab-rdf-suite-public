using AbRdfSuite.Ariadne.Connectors;

namespace AbRdfSuite.Ariadne.Tests.Support;

/// <summary>Wraps a connector and keeps every query and update it is given, in order.</summary>
internal sealed class RecordingConnector(IStoreConnector inner) : IStoreConnector
{
    public List<string> Sent { get; } = [];

    public Uri? DefaultGraph => inner.DefaultGraph;

    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        Sent.Add("QUERY " + sparqlQuery);
        return inner.QueryAsync(sparqlQuery, cancellationToken);
    }

    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        Sent.Add("UPDATE " + sparqlUpdate);
        return inner.UpdateAsync(sparqlUpdate, cancellationToken);
    }
}
