using System.Net;
using System.Text;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Connectors;

public sealed class SparqlHttpConnectorTests
{
    private static readonly Uri Endpoint = new("http://store.test/ds/sparql");
    private static readonly Uri UpdateEndpoint = new("http://store.test/ds/update");

    private const string SelectJson = """
        {"head":{"vars":["s","name","missing"]},
         "results":{"bindings":[
           {"s":{"type":"uri","value":"http://example.org/a"},"name":{"type":"literal","value":"Alice"}},
           {"s":{"type":"bnode","value":"b0"},"name":{"type":"literal","value":"Bob","xml:lang":"en"}}
         ]}}
        """;

    [Fact]
    public async Task Select_MapsRowsAndLeavesUnboundVariablesNull()
    {
        using var handler = new RecordingHandler("application/sparql-results+json", SelectJson);
        using var client = new HttpClient(handler);
        var connector = new SparqlHttpConnector(client, Endpoint);

        var result = await connector.QueryAsync("SELECT * WHERE { ?s ?p ?o }", CancellationToken.None);

        Assert.Equal(["s", "name", "missing"], result.Variables);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal("http://example.org/a", result.Rows[0]["s"]);
        Assert.Equal("Alice", result.Rows[0]["name"]);
        Assert.Null(result.Rows[0]["missing"]);
        Assert.StartsWith("_:", result.Rows[1]["s"], StringComparison.Ordinal);
        Assert.Equal("Bob", result.Rows[1]["name"]);
        Assert.Null(result.AskResult);
    }

    [Fact]
    public async Task Ask_ReturnsBoolean()
    {
        using var handler = new RecordingHandler("application/sparql-results+json", """{"head":{},"boolean":true}""");
        using var client = new HttpClient(handler);
        var connector = new SparqlHttpConnector(client, Endpoint);

        var result = await connector.QueryAsync("ASK { ?s ?p ?o }", CancellationToken.None);

        Assert.True(result.AskResult);
        Assert.Empty(result.Rows);
    }

    [Fact]
    public async Task Query_SendsDefaultGraphAndQueryText()
    {
        using var handler = new RecordingHandler("application/sparql-results+json", SelectJson);
        using var client = new HttpClient(handler);
        var graph = new Uri("http://example.org/graph");
        var connector = new SparqlHttpConnector(client, Endpoint, defaultGraph: graph);

        await connector.QueryAsync("SELECT * WHERE { ?s ?p ?o }", CancellationToken.None);

        var sent = Uri.UnescapeDataString(handler.LastRequestUriAndBody);
        Assert.Contains("default-graph-uri=" + graph.AbsoluteUri, sent, StringComparison.Ordinal);
        Assert.Contains("SELECT * WHERE { ?s ?p ?o }", sent.Replace('+', ' '), StringComparison.Ordinal);
        Assert.Equal(graph, connector.DefaultGraph);
    }

    [Fact]
    public async Task Update_PostsToUpdateEndpoint()
    {
        using var handler = new RecordingHandler("text/plain", string.Empty);
        using var client = new HttpClient(handler);
        var connector = new SparqlHttpConnector(client, Endpoint, UpdateEndpoint);

        await connector.UpdateAsync("INSERT DATA { <http://e/a> <http://e/p> 1 }", CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.LastMethod);
        Assert.Equal(UpdateEndpoint, handler.LastUri);
        Assert.Contains("INSERT", Uri.UnescapeDataString(handler.LastRequestUriAndBody).Replace('+', ' '), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServerError_IsWrappedInStoreException()
    {
        using var handler = new RecordingHandler("text/plain", "boom", HttpStatusCode.InternalServerError);
        using var client = new HttpClient(handler);
        var connector = new SparqlHttpConnector(client, Endpoint);

        await Assert.ThrowsAsync<StoreException>(
            () => connector.QueryAsync("SELECT * WHERE { ?s ?p ?o }", CancellationToken.None));
        await Assert.ThrowsAsync<StoreException>(
            () => connector.UpdateAsync("CLEAR ALL", CancellationToken.None));
    }

    [Fact]
    public async Task BlankQuery_IsRejected()
    {
        using var handler = new RecordingHandler("text/plain", string.Empty);
        using var client = new HttpClient(handler);
        var connector = new SparqlHttpConnector(client, Endpoint);

        await Assert.ThrowsAsync<ArgumentException>(() => connector.QueryAsync(" ", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => connector.UpdateAsync(string.Empty, CancellationToken.None));
    }

    private sealed class RecordingHandler(string contentType, string body, HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public string LastRequestUriAndBody { get; private set; } = string.Empty;

        public HttpMethod? LastMethod { get; private set; }

        public Uri? LastUri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastMethod = request.Method;
            LastUri = new Uri(request.RequestUri!.GetLeftPart(UriPartial.Path));
            var content = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            LastRequestUriAndBody = request.RequestUri + "\n" + content;
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, contentType),
            };
        }
    }
}
