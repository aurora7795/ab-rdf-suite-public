using System.Xml.Linq;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Live;

/// <summary>A fact that runs against live stores: Docker containers, or stores named by environment variables. Without either, it is skipped so a plain <c>dotnet test</c> stays offline.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (LiveStores.Configured.Count == 0)
        {
            Skip = "No live store available. Start Docker (containers are used automatically; see StoreContainers), or set ABRDF_LIVE_FUSEKI (for example http://host:3030/ds) and/or ABRDF_LIVE_OXIGRAPH (for example http://host:7879). See docs/backend.md.";
        }
    }
}

internal static class LiveStores
{
    public static IReadOnlyDictionary<string, Func<Task<(Uri Query, Uri Update)>>> Configured { get; } = Read();

    private static Dictionary<string, Func<Task<(Uri, Uri)>>> Read()
    {
        var stores = new Dictionary<string, Func<Task<(Uri, Uri)>>>();
        if (Environment.GetEnvironmentVariable("ABRDF_LIVE_FUSEKI") is { Length: > 0 } fuseki)
        {
            var root = fuseki.TrimEnd('/');
            stores["Fuseki"] = () => Task.FromResult((new Uri(root + "/sparql"), new Uri(root + "/update")));
        }
        else if (StoreContainers.Enabled)
        {
            stores["Fuseki"] = StoreContainers.FusekiAsync;
        }

        if (Environment.GetEnvironmentVariable("ABRDF_LIVE_OXIGRAPH") is { Length: > 0 } oxigraph)
        {
            var root = oxigraph.TrimEnd('/');
            stores["Oxigraph"] = () => Task.FromResult((new Uri(root + "/query"), new Uri(root + "/update")));
        }
        else if (StoreContainers.Enabled)
        {
            stores["Oxigraph"] = StoreContainers.OxigraphAsync;
        }

        return stores;
    }
}

