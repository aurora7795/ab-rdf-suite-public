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

    private async Task RunAsync(string xml) => await new AriadneXmlExecutor(_store, newUid: () => "e" + ++_uid).ExecuteAsync(xml);

    private Task AddAsync(string type, string label, string attributes = "") => RunAsync(
        $"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}{type}</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"http://www.w3.org/2000/01/rdf-schema#label\" value=\"{label}\"/>{attributes}</EntityAttributes></CreateEntity></EntityManipulation>");

    private Task LinkAsync(string type, string from, string to) => RunAsync(
        $"<EntityManipulation><CreateLink><LinkTypeUrl>{Ns}{type}</LinkTypeUrl><LinkFrom>{Ns}{from}</LinkFrom><LinkTo>{Ns}{to}</LinkTo></CreateLink></EntityManipulation>");

    // e1 Ann (30, born 1990-05-17T08:30), e2 Bob (20), e3 Cat (45), e4 Ford.  Ann owns Ford; Ann knows Bob; Bob knows Cat.
    public async Task InitializeAsync()
    {
        await RunAsync($"""
            <EntityDefinition>
              <CreateEntityType><EntityTypeUrl>{Ns}Person</EntityTypeUrl><EntityAttributes>
                <EntityAttribute name="name" dataType="string"/><EntityAttribute name="age" dataType="integer"/><EntityAttribute name="born" dataType="dateTime"/>
              </EntityAttributes></CreateEntityType>
              <CreateEntityType><EntityTypeUrl>{Ns}Vehicle</EntityTypeUrl><EntityAttributes><EntityAttribute name="make" dataType="string"/></EntityAttributes></CreateEntityType>
              <CreateDirectionalLinkType><LinkTypeUrl>{Ns}owns</LinkTypeUrl><LinkFrom>{Ns}Person</LinkFrom><LinkTo>{Ns}Vehicle</LinkTo></CreateDirectionalLinkType>
              <CreateNonDirectionalLinkType><LinkTypeUrl>{Ns}knows</LinkTypeUrl><LinkFrom>{Ns}Person</LinkFrom><LinkTo>{Ns}Person</LinkTo></CreateNonDirectionalLinkType>
            </EntityDefinition>
            """);
        await AddAsync("Person", "Ann", "<EntityAttribute name=\"name\" value=\"Ann\"/><EntityAttribute name=\"age\" value=\"30\"/><EntityAttribute name=\"born\" value=\"1990-05-17T08:30:00\"/>");
        await AddAsync("Person", "Bob", "<EntityAttribute name=\"name\" value=\"Bob\"/><EntityAttribute name=\"age\" value=\"20\"/>");
        await AddAsync("Person", "Cat", "<EntityAttribute name=\"name\" value=\"Cat\"/><EntityAttribute name=\"age\" value=\"45\"/>");
        await AddAsync("Vehicle", "Ford", "<EntityAttribute name=\"make\" value=\"Ford\"/>");
        await LinkAsync("owns", "e1", "e4");
        await LinkAsync("knows", "e1", "e2");
        await LinkAsync("knows", "e2", "e3");
    }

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
    public async Task Eql_form_xml_resolves_aliases_and_unaliased_filters()
    {
        var results = await new AriadneXmlExecutor(_store).ExecuteAsync($"""
            <SearchQueries><SearchQuery>
              <Select>Network</Select>
              <SearchNamespace>{Ns}</SearchNamespace>
              <From>
                <EntityType><EntityTypeUrl>{Ns}Vehicle</EntityTypeUrl><Alias>A</Alias></EntityType>
                <EntityType><EntityTypeUrl>{Ns}Person</EntityTypeUrl><Alias>B</Alias></EntityType>
              </From>
              <Where>
                <Filters>
                  <Filter><Alias>A</Alias><AttributeName>make</AttributeName><Operator>EQUALITY</Operator><AttributeValue>Ford</AttributeValue></Filter>
                  <Filter><AttributeName>{Ns}name</AttributeName><Operator>EQUALITY</Operator><AttributeValue>Ann</AttributeValue></Filter>
                </Filters>
                <Links><FixedLink><LinkFrom>B</LinkFrom><LinkName>owns</LinkName><LinkTo>A</LinkTo><Directionality>Directional</Directionality></FixedLink></Links>
              </Where>
            </SearchQuery></SearchQueries>
            """);
        var searchResults = Assert.Single(results);
        Assert.Equal("SearchResults", searchResults.Name.LocalName);
        var result = Assert.Single(searchResults.Elements("SearchResult"));
        Assert.Equal(2, result.Elements("SearchEntity").Count());
        var link = Assert.Single(result.Elements("SearchLink"));
        Assert.Equal(Ns + "e4", (string?)link.Attribute("ToUID"));
        Assert.Equal("owns", (string?)link.Attribute("Description"));
    }

    [Fact]
    public async Task Morse_form_xml_with_an_elastic_link_works()
    {
        var results = await new AriadneXmlExecutor(_store).ExecuteAsync($"""
            <SearchQuery>
              <SearchNamespace>{Ns}</SearchNamespace>
              <MorseEntity><UID>1</UID><EntityType>{Ns}Person</EntityType><EntityAttributes><EntityAttribute name="{Ns}name" value="Ann"/></EntityAttributes></MorseEntity>
              <MorseEntity><UID>2</UID><EntityType>{Ns}Person</EntityType><EntityAttributes><EntityAttribute name="{Ns}name" value="Cat"/></EntityAttributes></MorseEntity>
              <ElasticLink FromUID="1" ToUID="2" MaxHops="3"/>
            </SearchQuery>
            """);
        var result = Assert.Single(Assert.Single(results).Elements("SearchResult"));
        Assert.Equal(3, result.Elements("SearchEntity").Count());
        Assert.Equal(2, result.Elements("SearchLink").Count());
    }

    [Fact]
    public async Task Or_filters_are_rejected_in_network_xml()
    {
        var ex = await Assert.ThrowsAsync<AriadneGeneralException>(() => new AriadneXmlExecutor(_store).ExecuteAsync($"""
            <SearchQuery><Select>NETWORK</Select><SearchNamespace>{Ns}</SearchNamespace>
              <From><EntityType><EntityTypeUrl>{Ns}Person</EntityTypeUrl><Alias>A</Alias></EntityType></From>
              <Where><Filters><Filter><Alias>A</Alias><AttributeName>name</AttributeName><Operator>EQUALITY</Operator><AttributeValue>x</AttributeValue>
                <Filter><Concatenation>OR</Concatenation><Alias>A</Alias><AttributeName>name</AttributeName><AttributeValue>y</AttributeValue></Filter></Filter></Filters></Where>
            </SearchQuery>
            """));
        Assert.Contains("OR", ex.Message, StringComparison.Ordinal);
    }
}
