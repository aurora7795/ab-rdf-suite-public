using AbRdfSuite.Ariadne.Dml;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Search;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Search;

public sealed class TabularSearchServiceTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private readonly DmlService _dml;
    private readonly TabularSearchService _search;
    private int _uid;

    public TabularSearchServiceTests()
    {
        _dml = new DmlService(_store, newUid: () => "p" + ++_uid);
        _search = new TabularSearchService(_store);
    }

    public void Dispose() => _store.Dispose();

    private async Task SeedAsync()
    {
        var person = new AriadneEntityType(Ns, "Person");
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "name", DataType = "string" });
        person.EntAttributes.Add(new AriadneAttributeType { AttributeName = "age", DataType = "integer" });
        await _dml.Schema.EntityTypes.AddAsync(person);
        foreach (var (name, age) in new[] { ("Alice", "30"), ("Bob", "9"), ("Carol", "41") })
        {
            var entity = new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Person" };
            entity.Attributes.Add(new AriadneEntityAttribute(Ns, "name", name));
            entity.Attributes.Add(new AriadneEntityAttribute(Ns, "age", age));
            await _dml.Entities.AddAsync(entity);
        }
    }

    private static SimpleSearchQuery Query(params string[] select)
    {
        var query = new SimpleSearchQuery();
        query.EntityTypes.Add(new AriadneEntityType(Ns, "Person"));
        foreach (var name in select)
        {
            query.Attributes.Add(name == "*" ? new AriadneEntityAttribute(true) : new AriadneEntityAttribute(Ns, name, null));
        }

        return query;
    }

    private static void Where(SimpleSearchQuery query, AriadneSearchAttribute condition)
    {
        var filter = new AriadneSearchEntity();
        filter.Attributes.Add(condition);
        query.AndFilters.Add(filter);
    }

    private async Task<List<string>> NamesAsync(SimpleSearchQuery query)
    {
        var result = await _search.ExecuteAsync(query);
        return [.. result.Rows.Select(r => r["name"]!).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task NoSelectListReturnsTheEntityIdentifier()
    {
        await SeedAsync();

        var result = await _search.ExecuteAsync(Query());

        Assert.Equal(["UID"], result.Variables);
        Assert.Equal([Ns + "p1", Ns + "p2", Ns + "p3"], result.Rows.Select(r => r["UID"]!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SelectedAttributesBecomeColumns()
    {
        await SeedAsync();
        var query = Query("name", "age");

        var result = await _search.ExecuteAsync(query);

        Assert.Equal(["name", "age"], result.Variables);
        var alice = Assert.Single(result.Rows, r => r["name"] == "Alice");
        Assert.Equal("30", alice["age"]);
    }

    [Fact]
    public async Task WildcardSelectsUidAndEveryAttributeUnderTheTypePrefix()
    {
        await SeedAsync();

        var result = await _search.ExecuteAsync(Query("*"));

        Assert.Equal(["UID", "Person__age", "Person__name"], result.Variables);
        Assert.Equal(3, result.Rows.Count);
    }

    [Fact]
    public async Task EqualityUsesTheTypedLiteralOfTheAttributeType()
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("age", AriadneOperator.Equality, "30"));

        Assert.Equal(["Alice"], await NamesAsync(query));
        Assert.Contains("\"30\"^^<http://www.w3.org/2001/XMLSchema#integer>", await _search.BuildQueryAsync(query), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NumericComparisonsAreNumericNotLexical()
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("age", AriadneOperator.GreaterThan, "10"));

        Assert.Equal(["Alice", "Carol"], await NamesAsync(query));
    }

    [Theory]
    [InlineData(AriadneOperator.GreaterThanOrEqualTo, "30", new[] { "Alice", "Carol" })]
    [InlineData(AriadneOperator.LessThan, "30", new[] { "Bob" })]
    [InlineData(AriadneOperator.LessThanOrEqualTo, "30", new[] { "Alice", "Bob" })]
    public async Task ComparisonOperatorsFilterAsExpected(AriadneOperator op, string value, string[] expected)
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("age", op, value));

        Assert.Equal(expected, await NamesAsync(query));
    }

    [Fact]
    public async Task BetweenIsInclusiveAtBothEnds()
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("age", AriadneOperator.Between, "9", "30"));

        Assert.Equal(["Alice", "Bob"], await NamesAsync(query));
    }

    [Fact]
    public async Task LikeIsCaseInsensitiveAndNotLikeIsItsComplement()
    {
        await SeedAsync();
        var like = Query("name");
        Where(like, new AriadneSearchAttribute("name", AriadneOperator.Like, "^a"));
        var notLike = Query("name");
        Where(notLike, new AriadneSearchAttribute("name", AriadneOperator.NotLike, "^a"));

        Assert.Equal(["Alice"], await NamesAsync(like));
        Assert.Equal(["Bob", "Carol"], await NamesAsync(notLike));
    }

    [Fact]
    public async Task InAndNotInAreMembershipTests()
    {
        await SeedAsync();
        var inQuery = Query("name");
        Where(inQuery, new AriadneSearchAttribute("name", AriadneOperator.In, ["Alice", "Bob"]));
        var notIn = Query("name");
        Where(notIn, new AriadneSearchAttribute("name", AriadneOperator.NotIn, ["Alice", "Bob"]));

        Assert.Equal(["Alice", "Bob"], await NamesAsync(inQuery));
        Assert.Equal(["Carol"], await NamesAsync(notIn));
    }

    [Fact]
    public async Task UidEqualityMatchesOneEntity()
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("UID", AriadneOperator.Equality, "p2"));

        Assert.Equal(["Bob"], await NamesAsync(query));
    }

    [Fact]
    public async Task FilterValuesCannotInjectSparql()
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("name", AriadneOperator.Equality, "x\" . } ; DROP ALL ; { \""));

        Assert.Empty(await NamesAsync(query));
        Assert.Equal(3, (await _search.ExecuteAsync(Query())).Rows.Count);
    }

    [Fact]
    public async Task FullIriAttributeIsSelectedUnderItsLocalName()
    {
        await SeedAsync();
        var query = new SimpleSearchQuery();
        query.EntityTypes.Add(new AriadneEntityType(Ns, "Person"));
        query.Attributes.Add(new AriadneEntityAttribute(Ns, "name", null));
        query.Attributes.Add(new AriadneEntityAttribute(Ns, Ns + "age", null));

        var result = await _search.ExecuteAsync(query);

        Assert.Equal(["name", "age"], result.Variables);
    }

    [Fact]
    public async Task GeneratedQueryMatchesTheSnapshot()
    {
        await SeedAsync();
        var query = Query("name");
        Where(query, new AriadneSearchAttribute("age", AriadneOperator.GreaterThan, "10"));

        var sparql = await _search.BuildQueryAsync(query);

        const string Body = "?UID <http://www.w3.org/1999/02/22-rdf-syntax-ns#type> <http://example.org/ont#Person> . ?UID <http://example.org/ont#age> ?age . OPTIONAL { ?UID <http://example.org/ont#name> ?name . } FILTER (?age > \"10\"^^<http://www.w3.org/2001/XMLSchema#integer>) . ";
        Assert.Equal("SELECT ?name WHERE { { " + Body + " } UNION { GRAPH ?g { " + Body + " } } }", sparql);
    }

    [Fact]
    public async Task UnknownAliasAndMissingEntityTypeAreRejected()
    {
        await SeedAsync();
        var aliased = Query();
        aliased.Attributes.Add(new AriadneEntityAttribute(Ns, "name", null) { Alias = "nope" });

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _search.BuildQueryAsync(aliased));
        await Assert.ThrowsAsync<ArgumentException>(() => _search.BuildQueryAsync(new SimpleSearchQuery()));
    }

    [Fact]
    public async Task UnknownShortAttributeNameIsRejected()
    {
        await SeedAsync();

        await Assert.ThrowsAsync<AriadneGeneralException>(() => _search.BuildQueryAsync(Query("shoeSize")));
    }

    [Fact]
    public async Task ResultsMapToQueryResultWithUnboundValuesAsNull()
    {
        await SeedAsync();
        await _dml.Attributes.DeleteAsync(Ns, "p2", "age");

        var result = await _search.ExecuteAsync(Query("name", "age"));

        Assert.Null(Assert.Single(result.Rows, r => r["name"] == "Bob")["age"]);
    }
}