/// <summary>
/// Runs the connector and the Ariadne EQL path against real stores. Each test works in its own unique namespace and
/// removes what it wrote, so a store that also holds other data is left as it was.
/// </summary>
public sealed class LiveStoreTests
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private static async Task ForEachStoreAsync(Func<string, IStoreConnector, string, Task> test)
    {
        foreach (var (name, start) in LiveStores.Configured)
        {
            var (query, update) = await start();
            var ns = $"http://live.example/{Guid.NewGuid():N}/";
            var connector = new SparqlHttpConnector(Http, query, update);
            try
            {
                await test(name, connector, ns);
            }
            finally
            {
                await CleanUpAsync(connector, ns);
            }
        }
    }

    private static async Task CleanUpAsync(SparqlHttpConnector connector, string ns)
    {
        await connector.UpdateAsync($"DELETE {{ ?s ?p ?o }} WHERE {{ ?s ?p ?o . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }}");
        await connector.UpdateAsync($"DELETE {{ GRAPH ?g {{ ?s ?p ?o }} }} WHERE {{ GRAPH ?g {{ ?s ?p ?o }} FILTER (STRSTARTS(STR(?s), \"{ns}\") || STRSTARTS(STR(?g), \"{ns}\")) }}");
    }

    [LiveFact]
    public Task The_connector_inserts_selects_asks_and_deletes() => ForEachStoreAsync(async (name, connector, ns) =>
    {
        await connector.UpdateAsync($"INSERT DATA {{ <{ns}a> <{ns}p> \"one\", 2 . GRAPH <{ns}g> {{ <{ns}b> <{ns}p> \"in graph\" }} }}");

        var rows = await connector.QueryAsync($"SELECT ?o WHERE {{ <{ns}a> <{ns}p> ?o }} ORDER BY ?o");
        Assert.Equal(["2", "one"], rows.Rows.Select(r => r["o"]).Order(StringComparer.Ordinal));

        var graph = await connector.QueryAsync($"SELECT ?o WHERE {{ GRAPH <{ns}g> {{ <{ns}b> <{ns}p> ?o }} }}");
        Assert.Equal("in graph", graph.Rows.Single()["o"]);

        Assert.True((await connector.QueryAsync($"ASK {{ <{ns}a> <{ns}p> \"one\" }}")).AskResult, name);
        Assert.False((await connector.QueryAsync($"ASK {{ <{ns}a> <{ns}p> \"nope\" }}")).AskResult, name);

        await connector.UpdateAsync($"DELETE WHERE {{ <{ns}a> ?p ?o }}");
        Assert.False((await connector.QueryAsync($"ASK {{ <{ns}a> ?p ?o }}")).AskResult, name);
    });

    [LiveFact]
    public Task A_bad_query_is_reported_as_a_store_error() => ForEachStoreAsync(async (_, connector, _) =>
    {
        await Assert.ThrowsAsync<StoreException>(() => connector.QueryAsync("SELEKT nonsense"));
    });

    [LiveFact]
    public Task Eql_defines_types_creates_entities_and_searches_them() => ForEachStoreAsync(async (name, connector, ns) =>
    {
        var counter = 0;
        var session = new AriadneSession(connector, new EqlTranslator(), newUid: () => "e" + ++counter, defaultNamespace: ns);

        var output = await session.ExecuteEqlAsync("""
            CREATE ENTITY_TYPE Person (name STRING, age INTEGER);
            CREATE DIRECTIONAL_LINK_TYPE parentOf LINKFROM Person, LINKTO Person;
            CREATE ENTITY Person (name 'Ann', age 40);
            CREATE ENTITY Person (name 'Bob', age 12);
            CREATE LINK parentOf LINKFROM e1, LINKTO e2;
            SELECT name FROM Person WHERE age > 18;
            SELECT name FROM Person WHERE name NOT = 'Ann';
            SELECT name FROM Person WHERE age BETWEEN 10 AND 20;
            DESCRIBE LINK_TYPE parentOf;
            """);

        var results = XDocument.Parse(output).Root!.Elements().ToList();
        Assert.Equal("Person added", results[0].Value);
        Assert.Equal("parentOf added", results[1].Value);

        static string Names(XElement search) => string.Join(",", search.Descendants("Result")
            .Where(r => (string?)r.Attribute("name") == "name").Select(r => (string?)r.Attribute("value")).Order(StringComparer.Ordinal));
        Assert.Equal("Ann", Names(results[5]));
        Assert.Equal("Bob", Names(results[6]));
        Assert.Equal("Bob", Names(results[7]));
        Assert.Contains("parentOf", results[8].ToString(), StringComparison.Ordinal);
        Assert.NotEmpty(name);
    });

    [LiveFact]
    public Task A_transaction_applies_all_or_nothing_in_one_request() => ForEachStoreAsync(async (_, connector, ns) =>
    {
        var counter = 0;
        var session = new AriadneSession(connector, new EqlTranslator(), newUid: () => "t" + ++counter, defaultNamespace: ns);
        await session.ExecuteEqlAsync("CREATE ENTITY_TYPE Thing (label STRING);");

        await session.ExecuteEqlAsync("BEGIN TRANSACTION IN " + ns + "g; CREATE ENTITY Thing (label 'A'); CREATE ENTITY Thing (label 'B');");
        var before = await connector.QueryAsync($"ASK {{ GRAPH ?g {{ ?s ?p 'A' . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }} }}");
        Assert.False(before.AskResult);

        await session.ExecuteEqlAsync("END TRANSACTION;");
        var after = await session.ExecuteEqlAsync("SELECT label FROM Thing;");
        Assert.Contains("A", after, StringComparison.Ordinal);
        Assert.Contains("B", after, StringComparison.Ordinal);
    });

    [LiveFact]
    public Task Wildcard_network_search_finds_every_linked_type_without_a_reasoner() => ForEachStoreAsync(async (name, connector, ns) =>
    {
        var counter = 0;
        var executor = new AriadneXmlExecutor(connector, newUid: () => "e" + ++counter);
        await executor.ExecuteAsync($"""
            <EntityDefinition>
              <CreateEntityType><EntityTypeUrl>{ns}Person</EntityTypeUrl><EntityAttributes><EntityAttribute name="name" dataType="string"/></EntityAttributes></CreateEntityType>
              <CreateEntityType><EntityTypeUrl>{ns}Vehicle</EntityTypeUrl><EntityAttributes><EntityAttribute name="make" dataType="string"/></EntityAttributes></CreateEntityType>
              <CreateDirectionalLinkType><LinkTypeUrl>{ns}owns</LinkTypeUrl><LinkFrom>{ns}Person</LinkFrom><LinkTo>{ns}Vehicle</LinkTo></CreateDirectionalLinkType>
            </EntityDefinition>
            """);
        await executor.ExecuteAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{ns}Person</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"name\" value=\"Ann\"/></EntityAttributes></CreateEntity></EntityManipulation>");
        await executor.ExecuteAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{ns}Vehicle</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"make\" value=\"Ford\"/></EntityAttributes></CreateEntity></EntityManipulation>");
        await executor.ExecuteAsync($"<EntityManipulation><CreateLink><LinkTypeUrl>{ns}owns</LinkTypeUrl><LinkFrom>{ns}e1</LinkFrom><LinkTo>{ns}e2</LinkTo></CreateLink></EntityManipulation>");

        var query = new NetworkSearchQuery { Namespace = ns };
        var ann = new NetworkSearchEntity { Alias = "a", EntityType = ns + "Person" };
        ann.Conditions.Add(new NetworkSearchCondition("name", AriadneOperator.Equality, "Ann"));
        query.Entities.Add(ann);
        query.Entities.Add(new NetworkSearchEntity { Alias = "b", EntityType = "*" });
        query.Links.Add(new NetworkSearchLink { FromAlias = "a", ToAlias = "b", Description = "*" });

        var results = await new NetworkSearchService(connector).ExecuteAsync(query);

        var result = Assert.Single(results);
        Assert.Equal(ns + "e2", result.Entities[1].Iri);
        Assert.Equal("owns", Assert.Single(result.Links).Description);
    });

    [LiveFact]
    public Task Every_golden_eql_statement_runs_on_the_store_without_a_store_error() => ForEachStoreAsync(async (name, connector, ns) =>
    {
        var completed = await Eql.GoldenSparqlTests.RunGoldenScriptAsync(new Support.SyntaxCheckingConnector(connector), ns, keepWithinNamespace: true);
        Assert.True(completed > 20, $"{name}: only {completed} statements completed");
    });
}
