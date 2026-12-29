using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class ResultViewsTests
{
    private const string Data = "INSERT DATA { <http://example.org/a> <http://example.org/knows> <http://example.org/b> . <http://example.org/a> <http://example.org/name> \"Ann <&>\" }";

    [Theory]
    [InlineData("CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o }", true)]
    [InlineData("PREFIX ex: <http://example.org/>\n# x\ndescribe ex:a", true)]
    [InlineData("PREFIX ex: <http://example.org/> CONSTRUCT { ?s ex:p ?o } WHERE { ?s ?p ?o }", true)]
    [InlineData("SELECT * { ?s ?p ?o }", false)]
    [InlineData("INSERT DATA {}", false)]
    [InlineData("", false)]
    public void Graph_queries_are_told_by_their_first_keyword(string text, bool expected) =>
        Assert.Equal(expected, QueryWorkbench.IsGraphQuery(text));

    [Fact]
    public async Task A_construct_result_is_a_graph_that_can_be_written_as_turtle_rdf_xml_rdf_json_and_n_triples()
    {
        var result = await ConstructAsync();

        Assert.Equal(WorkbenchResultKind.Graph, result.Kind);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal("2 triple(s).", result.Message);
        Assert.Equal(["Grid", "Turtle", "RDF/XML", "RDF/JSON", "N-Triples", "HTML"], ResultView.For(result).Select(v => v.Name));

        Assert.Contains("<http://example.org/b>", ResultView.Turtle.Render(result), StringComparison.Ordinal);
        Assert.Contains("rdf:RDF", ResultView.RdfXml.Render(result), StringComparison.Ordinal);
        Assert.Contains("\"http://example.org/knows\"", ResultView.RdfJson.Render(result), StringComparison.Ordinal);
        Assert.Contains("<http://example.org/a> <http://example.org/knows> <http://example.org/b> .", ResultView.NTriples.Render(result), StringComparison.Ordinal);
        Assert.StartsWith("subject,predicate,object", ResultView.Grid.Render(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Html_escapes_cell_text()
    {
        var html = ResultView.Html.Render(await ConstructAsync());

        Assert.Contains("Ann &lt;&amp;&gt;", html, StringComparison.Ordinal);
        Assert.StartsWith("<table", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_select_result_offers_grid_text_csv_and_html_and_an_ask_offers_text()
    {
        using var store = new LocalStoreConnector();
        await store.UpdateAsync(Data);
        var workbench = new QueryWorkbench(store);

        var table = await workbench.RunAsync("SELECT ?s ?o { ?s <http://example.org/knows> ?o }");
        var ask = await workbench.RunAsync("ASK { ?s ?p ?o }");

        Assert.Equal(["Grid", "Text", "CSV", "HTML", "SPARQL XML", "SPARQL JSON"], ResultView.For(table).Select(v => v.Name));
        Assert.Equal("s\to\r\nhttp://example.org/a\thttp://example.org/b\r\n", ResultView.Text.Render(table));
        Assert.Equal([ResultView.Text, ResultView.SparqlXml, ResultView.SparqlJson], ResultView.For(ask));
        Assert.Equal("true", ResultView.Text.Render(ask));
        Assert.Empty(ResultView.For(null));
        Assert.Equal(string.Empty, ResultView.Turtle.Render(table));
    }

    [Fact]
    public async Task A_select_result_is_written_as_typed_sparql_results_xml_and_json()
    {
        using var store = new LocalStoreConnector();
        await store.UpdateAsync("INSERT DATA { <http://example.org/a> <http://example.org/name> \"Ann\"@en . <http://example.org/a> <http://example.org/age> 7 }");
        var table = await new QueryWorkbench(store).RunAsync("SELECT ?s ?n ?age { ?s <http://example.org/name> ?n . ?s <http://example.org/age> ?age }");

        var xml = ResultView.SparqlXml.Render(table);
        Assert.Contains("<uri>http://example.org/a</uri>", xml, StringComparison.Ordinal);
        Assert.Contains("xml:lang=\"en\"", xml, StringComparison.Ordinal);
        Assert.Contains("datatype=\"http://www.w3.org/2001/XMLSchema#integer\"", xml, StringComparison.Ordinal);

        var json = ResultView.SparqlJson.Render(table);
        Assert.Contains("\"type\": \"uri\"", json, StringComparison.Ordinal);
        Assert.Contains("\"xml:lang\": \"en\"", json, StringComparison.Ordinal);
        Assert.Contains("\"datatype\": \"http://www.w3.org/2001/XMLSchema#integer\"", json, StringComparison.Ordinal);

        var ask = await new QueryWorkbench(store).RunAsync("ASK { ?s ?p ?o }");
        Assert.Contains("<boolean>true</boolean>", ResultView.SparqlXml.Render(ask), StringComparison.Ordinal);
        Assert.Contains("\"boolean\": true", ResultView.SparqlJson.Render(ask), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_result_without_a_typed_result_set_has_no_sparql_results_views()
    {
        var store = new TableOnlyStore();
        var result = await new QueryWorkbench(store).RunAsync("SELECT * { ?s ?p ?o }");

        Assert.DoesNotContain(ResultView.SparqlXml, ResultView.For(result));
        Assert.Equal(string.Empty, ResultView.SparqlXml.Render(result));
    }

    [Fact]
    public async Task A_connection_that_cannot_run_construct_says_so()
    {
        var result = await new QueryWorkbench(new TableOnlyStore()).RunAsync("CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o }");

        Assert.Equal(WorkbenchResultKind.Error, result.Kind);
        Assert.Contains("CONSTRUCT", result.Message, StringComparison.Ordinal);
    }

    private static async Task<WorkbenchResult> ConstructAsync()
    {
        using var store = new LocalStoreConnector();
        await store.UpdateAsync(Data);
        return await new QueryWorkbench(store).RunAsync("CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o }");
    }

    private sealed class TableOnlyStore : IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) => Task.FromResult(QueryResult.Empty);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
