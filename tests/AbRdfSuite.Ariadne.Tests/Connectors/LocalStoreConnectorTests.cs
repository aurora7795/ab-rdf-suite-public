using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Model;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Connectors;

public sealed class LocalStoreConnectorTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ab-rdf-suite-tests-" + Guid.NewGuid().ToString("N"));

    public LocalStoreConnectorTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string FilePath => Path.Combine(_directory, "store.nq");

    [Fact]
    public async Task With_a_union_default_graph_queries_see_named_graphs_and_updates_do_not()
    {
        using var store = new LocalStoreConnector(unionDefaultGraph: true);
        await store.UpdateAsync("INSERT DATA { GRAPH <urn:g> { <urn:a> <urn:b> 1 } }");

        Assert.Single((await store.QueryAsync("SELECT * { ?s ?p ?o }")).Rows);
        await store.UpdateAsync("DELETE WHERE { ?s ?p ?o }");
        Assert.Single((await store.QueryAsync("SELECT * { GRAPH ?g { ?s ?p ?o } }")).Rows);
    }

    [Fact]
    public async Task InMemoryStore_AnswersSelectAndAskAfterAnUpdate()
    {
        using var store = new LocalStoreConnector();
        await store.UpdateAsync($"INSERT DATA {{ <{Ns}a> <{Ns}p> \"v\" . GRAPH <{Ns}g> {{ <{Ns}b> <{Ns}p> <{Ns}a> }} }}");

        var select = await store.QueryAsync($"SELECT ?s ?o WHERE {{ GRAPH ?g {{ ?s <{Ns}p> ?o }} }}");
        var ask = await store.QueryAsync($"ASK {{ <{Ns}a> <{Ns}p> \"v\" }}");

        Assert.Equal(Ns + "b", Assert.Single(select.Rows)["s"]);
        Assert.Equal(Ns + "a", select.Rows[0]["o"]);
        Assert.True(ask.AskResult);
        Assert.Null(store.DefaultGraph);
    }

    [Fact]
    public async Task FileStore_PersistsDefaultAndNamedGraphsAcrossInstances()
    {
        using (var first = new LocalStoreConnector(FilePath))
        {
            await first.UpdateAsync($"INSERT DATA {{ <{Ns}a> <{Ns}p> \"plain\" . GRAPH <{Ns}g> {{ <{Ns}b> <{Ns}p> \"named\" }} }}");
        }

        using var second = new LocalStoreConnector(FilePath);
        var result = await second.QueryAsync($"SELECT ?v WHERE {{ {{ ?s <{Ns}p> ?v }} UNION {{ GRAPH ?g {{ ?s <{Ns}p> ?v }} }} }}");

        Assert.Equal(["named", "plain"], result.Rows.Select(r => r["v"]!).Order(StringComparer.Ordinal));
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public async Task FileStore_IsCreatedByTheFirstUpdateAndStartsEmptyWhenMissingOrBlank()
    {
        using (var missing = new LocalStoreConnector(FilePath))
        {
            Assert.False(File.Exists(FilePath));
            Assert.False((await missing.QueryAsync("ASK { ?s ?p ?o }")).AskResult);
            await missing.UpdateAsync($"INSERT DATA {{ <{Ns}a> <{Ns}p> \"v\" }}");
        }

        Assert.True(File.Exists(FilePath));

        var blank = Path.Combine(_directory, "blank.nq");
        await File.WriteAllTextAsync(blank, string.Empty);
        using var empty = new LocalStoreConnector(blank);
        Assert.False((await empty.QueryAsync("ASK { ?s ?p ?o }")).AskResult);
    }

    [Fact]
    public async Task InvalidUpdate_ChangesNeitherTheStoreNorTheFile()
    {
        using var store = new LocalStoreConnector(FilePath);
        await store.UpdateAsync($"INSERT DATA {{ <{Ns}a> <{Ns}p> \"v\" }}");
        var before = await File.ReadAllTextAsync(FilePath);

        await Assert.ThrowsAnyAsync<Exception>(() => store.UpdateAsync($"INSERT DATA {{ <{Ns}b> <{Ns}p> \"v\" }} ; INSERT DATA {{ nonsense"));

        Assert.Equal(before, await File.ReadAllTextAsync(FilePath));
        Assert.False((await store.QueryAsync($"ASK {{ <{Ns}b> ?p ?o }}")).AskResult);
    }

    [Fact]
    public async Task QueryThatIsNotSelectOrAsk_IsRejected()
    {
        using var store = new LocalStoreConnector();

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.QueryAsync("CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o }"));
    }

    [Fact]
    public async Task CancelledCalls_DoNothing()
    {
        using var store = new LocalStoreConnector();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.UpdateAsync($"INSERT DATA {{ <{Ns}a> <{Ns}p> \"v\" }}", cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.QueryAsync("ASK {}", cancelled.Token));
    }

    [Fact]
    public async Task SchemaCreatedThroughDdlSurvivesAReload()
    {
        using (var first = new LocalStoreConnector(FilePath))
        {
            var person = new AriadneEntityType(Ns, "Person");
            person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "name", DataType = "string" });
            await new DdlService(first).EntityTypes.AddAsync(person);
        }

        using var second = new LocalStoreConnector(FilePath);
        var ddl = new DdlService(second);

        Assert.True(await ddl.EntityTypes.ExistsAsync(Ns, "Person"));
        Assert.True(await ddl.AttributeTypes.ExistsAsync(Ns, "name"));
    }
}
