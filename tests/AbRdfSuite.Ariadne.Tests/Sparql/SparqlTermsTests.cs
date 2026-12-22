using AbRdfSuite.Ariadne.Sparql;
using VDS.RDF.Parsing;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Sparql;

public class SparqlTermsTests
{
    [Fact]
    public void Iri_WrapsValidIri() =>
        Assert.Equal("<http://example.org/a>", SparqlTerms.Iri("http://example.org/a"));

    [Theory]
    [InlineData("not an iri")]
    [InlineData("relative/path")]
    [InlineData("http://example.org/a> } ; DROP ALL ; <http://x")]
    [InlineData("http://example.org/a b")]
    public void Iri_RejectsInvalidOrInjectingText(string text) =>
        Assert.Throws<ArgumentException>(() => SparqlTerms.Iri(text));

    [Fact]
    public void Literal_EscapesQuotesBackslashesAndNewlines()
    {
        Assert.Equal("\"a\\\"b\\\\c\\nd\"", SparqlTerms.Literal("a\"b\\c\nd"));
    }

    [Fact]
    public void Literal_WithInjectionAttempt_StaysInsideTheLiteral()
    {
        var update = SparqlUpdateBuilder.InsertData(
            null,
            [new Triple(SparqlTerms.Iri("http://e/s"), SparqlTerms.Iri("http://e/p"), SparqlTerms.Literal("x\" } ; DROP ALL ; INSERT DATA { <http://e/a> <http://e/b> \"y"))]);

        var parsed = new SparqlUpdateParser().ParseFromString(update);

        Assert.Single(parsed.Commands);
    }

    [Fact]
    public void LanguageLiteral_ValidatesTag()
    {
        Assert.Equal("\"hi\"@en-GB", SparqlTerms.Literal("hi", "en-GB"));
        Assert.Throws<ArgumentException>(() => SparqlTerms.Literal("hi", "en GB"));
    }

    [Fact]
    public void TypedLiteral_EmitsDatatypeExceptForXsdString()
    {
        Assert.Equal("\"1\"^^<http://www.w3.org/2001/XMLSchema#integer>", SparqlTerms.IntegerLiteral(1));
        Assert.Equal("\"a\"", SparqlTerms.TypedLiteral("a", "http://www.w3.org/2001/XMLSchema#string"));
    }

    [Fact]
    public void VariableAndBlankNode_AreValidated()
    {
        Assert.Equal("?x1", SparqlTerms.Variable("x1"));
        Assert.Equal("_:b0", SparqlTerms.BlankNode("b0"));
        Assert.Equal("_:b0", SparqlTerms.BlankNode("_:b0"));
        Assert.Throws<ArgumentException>(() => SparqlTerms.Variable("x y"));
        Assert.Throws<ArgumentException>(() => SparqlTerms.BlankNode("b 0"));
    }
}
