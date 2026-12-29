using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Transfer;
using AbRdfSuite.Ariadne.Xml;
using VDS.RDF;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Transfer;

public sealed class RdfTransferTests
{
    private const string Ns = "http://example.org/transfer#";

    public static TheoryData<RdfFormat> Formats => new() { RdfFormat.Turtle, RdfFormat.NQuads, RdfFormat.JsonLd };

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task A_type_exported_in_each_format_imports_into_an_empty_store_unchanged(RdfFormat format)
    {
        using var source = new LocalStoreConnector();
        await SeedAsync(source);

        var document = await new RdfTransfer(source).ExportEntitiesAsync(Ns, "Person", format);

        using var target = new LocalStoreConnector();
        var count = await new RdfTransfer(target).ImportAsync(document, format);

        Assert.True(count >= 6, $"Only {count} triples were read");
        var original = await GraphOfAsync(source, "?s a <" + Ns + "Person> . ?s ?p ?o .");
        var copy = await GraphOfAsync(target, "?s ?p ?o .");
        Assert.Equal(original.Triples.Count, copy.Triples.Count);
        Assert.True(original.Difference(copy).AreEqual, "The imported graph differs from the exported one.");
        Assert.Contains(copy.Triples, t => t.Object is ILiteralNode { Value: "Ann \"the\" <&> é\nline two", Language: "" });
    }

    [Theory]
    [InlineData(RdfFormat.Turtle, "<http://example.org/x> <http://example.org/p> <http://example.org/caf\\u00e9> .", 0)]
    [InlineData(RdfFormat.Turtle, "<http://example.org> <http://example.org/p> <http://example.org/café> .", 2)]
    [InlineData(RdfFormat.NQuads, "<http://EXAMPLE.org/a> <http://example.org/p> <http://example.org/b%7e> .", 2)]
    [InlineData(RdfFormat.JsonLd, "{\"@id\": \"http://example.org\", \"http://example.org/p\": \"http://example.org\"}", 1)]
    [InlineData(RdfFormat.Turtle, "<http://example.org/a> <http://example.org/p> \"a\" .", 0)]
    public void Iris_the_parser_rewrites_are_found_in_the_text(RdfFormat format, string text, int expected) =>
        Assert.Equal(expected, RdfTransfer.FindChangedIris(text, format).Count);

    [Theory]
    [InlineData("<< <http://example.org/a> <http://example.org/b> <http://example.org/c> >> <http://example.org/certainty> \"0.9\" .")]
    [InlineData("<http://example.org/a> <http://example.org/b> <http://example.org/c> {| <http://example.org/src> <http://example.org/x> |} .")]
    public async Task A_quoted_triple_is_refused_before_anything_is_written(string document)
    {
        using var store = new LocalStoreConnector();
        var transfer = new RdfTransfer(store) { BatchSize = 1 };

        // The plain triple that comes first in the annotation form must not reach the store when the document is refused.
        var error = await Assert.ThrowsAsync<NotSupportedException>(() => transfer.ImportAsync(document, RdfFormat.Turtle));

        Assert.Contains("ADR 0012", error.Message, StringComparison.Ordinal);
        var graph = await GraphOfAsync(store, "?s ?p ?o .");
        Assert.Empty(graph.Triples);
    }

    [Theory]
    [InlineData("<http://example.org/a> <http://example.org/b> <<( <http://example.org/a> <http://example.org/b> <http://example.org/c> )>> .")]
    [InlineData("<http://example.org/a> <http://example.org/b> \"hello\"@ar--rtl .")]
    public async Task RDF_1_2_only_syntax_is_a_parse_error_until_the_parser_supports_it(string document)
    {
        using var store = new LocalStoreConnector();

        await Assert.ThrowsAsync<VDS.RDF.Parsing.RdfParseException>(() => new RdfTransfer(store).ImportAsync(document, RdfFormat.Turtle));
    }

