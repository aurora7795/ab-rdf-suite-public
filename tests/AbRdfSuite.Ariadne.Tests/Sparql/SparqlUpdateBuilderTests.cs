using AbRdfSuite.Ariadne.Sparql;
using VDS.RDF.Parsing;
using VDS.RDF.Update;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Sparql;

public class SparqlUpdateBuilderTests
{
    private static readonly Uri Graph = new("http://example.org/graph");
    private static readonly Triple Ground = new(
        SparqlTerms.Iri("http://example.org/s"),
        SparqlTerms.Iri("http://example.org/p"),
        SparqlTerms.Literal("o"));

    private static readonly Triple Pattern = new(
        SparqlTerms.Variable("s"),
        SparqlTerms.Iri("http://example.org/p"),
        SparqlTerms.Variable("o"));

    private static SparqlUpdateCommandSet Parse(string update) => new SparqlUpdateParser().ParseFromString(update);

    [Fact]
    public void InsertData_WithGraph_UsesGraphBlockAndIsValidSparql11()
    {
        var update = SparqlUpdateBuilder.InsertData(Graph, [Ground]);

        Assert.Equal("INSERT DATA { GRAPH <http://example.org/graph> { <http://example.org/s> <http://example.org/p> \"o\" . } }", update);
        Assert.Equal(SparqlUpdateCommandType.InsertData, Assert.Single(Parse(update).Commands).CommandType);
    }

    [Fact]
    public void InsertData_WithoutGraph_TargetsDefaultGraph() =>
        Assert.DoesNotContain("GRAPH", SparqlUpdateBuilder.InsertData(null, [Ground]), StringComparison.Ordinal);

    [Fact]
    public void DeleteData_IsValidSparql11() =>
        Assert.Single(Parse(SparqlUpdateBuilder.DeleteData(Graph, [Ground])).Commands);

    [Fact]
    public void DeleteWhere_UsesWithClause()
    {
        var update = SparqlUpdateBuilder.DeleteWhere(Graph, [Pattern], [Pattern]);

        Assert.StartsWith("WITH <http://example.org/graph> DELETE", update, StringComparison.Ordinal);
        Assert.Single(Parse(update).Commands);
    }

    [Fact]
    public void Modify_ReplacesLegacyModifyGraphSyntax()
    {
        var newValue = new Triple(SparqlTerms.Variable("s"), SparqlTerms.Iri("http://example.org/p"), SparqlTerms.Literal("new"));

        var update = SparqlUpdateBuilder.Modify(Graph, [Pattern], [newValue], [Pattern]);

        Assert.DoesNotContain("MODIFY", update, StringComparison.Ordinal);
        Assert.Equal(SparqlUpdateCommandType.Modify, Assert.Single(Parse(update).Commands).CommandType);
    }

    [Fact]
    public void Script_JoinsOperationsIntoOneValidRequest()
    {
        var script = SparqlUpdateBuilder.Script(
        [
            SparqlUpdateBuilder.InsertData(Graph, [Ground]) + " ;",
            string.Empty,
            SparqlUpdateBuilder.DeleteData(Graph, [Ground]),
        ]);

        Assert.Equal(2, Parse(script).Commands.Count());
    }

    [Fact]
    public void InGraph_WrapsOnlyWhenGraphGiven()
    {
        Assert.Equal("?s ?p ?o .", SparqlUpdateBuilder.InGraph(null, "?s ?p ?o ."));
        Assert.Equal("GRAPH <http://example.org/graph> { ?s ?p ?o . }", SparqlUpdateBuilder.InGraph(Graph, "?s ?p ?o ."));
    }
}
