using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class RdfFileTransferTests : IDisposable
{
    private const string Ns = "http://example.org/files#";
    private readonly string folder = Directory.CreateTempSubdirectory("rdf-transfer-").FullName;

    public static TheoryData<string, string> Documents => new()
    {
        { "data.ttl", "<http://example.org/s> <http://example.org/p> \"one\" ." },
        { "data.nq", "<http://example.org/s> <http://example.org/p> \"one\" <http://example.org/named> ." },
        { "data.jsonld", """{"@id":"http://example.org/s","http://example.org/p":"one"}""" },
    };

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static async Task<string> CountAsync(LocalStoreConnector store) =>
        (await store.QueryAsync("SELECT (COUNT(*) AS ?n) WHERE { { ?s ?p ?o } UNION { GRAPH ?g { ?s ?p ?o } } }")).Rows[0]["n"]!;

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task Each_format_is_imported_and_reports_the_triple_count(string name, string text)
    {
        var path = Path.Combine(folder, name);
        await File.WriteAllTextAsync(path, text);
        using var store = new LocalStoreConnector();

        var outcome = await RdfFileTransfer.ImportAsync(store, path, null);

        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.Contains("Imported 1 triple from " + name, outcome.Message, StringComparison.Ordinal);
        Assert.Equal("1", await CountAsync(store));
    }

    [Fact]
    public async Task An_import_warns_when_the_parser_rewrites_an_iri_and_stays_quiet_otherwise()
    {
        var rewritten = Path.Combine(folder, "rewritten.ttl");
        await File.WriteAllTextAsync(rewritten, "<http://example.org> <http://example.org/p> \"x\" .");
        var stored = Path.Combine(folder, "stored.ttl");
        await File.WriteAllTextAsync(stored, "<http://example.org/s> <http://example.org/p> \"x\" .");
        using var store = new LocalStoreConnector();

        var warned = await RdfFileTransfer.ImportAsync(store, rewritten, null);
        var quiet = await RdfFileTransfer.ImportAsync(store, stored, null);

        Assert.True(warned.Succeeded);
        Assert.Contains("Warning: the parser stores some IRIs in another form, for example <http://example.org> as <http://example.org/>", warned.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Warning", quiet.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_timeout_during_import_or_export_is_reported_not_thrown()
    {
        var path = Path.Combine(folder, "t.ttl");
        await File.WriteAllTextAsync(path, "<http://example.org/s> <http://example.org/p> \"one\" .");
        var store = new TimingOutStore();

        var import = await RdfFileTransfer.ImportAsync(store, path, null);
        var export = await RdfFileTransfer.ExportGraphAsync(store, Path.Combine(folder, "out.ttl"), null);

        Assert.False(import.Succeeded);
        Assert.Contains("did not answer in time", import.Message, StringComparison.Ordinal);
        Assert.False(export.Succeeded);
    }

    private sealed class TimingOutStore : IStoreConnector, IGraphQueryConnector
    {
        public Uri? DefaultGraph => null;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            Task.FromException<QueryResult>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) =>
            Task.FromException(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        public Task<VDS.RDF.IGraph> QueryGraphAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            Task.FromException<VDS.RDF.IGraph>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));
    }

    [Fact]
    public async Task An_iri_the_parser_rewrites_is_reported_after_the_import()
    {
        var path = Path.Combine(folder, "iri.ttl");
        await File.WriteAllTextAsync(path, "<http://example.org> <http://example.org/p> <http://example.org/café> .");
        using var store = new LocalStoreConnector();

        var outcome = await RdfFileTransfer.ImportAsync(store, path, null);

        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.Contains("Warning: the parser stores some IRIs in another form, for example <http://example.org> as <http://example.org/>", outcome.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chosen_graph_receives_the_triples()
    {
        var path = Path.Combine(folder, "g.ttl");
        await File.WriteAllTextAsync(path, "<http://example.org/s> <http://example.org/p> \"one\" .");
        using var store = new LocalStoreConnector();

        var outcome = await RdfFileTransfer.ImportAsync(store, path, "http://example.org/chosen");

        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.Contains("into http://example.org/chosen", outcome.Message, StringComparison.Ordinal);
        var inGraph = await store.QueryAsync("SELECT ?o WHERE { GRAPH <http://example.org/chosen> { ?s ?p ?o } }");
        Assert.Single(inGraph.Rows);
    }

    [Theory]
    [InlineData("bad.ttl", "<http://example.org/s> <http://example.org/p> \"unterminated .")]
    [InlineData("bad.nq", "this is not n-quads")]
    [InlineData("bad.jsonld", "{ not json")]
    public async Task A_malformed_file_reports_an_error_and_leaves_the_store_unchanged(string name, string text)
    {
        var path = Path.Combine(folder, name);
        await File.WriteAllTextAsync(path, text);
        using var store = new LocalStoreConnector();

        var outcome = await RdfFileTransfer.ImportAsync(store, path, null);

        Assert.False(outcome.Succeeded);
        Assert.Contains("Nothing was imported", outcome.Message, StringComparison.Ordinal);
        Assert.Equal("0", await CountAsync(store));
    }

    [Fact]
    public async Task An_unknown_extension_a_missing_file_and_a_bad_graph_are_refused_without_a_change()
    {
        using var store = new LocalStoreConnector();
        var other = Path.Combine(folder, "data.xyz");
        await File.WriteAllTextAsync(other, "x");
        var ttl = Path.Combine(folder, "ok.ttl");
        await File.WriteAllTextAsync(ttl, "<http://example.org/s> <http://example.org/p> \"one\" .");

        Assert.Contains(".ttl, .nq or .jsonld", (await RdfFileTransfer.ImportAsync(store, other, null)).Message, StringComparison.Ordinal);
        Assert.False((await RdfFileTransfer.ImportAsync(store, Path.Combine(folder, "missing.ttl"), null)).Succeeded);
        Assert.Contains("absolute IRI", (await RdfFileTransfer.ImportAsync(store, ttl, "not a graph")).Message, StringComparison.Ordinal);
        Assert.Equal("0", await CountAsync(store));
    }

    [Theory]
    [InlineData("out.ttl")]
    [InlineData("out.nq")]
    [InlineData("out.jsonld")]
    public async Task The_data_of_an_entity_type_is_exported_and_reads_back(string name)
    {
        using var store = new LocalStoreConnector();
        await store.UpdateAsync($"INSERT DATA {{ <{Ns}p1> a <{Ns}Person> ; <{Ns}name> \"Ann\" . <{Ns}c1> a <{Ns}Company> ; <{Ns}title> \"Acme\" . }}");
        var path = Path.Combine(folder, name);

        var outcome = await RdfFileTransfer.ExportEntityTypeAsync(store, path, Ns, "Person", null);

        Assert.True(outcome.Succeeded, outcome.Message);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("Ann", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Acme", text, StringComparison.Ordinal);
        using var copy = new LocalStoreConnector();
        Assert.True((await RdfFileTransfer.ImportAsync(copy, path, null)).Succeeded);
        Assert.Equal("2", await CountAsync(copy));
    }

    [Fact]
    public async Task A_whole_graph_is_exported_and_an_unknown_extension_is_refused()
    {
        using var store = new LocalStoreConnector();
        await store.UpdateAsync("INSERT DATA { GRAPH <http://example.org/g> { <http://example.org/s> <http://example.org/p> \"in g\" } <http://example.org/s> <http://example.org/p> \"default\" }");
        var path = Path.Combine(folder, "g.ttl");

        var outcome = await RdfFileTransfer.ExportGraphAsync(store, path, "http://example.org/g");

        Assert.True(outcome.Succeeded, outcome.Message);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("in g", text, StringComparison.Ordinal);
        Assert.DoesNotContain("default", text, StringComparison.Ordinal);
        Assert.False((await RdfFileTransfer.ExportGraphAsync(store, Path.Combine(folder, "g.xyz"), null)).Succeeded);
    }
}