    [Fact]
    public async Task Export_leaves_out_other_types_and_can_read_one_graph()
    {
        using var store = new LocalStoreConnector();
        await SeedAsync(store);
        var transfer = new RdfTransfer(store);

        var companies = await transfer.ExportEntitiesAsync(Ns, "Company", RdfFormat.Turtle);
        Assert.Contains("Acme", companies, StringComparison.Ordinal);
        Assert.DoesNotContain("Ann", companies, StringComparison.Ordinal);

        await transfer.ImportAsync("<http://example.org/s> <http://example.org/p> \"in g\" .", RdfFormat.Turtle, new Uri("http://example.org/g"));
        var one = await transfer.ExportGraphAsync(RdfFormat.NQuads, new Uri("http://example.org/g"));
        Assert.Contains("in g", one, StringComparison.Ordinal);
        Assert.DoesNotContain("Acme", one, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_puts_the_triples_in_the_chosen_graph_or_the_graph_the_document_names()
    {
        using var store = new LocalStoreConnector();
        var transfer = new RdfTransfer(store);
        const string Quads = "<http://example.org/a> <http://example.org/p> \"one\" <http://example.org/g1> .\n<http://example.org/b> <http://example.org/p> \"two\" .\n";

        await transfer.ImportAsync(Quads, RdfFormat.NQuads);
        await transfer.ImportAsync("<http://example.org/c> <http://example.org/p> \"three\" .", RdfFormat.Turtle, new Uri("http://example.org/g2"));

        Assert.Equal("1", await CountAsync(store, "GRAPH <http://example.org/g1> { ?s ?p ?o }"));
        Assert.Equal("1", await CountAsync(store, "GRAPH <http://example.org/g2> { ?s ?p ?o }"));
        Assert.Equal("1", await CountAsync(store, "?s ?p ?o"));
    }

    [Fact]
    public async Task A_document_with_blank_nodes_keeps_them_together_and_one_without_is_sent_in_batches()
    {
        using var store = new LocalStoreConnector();
        var transfer = new RdfTransfer(store) { BatchSize = 2 };

        await transfer.ImportAsync("@prefix e: <http://example.org/> . e:a e:knows [ e:name \"Bob\" ; e:age 5 ] .", RdfFormat.Turtle);
        Assert.Equal("1", await CountAsync(store, "?s <http://example.org/knows> ?b . ?b <http://example.org/name> \"Bob\" ; <http://example.org/age> 5"));

        var many = string.Concat(Enumerable.Range(0, 5).Select(i => $"<http://example.org/n{i}> <http://example.org/p> {i} .\n"));
        Assert.Equal(5, await transfer.ImportAsync(many, RdfFormat.Turtle, new Uri("http://example.org/batched")));
        Assert.Equal("5", await CountAsync(store, "GRAPH <http://example.org/batched> { ?s ?p ?o }"));
    }

    [Fact]
    public async Task A_document_that_does_not_parse_changes_nothing_and_says_so()
    {
        using var store = new LocalStoreConnector();

        await Assert.ThrowsAnyAsync<Exception>(() => new RdfTransfer(store).ImportAsync("<a> <b> ", RdfFormat.Turtle));
        await Assert.ThrowsAsync<VDS.RDF.Parsing.RdfParseException>(() => new RdfTransfer(store).ImportAsync("{ not json", RdfFormat.JsonLd));

        Assert.Equal("0", await CountAsync(store, "?s ?p ?o"));
    }

    [Fact]
    public void Formats_are_told_from_file_names()
    {
        Assert.Equal(RdfFormat.Turtle, RdfTransfer.FormatOf("a/b.TTL"));
        Assert.Equal(RdfFormat.NQuads, RdfTransfer.FormatOf("x.nq"));
        Assert.Equal(RdfFormat.JsonLd, RdfTransfer.FormatOf("x.jsonld"));
        Assert.Null(RdfTransfer.FormatOf("x.rdf"));
        Assert.Equal(".jsonld", RdfTransfer.ExtensionOf(RdfFormat.JsonLd));
    }

    [Fact]
    public async Task Export_needs_a_connector_that_can_run_construct()
    {
        using var store = new Support.InMemoryStoreConnector();

        await Assert.ThrowsAsync<NotSupportedException>(() => new RdfTransfer(store).ExportGraphAsync(RdfFormat.Turtle));
    }

    private static async Task SeedAsync(LocalStoreConnector store)
    {
        var session = new AriadneSession(store, new EqlTranslator(), defaultNamespace: Ns);
        await session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (name STRING, age INTEGER); CREATE ENTITY_TYPE Company (title STRING);");
        await session.ExecuteEqlAsync("CREATE DIRECTIONAL_LINK_TYPE worksFor LINKFROM Person, LINKTO Company;");
        await session.ExecuteEqlAsync("CREATE ENTITY Person (name 'Ann', age 40); CREATE ENTITY Person (name 'Bob', age 12); CREATE ENTITY Company (title 'Acme');");
        await store.UpdateAsync("INSERT DATA { <" + Ns + "odd> a <" + Ns + "Person> ; <" + Ns + "name> \"Ann \\\"the\\\" <&> \u00e9\\nline two\" . }");
    }

    private static async Task<IGraph> GraphOfAsync(LocalStoreConnector store, string pattern) =>
        await store.QueryGraphAsync("CONSTRUCT { ?s ?p ?o } WHERE { { " + pattern + " } UNION { GRAPH ?g { " + pattern + " } } }");

    private static async Task<string> CountAsync(LocalStoreConnector store, string pattern)
    {
        var result = await store.QueryAsync("SELECT (COUNT(*) AS ?n) WHERE { " + pattern + " }");
        return result.Rows[0]["n"]!;
    }
}
