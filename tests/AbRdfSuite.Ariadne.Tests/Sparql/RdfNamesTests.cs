using AbRdfSuite.Ariadne.Sparql;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Sparql;

public class RdfNamesTests
{
    [Theory]
    [InlineData("http://example.org/ont#Person", "http://example.org/ont#", "Person")]
    [InlineData("http://example.org/ont/Person", "http://example.org/ont/", "Person")]
    [InlineData("http://example.org/Person", "http://example.org/", "Person")]
    [InlineData("http://example.org", "http://example.org", "")]
    public void SplitIri_SplitsAtHashOrLastSlash(string iri, string ns, string local)
    {
        var (actualNamespace, actualLocal) = RdfNames.SplitIri(iri);

        Assert.Equal(ns, actualNamespace);
        Assert.Equal(local, actualLocal);
    }

    [Fact]
    public void SplitIri_RejectsRelativeText() =>
        Assert.Throws<ArgumentException>(() => RdfNames.SplitIri("Person"));

    [Theory]
    [InlineData("_:b1", true)]
    [InlineData("b1", false)]
    [InlineData(null, false)]
    public void IsBlankNode_RecognisesLabel(string? text, bool expected) =>
        Assert.Equal(expected, RdfNames.IsBlankNode(text));

    [Theory]
    [InlineData("42^^http://www.w3.org/2001/XMLSchema#integer", "42", "http://www.w3.org/2001/XMLSchema#integer")]
    [InlineData("42^^<http://www.w3.org/2001/XMLSchema#integer>", "42", "http://www.w3.org/2001/XMLSchema#integer")]
    public void TryParseTypedLiteral_SplitsLexicalAndDatatype(string text, string lexical, string datatype)
    {
        Assert.True(RdfNames.TryParseTypedLiteral(text, out var actualLexical, out var actualDatatype));
        Assert.Equal(lexical, actualLexical);
        Assert.Equal(datatype, actualDatatype);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("x^^notaniri")]
    [InlineData(null)]
    public void TryParseTypedLiteral_RejectsNonTyped(string? text) =>
        Assert.False(RdfNames.TryParseTypedLiteral(text, out _, out _));

    [Fact]
    public void IsAbsoluteIri_DistinguishesFromRelative()
    {
        Assert.True(RdfNames.IsAbsoluteIri("http://example.org/a"));
        Assert.False(RdfNames.IsAbsoluteIri("a/b"));
    }
}
