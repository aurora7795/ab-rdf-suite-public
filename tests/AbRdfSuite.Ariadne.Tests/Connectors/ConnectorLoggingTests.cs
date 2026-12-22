using System.Net;
using System.Text;
using AbRdfSuite.Ariadne.Connectors;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Connectors;

/// <summary>Shows that the connector logs through Microsoft.Extensions.Logging (issue 18).</summary>
public sealed class ConnectorLoggingTests
{
    private static readonly Uri Endpoint = new("http://store.test/ds/sparql");

    [Fact]
    public async Task QueryAndUpdate_AreLoggedAtDebugLevel()
    {
        var logger = new CapturingLogger();
        using var client = new HttpClient(new StubHandler());
        var connector = new SparqlHttpConnector(client, Endpoint, logger: logger);

        await connector.QueryAsync("SELECT * WHERE { ?s ?p ?o }", CancellationToken.None);
        await connector.UpdateAsync("CLEAR ALL", CancellationToken.None);

        Assert.Collection(
            logger.Entries,
            entry =>
            {
                Assert.Equal(LogLevel.Debug, entry.Level);
                Assert.Contains("SELECT * WHERE", entry.Message, StringComparison.Ordinal);
            },
            entry =>
            {
                Assert.Equal(LogLevel.Debug, entry.Level);
                Assert.Contains("CLEAR ALL", entry.Message, StringComparison.Ordinal);
            });
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"head":{"vars":[]},"results":{"bindings":[]}}""", Encoding.UTF8, "application/sparql-results+json"),
            });
    }
}
