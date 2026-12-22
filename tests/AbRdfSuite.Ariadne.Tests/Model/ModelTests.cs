using AbRdfSuite.Ariadne.Model;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Model;

public class ModelTests
{
    [Fact]
    public void SemanticUri_HasValueEqualityAndJoinsParts()
    {
        var a = new SemanticUri("http://example.org/ont#", "Person");
        var b = new SemanticUri("http://example.org/ont#", "Person");

        Assert.Equal(a, b);
        Assert.Equal("http://example.org/ont#Person", a.FullUri);
        Assert.Equal(a.FullUri, a.ToString());
        Assert.NotEqual(a, new SemanticUri("http://example.org/ont#", "Place"));
    }

    [Fact]
    public void EntityType_StartsWithEmptyEditLists()
    {
        var type = new AriadneEntityType("http://example.org/ont#", "Person");

        Assert.Equal("Person", type.EntityName);
        Assert.Equal("http://example.org/ont#", type.EntityNamespace);
        Assert.Empty(type.EntAttributes);
        Assert.Empty(type.EntAttribsToAdd);
        Assert.Empty(type.EntAttribsToRemove);
        Assert.Empty(type.EntAttribsToModify);
    }

    [Theory]
    [InlineData(null, "Person")]
    [InlineData("", "Person")]
    [InlineData("http://example.org/ont#", " ")]
    public void EntityType_RejectsBlankNames(string? ns, string name)
    {
        Assert.ThrowsAny<ArgumentException>(() => new AriadneEntityType(ns!, name));
    }

    [Fact]
    public void EntityAttribute_KeepsOperatorAndValue()
    {
        var attribute = new AriadneEntityAttribute("http://example.org/ont#", "age", ">", "30");

        Assert.Equal("age", attribute.AttributeName);
        Assert.Equal(">", attribute.OperatorType);
        Assert.Equal("30", attribute.Value);
        Assert.False(attribute.UsedForWildcardSearch);
    }

    [Fact]
    public void EntityAttribute_WildcardNeedsNoName()
    {
        var attribute = new AriadneEntityAttribute(true);

        Assert.True(attribute.UsedForWildcardSearch);
        Assert.Equal(string.Empty, attribute.AttributeName);
    }

    [Fact]
    public void EntityAttribute_RejectsBlankName()
    {
        Assert.ThrowsAny<ArgumentException>(() => new AriadneEntityAttribute("http://example.org/ont#", "", "x"));
    }

    [Fact]
    public void Link_ConstructorMapsAllParts()
    {
        var link = new AriadneLink("ns1", "a", "ns2", "b", "nsl", "knows");

        Assert.Equal(("ns1", "a", "ns2", "b", "nsl", "knows"), (link.FromNamespace, link.FromUid, link.ToNamespace, link.ToUid, link.NamespaceParam, link.LinkDescription));
    }

    [Fact]
    public void Link_RejectsBlankUid()
    {
        Assert.ThrowsAny<ArgumentException>(() => new AriadneLink("ns1", "", "ns2", "b", "nsl", "knows"));
    }

    [Fact]
    public void LinkType_StartsWithEmptyLists()
    {
        var linkType = new AriadneLinkType();

        Assert.Empty(linkType.Domains);
        Assert.Empty(linkType.Ranges);
        Assert.Empty(linkType.DomainsToAdd);
        Assert.Empty(linkType.RangesToRemove);
    }

    [Fact]
    public void SearchAttribute_BetweenKeepsBothBounds()
    {
        var attribute = new AriadneSearchAttribute("age", AriadneOperator.Between, "10", "20");

        Assert.Equal("10", attribute.AttributeValue);
        Assert.Equal("20", attribute.TopAttributeValue);
        Assert.Empty(attribute.InFilter);
    }

    [Fact]
    public void SearchAttribute_InCopiesValues()
    {
        var values = new List<string> { "a", "b" };
        var attribute = new AriadneSearchAttribute("name", AriadneOperator.In, values);
        values.Add("c");

        Assert.Equal(["a", "b"], attribute.InFilter);
        Assert.Null(attribute.AttributeValue);
    }

    [Fact]
    public void SearchAttribute_InRejectsNullList()
    {
        Assert.Throws<ArgumentNullException>(() => new AriadneSearchAttribute("name", AriadneOperator.In, (IEnumerable<string>)null!));
    }

    [Fact]
    public void SimpleSearchQuery_StartsEmpty()
    {
        var query = new SimpleSearchQuery { QueryAs = "q" };

        Assert.Empty(query.Attributes);
        Assert.Empty(query.EntityTypes);
        Assert.Empty(query.AndFilters);
        Assert.Empty(query.OrFilters);
    }
}
