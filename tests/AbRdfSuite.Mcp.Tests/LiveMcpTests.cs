using System.Text.Json.Nodes;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Tests.Live;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Mcp.Tests;

/// <summary>A fact that runs against live stores (Docker containers, or stores named by ABRDF_LIVE_FUSEKI and ABRDF_LIVE_OXIGRAPH); skipped otherwise.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (LiveMcpTests.Stores().Count == 0)
        {
            Skip = "No live store available. Start Docker, or set ABRDF_LIVE_FUSEKI and/or ABRDF_LIVE_OXIGRAPH (see docs/backend.md).";
        }
    }
}

/// <summary>The MCP tools against Fuseki and Oxigraph (#42): an MCP client can list the schema and run an EQL query.</summary>
public sealed class LiveMcpTests
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    internal static Dictionary<string, Func<Task<(Uri Query, Uri Update)>>> Stores()
    {
        var stores = new Dictionary<string, Func<Task<(Uri, Uri)>>>();
        if (Environment.GetEnvironmentVariable("ABRDF_LIVE_FUSEKI") is { Length: > 0 } fuseki)
        {
            stores["Fuseki"] = () => Task.FromResult((new Uri(fuseki.TrimEnd('/') + "/sparql"), new Uri(fuseki.TrimEnd('/') + "/update")));
        }
        else if (StoreContainers.Enabled)
        {
            stores["Fuseki"] = StoreContainers.FusekiAsync;
        }

        if (Environment.GetEnvironmentVariable("ABRDF_LIVE_OXIGRAPH") is { Length: > 0 } oxigraph)
        {
            stores["Oxigraph"] = () => Task.FromResult((new Uri(oxigraph.TrimEnd('/') + "/query"), new Uri(oxigraph.TrimEnd('/') + "/update")));
        }
        else if (StoreContainers.Enabled)
        {
            stores["Oxigraph"] = StoreContainers.OxigraphAsync;
        }

        return stores;
    }

    private static async Task<JsonObject> ToolAsync(McpServer server, string tool, JsonObject arguments)
    {
        var request = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        };
        var result = (await server.HandleAsync(request))!["result"]!.AsObject();
        Assert.False(result["isError"]!.GetValue<bool>(), result["content"]![0]!["text"]!.GetValue<string>());
        return JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!.AsObject();
    }

    [LiveFact]
    public async Task An_mcp_client_can_list_the_schema_and_run_eql_and_sparql()
    {
        foreach (var (name, start) in Stores())
        {
            var (query, update) = await start();
            var ns = $"http://live.example/{Guid.NewGuid():N}/";
            var connector = new SparqlHttpConnector(Http, query, update);
            try
            {
                var n = 0;
                var session = new AriadneSession(connector, new EqlTranslator(), newUid: () => "e" + ++n, defaultNamespace: ns);
                await session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (name STRING); CREATE ENTITY Person (name 'Ann'); CREATE ENTITY Person (name 'Bob');");
                var server = new McpServer(connector, new McpOptions { DefaultNamespace = ns });

                var schema = await ToolAsync(server, "describe_schema", new JsonObject { ["kind"] = "entity", ["name"] = "Person" });
                Assert.Equal("Person", schema["entity_types"]![0]!["name"]!.GetValue<string>());

                var rows = await ToolAsync(server, "run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person WHERE name = 'Ann';" });
                Assert.Equal("Ann", rows["results"]![0]!["rows"]![0]!["name"]!.GetValue<string>());

                var sparql = await ToolAsync(server, "run_sparql", new JsonObject { ["query"] = $"SELECT (COUNT(*) AS ?n) WHERE {{ GRAPH ?g {{ ?s ?p ?o FILTER (STRSTARTS(STR(?s), \"{ns}\")) }} }}" });
                Assert.True(int.Parse(sparql["rows"]![0]!["n"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) > 0, name);
            }
            finally
            {
                await connector.UpdateAsync($"DELETE {{ ?s ?p ?o }} WHERE {{ ?s ?p ?o . FILTER (STRSTARTS(STR(?s), \"{ns}\")) }}");
                await connector.UpdateAsync($"DELETE {{ GRAPH ?g {{ ?s ?p ?o }} }} WHERE {{ GRAPH ?g {{ ?s ?p ?o }} FILTER (STRSTARTS(STR(?s), \"{ns}\") || STRSTARTS(STR(?g), \"{ns}\")) }}");
            }

            Assert.NotEmpty(name);
        }
    }
}
