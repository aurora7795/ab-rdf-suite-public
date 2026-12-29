using System.Xml.Linq;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.NetworkSearch;

public sealed class NetworkSearchTests : IAsyncLifetime, IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private readonly NetworkSearchService _service;
    private int _uid;

    public NetworkSearchTests()
    {
        _service = new NetworkSearchService(_store);
    }

    public void Dispose() => _store.Dispose();

    public Task DisposeAsync() => Task.CompletedTask;

    private AriadneSession Session() => new(_store, new EqlTranslator(), newUid: () => "e" + ++_uid, defaultNamespace: Ns);

    private async Task<XElement> RunAsync(string eql) => XDocument.Parse(await Session().ExecuteEqlAsync(eql)).Root!;

    // e1 Ann (30, born 1990-05-17T08:30), e2 Bob (20), e3 Cat (45), e4 Ford.  Ann owns Ford; Ann knows Bob; Bob knows Cat.
    public async Task InitializeAsync() => await RunAsync($"""
        CREATE ENTITY_TYPE Person (name STRING, age INTEGER, born DATETIME);
        CREATE ENTITY_TYPE Vehicle (make STRING);
        CREATE DIRECTIONAL_LINK_TYPE owns LINKFROM Person, LINKTO Vehicle;
        CREATE NON_DIRECTIONAL_LINK_TYPE knows LINKFROM Person, LINKTO Person;
        CREATE ENTITY Person (http://www.w3.org/2000/01/rdf-schema#label 'Ann', name 'Ann', age 30, born '1990-05-17T08:30:00');
        CREATE ENTITY Person (http://www.w3.org/2000/01/rdf-schema#label 'Bob', name 'Bob', age 20);
        CREATE ENTITY Person (http://www.w3.org/2000/01/rdf-schema#label 'Cat', name 'Cat', age 45);
        CREATE ENTITY Vehicle (http://www.w3.org/2000/01/rdf-schema#label 'Ford', make 'Ford');
        CREATE LINK owns LINKFROM e1, LINKTO e4;
        CREATE LINK knows LINKFROM e1, LINKTO e2;
        CREATE LINK knows LINKFROM e2, LINKTO e3;
        """);

    private static NetworkSearchEntity Entity(string alias, string type, params NetworkSearchCondition[] conditions)
    {
        var entity = new NetworkSearchEntity { Alias = alias, EntityType = type };
        foreach (var condition in conditions)
        {
            entity.Conditions.Add(condition);
        }

        return entity;
    }

    private static NetworkSearchQuery Query(IEnumerable<NetworkSearchEntity> entities, params NetworkSearchLink[] links)
    {
        var query = new NetworkSearchQuery { Namespace = Ns };
        foreach (var entity in entities)
        {
            query.Entities.Add(entity);
        }

        foreach (var link in links)
        {
            query.Links.Add(link);
        }

        return query;
    }

    [Fact]
    public async Task Fixed_directional_link_finds_the_network_in_the_right_direction_only()
    {
        var link = new NetworkSearchLink { FromAlias = "p", ToAlias = "v", Description = Ns + "owns" };
        var forward = await _service.ExecuteAsync(Query([Entity("p", Ns + "Person"), Entity("v", Ns + "Vehicle")], link));
        var result = Assert.Single(forward);
        Assert.Equal([Ns + "e1", Ns + "e4"], result.Entities.Select(e => e.Iri));
        Assert.Equal(["Ann", "Ford"], result.Entities.Select(e => e.Label));
        Assert.Equal(new NetworkResultLink(Ns + "e1", Ns + "e4", "owns"), Assert.Single(result.Links));

        var backward = new NetworkSearchLink { FromAlias = "v", ToAlias = "p", Description = Ns + "owns" };
        Assert.Empty(await _service.ExecuteAsync(Query([Entity("p", Ns + "Person"), Entity("v", Ns + "Vehicle")], backward)));
    }

    [Fact]
    public async Task Non_directional_link_reports_the_direction_it_was_found_in()
    {
        var link = new NetworkSearchLink { FromAlias = "v", ToAlias = "p", Description = Ns + "owns", NonDirectional = true };
        var result = Assert.Single(await _service.ExecuteAsync(Query([Entity("v", Ns + "Vehicle"), Entity("p", Ns + "Person")], link)));
        Assert.Equal(new NetworkResultLink(Ns + "e1", Ns + "e4", "owns"), Assert.Single(result.Links));
    }

    [Fact]
    public async Task Wildcard_link_and_type_match_every_object_property()
    {
        var link = new NetworkSearchLink { FromAlias = "a", ToAlias = "b", Description = "*" };
        var results = await _service.ExecuteAsync(Query([Entity("a", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Ann")), Entity("b", "*")], link));
        Assert.Equal([Ns + "e4", Ns + "e2"], results.Select(r => r.Entities[1].Iri).OrderDescending(StringComparer.Ordinal));
        Assert.Contains(results, r => r.Links[0].Description == "owns");
        Assert.Contains(results, r => r.Links[0].Description == "knows");
    }

    [Theory]
    [InlineData(11)]
    [InlineData(100000)]
    public async Task Elastic_links_beyond_the_hop_limit_are_refused_before_planning(int hops)
    {
        var link = new NetworkSearchLink { FromAlias = "a", ToAlias = "c", IsElastic = true, NonDirectional = true, MaximumHops = hops };

        var error = await Assert.ThrowsAsync<AriadneGeneralException>(() => _service.BuildQueriesAsync(Query([Entity("a", "*"), Entity("c", "*")], link)));

        Assert.Contains("at most 10 hops", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Elastic_links_that_multiply_into_too_many_queries_are_refused()
    {
        NetworkSearchLink Link() => new() { FromAlias = "a", ToAlias = "c", IsElastic = true, NonDirectional = true, MaximumHops = 10 };

        var error = await Assert.ThrowsAsync<AriadneGeneralException>(() => _service.BuildQueriesAsync(Query([Entity("a", "*"), Entity("c", "*")], Link(), Link(), Link(), Link())));

        Assert.Contains("more than 1000 queries", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_longest_allowed_elastic_link_still_plans()
    {
        var link = new NetworkSearchLink { FromAlias = "a", ToAlias = "c", IsElastic = true, NonDirectional = true, MaximumHops = 10 };

        Assert.Equal(10, (await _service.BuildQueriesAsync(Query([Entity("a", "*"), Entity("c", "*")], link))).Count);
    }

    [Fact]
    public void A_hop_count_that_is_not_a_number_is_an_ariadne_error()
    {
        Assert.Throws<AriadneGeneralException>(() => AbRdfSuite.Ariadne.Xml.NetworkSearchXml.ElasticLink("a", "c", "99999999999"));
    }

    [Fact]
    public async Task Elastic_link_finds_paths_of_each_length_up_to_the_maximum()
    {
        var oneHop = new NetworkSearchLink { FromAlias = "a", ToAlias = "c", IsElastic = true, NonDirectional = true, MaximumHops = 1 };
        var entities = new[] { Entity("a", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Ann")), Entity("c", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Cat")) };
        Assert.Empty(await _service.ExecuteAsync(Query(entities, oneHop)));

        var threeHops = new NetworkSearchLink { FromAlias = "a", ToAlias = "c", IsElastic = true, NonDirectional = true, MaximumHops = 3 };
        var result = Assert.Single(await _service.ExecuteAsync(Query(entities, threeHops)));
        Assert.Equal([Ns + "e1", Ns + "e3", Ns + "e2"], result.Entities.Select(e => e.Iri));
        Assert.Equal(
            [new NetworkResultLink(Ns + "e1", Ns + "e2", "knows"), new NetworkResultLink(Ns + "e2", Ns + "e3", "knows")],
            result.Links.OrderBy(l => l.FromIri, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Elastic_paths_that_use_the_wrong_way_round_links_are_still_found_and_reported_in_stored_direction()
    {
        var link = new NetworkSearchLink { FromAlias = "c", ToAlias = "a", IsElastic = true, NonDirectional = true, MaximumHops = 2 };
        var entities = new[] { Entity("c", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Cat")), Entity("a", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Ann")) };
        var result = Assert.Single(await _service.ExecuteAsync(Query(entities, link)));
        Assert.Contains(new NetworkResultLink(Ns + "e1", Ns + "e2", "knows"), result.Links);
    }

    [Fact]
    public async Task Attribute_conditions_compare_by_data_type()
    {
        async Task<string[]> Names(NetworkSearchCondition condition) =>
            [.. (await _service.ExecuteAsync(Query([Entity("p", Ns + "Person", condition)]))).Select(r => r.Entities[0].Label).Order(StringComparer.Ordinal)];

        Assert.Equal(["Cat"], await Names(new NetworkSearchCondition("age", AriadneOperator.GreaterThan, "40")));
        Assert.Equal(["Ann", "Cat"], await Names(new NetworkSearchCondition("age", AriadneOperator.GreaterThanOrEqualTo, "30")));
        Assert.Equal(["Bob"], await Names(new NetworkSearchCondition("age", AriadneOperator.LessThan, "30")));
        Assert.Equal(["Ann"], await Names(new NetworkSearchCondition("age", AriadneOperator.Equality, "30")));
        Assert.Equal(["Ann"], await Names(new NetworkSearchCondition("name", AriadneOperator.Equality, "^an")));
        Assert.Equal(["Bob", "Cat"], await Names(new NetworkSearchCondition("name", AriadneOperator.NotLike, "ann")));
        Assert.Equal(["Ann"], await Names(new NetworkSearchCondition("born", AriadneOperator.Equality, "1990-05-17")));
        Assert.Equal(["Ann"], await Names(new NetworkSearchCondition("born", AriadneOperator.Equality, "1990-05-17T08:30:00")));
        Assert.Empty(await Names(new NetworkSearchCondition("born", AriadneOperator.Equality, "1990-05-18")));
    }

    [Fact]
    public async Task Wildcard_attribute_matches_any_value_and_label()
    {
        var results = await _service.ExecuteAsync(Query([Entity("x", "*", new NetworkSearchCondition("*", AriadneOperator.Equality, "^ford$"))]));
        Assert.Equal([Ns + "e4"], results.Select(r => r.Entities[0].Iri).Distinct());
    }

    [Fact]
    public async Task Builds_one_query_per_combination_of_hop_counts()
    {
        var entities = new[] { Entity("a", Ns + "Person"), Entity("b", Ns + "Person"), Entity("c", Ns + "Person") };
        var query = Query(
            entities,
            new NetworkSearchLink { FromAlias = "a", ToAlias = "b", IsElastic = true, NonDirectional = true, MaximumHops = 2 },
            new NetworkSearchLink { FromAlias = "b", ToAlias = "c", IsElastic = true, NonDirectional = true, MaximumHops = 3 });
        var queries = await _service.BuildQueriesAsync(query);
        Assert.Equal(6, queries.Count);
        Assert.All(queries, q => Assert.StartsWith("SELECT DISTINCT ?e0", q, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Bad_aliases_and_empty_searches_are_rejected()
    {
        await Assert.ThrowsAsync<AriadneGeneralException>(() => _service.ExecuteAsync(Query([])));
        var link = new NetworkSearchLink { FromAlias = "a", ToAlias = "zzz", IsElastic = true };
        var ex = await Assert.ThrowsAsync<AriadneGeneralException>(() => _service.ExecuteAsync(Query([Entity("a", "*")], link)));
        Assert.Contains("zzz", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_networks_are_returned_once()
    {
        // Two elastic links with the same ends find the same single hop through both of them.
        var entities = new[] { Entity("a", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Ann")), Entity("b", Ns + "Person", new NetworkSearchCondition("name", AriadneOperator.Equality, "Bob")) };
        var one = new NetworkSearchLink { FromAlias = "a", ToAlias = "b", IsElastic = true, NonDirectional = true, MaximumHops = 1 };
        var two = new NetworkSearchLink { FromAlias = "b", ToAlias = "a", IsElastic = true, NonDirectional = true, MaximumHops = 1 };
        Assert.Single(await _service.ExecuteAsync(Query(entities, one, two)));
    }

    [Fact]
    public async Task Eql_resolves_aliases_and_unaliased_filters()
    {
        var results = await RunAsync($"SELECT NETWORK IN {Ns} FROM Vehicle A, Person B WHERE A.make = 'Ford', name = 'Ann' LINKFROM DIRECTIONAL_LINK B TO A = owns;");
        var searchResults = Assert.Single(results.Elements());
        Assert.Equal("SearchResults", searchResults.Name.LocalName);
        var result = Assert.Single(searchResults.Elements("SearchResult"));
        Assert.Equal(2, result.Elements("SearchEntity").Count());
        var link = Assert.Single(result.Elements("SearchLink"));
        Assert.Equal(Ns + "e4", (string?)link.Attribute("ToUID"));
        Assert.Equal("owns", (string?)link.Attribute("Description"));
    }

    [Fact]
    public async Task Eql_with_an_elastic_link_works()
    {
        var results = await RunAsync($"SELECT NETWORK IN {Ns} FROM Person a, Person c WHERE a.name = 'Ann', c.name = 'Cat' LINKFROM ELASTIC_LINK a TO c WITHIN 3 HOPS;");
        var result = Assert.Single(Assert.Single(results.Elements()).Elements("SearchResult"));
        Assert.Equal(3, result.Elements("SearchEntity").Count());
        Assert.Equal(2, result.Elements("SearchLink").Count());
    }
}
