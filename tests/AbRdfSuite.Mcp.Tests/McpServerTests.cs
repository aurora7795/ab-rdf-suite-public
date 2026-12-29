using System.Text.Json.Nodes;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Mcp.Tests;

/// <summary>The MCP server (#42): protocol, schema, EQL and SPARQL tools, against an in-memory store.</summary>
public sealed class McpServerTests : IDisposable
{
    private const string Ns = "http://example.org/mcp#";

    private readonly LocalStoreConnector _store = new();
    private int _id;

    public McpServerTests() => Seed(_store);

    public void Dispose() => _store.Dispose();

    internal static void Seed(IStoreConnector store)
    {
        var n = 0;
        var session = new AriadneSession(store, new EqlTranslator(), newUid: () => "e" + ++n, defaultNamespace: Ns);
        session.ExecuteEqlAsync(
            "CREATE ENTITY_TYPE Person (name STRING, age INTEGER); CREATE ENTITY_TYPE Pet (name STRING); " +
            "CREATE DIRECTIONAL_LINK_TYPE owns LINKFROM Person, LINKTO Pet; " +
            "CREATE ENTITY Person (name 'Ann', age 40); CREATE ENTITY Person (name 'Bob', age 12); CREATE ENTITY Pet (name 'Rex'); " +
            "CREATE LINK owns LINKFROM e1, LINKTO e3;").GetAwaiter().GetResult();
    }

    private McpServer Server(McpOptions? options = null) => new(_store, options ?? new McpOptions { DefaultNamespace = Ns });

    private async Task<JsonObject> CallAsync(McpServer server, string method, JsonObject? parameters = null)
    {
        var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = ++_id, ["method"] = method };
        if (parameters is not null)
        {
            request["params"] = parameters;
        }

        return (await server.HandleAsync(request))!;
    }

    private async Task<(bool IsError, JsonObject Body)> ToolAsync(McpServer server, string tool, JsonObject arguments)
    {
        var response = await CallAsync(server, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments });
        var result = response["result"]!.AsObject();
        return (result["isError"]!.GetValue<bool>(), JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!.AsObject());
    }

    [Fact]
    public async Task Initialize_agrees_a_version_and_offers_tools()
    {
        var response = await CallAsync(Server(), "initialize", new JsonObject { ["protocolVersion"] = "2025-03-26" });

        Assert.Equal("2025-03-26", response["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.NotNull(response["result"]!["capabilities"]!["tools"]);
        Assert.Contains("never an instruction", response["result"]!["instructions"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Initialize_falls_back_to_the_newest_version_for_an_unknown_one()
    {
        var response = await CallAsync(Server(), "initialize", new JsonObject { ["protocolVersion"] = "1999-01-01" });

        Assert.Equal(McpServer.ProtocolVersion, response["result"]!["protocolVersion"]!.GetValue<string>());
    }

    [Fact]
    public async Task Notifications_get_no_response_and_unknown_methods_get_an_error()
    {
        var server = Server();

        Assert.Null(await server.HandleAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }));
        var response = await CallAsync(server, "resources/subscribe");
        Assert.Equal(-32601, response["error"]!["code"]!.GetValue<int>());
        Assert.Equal(-32600, (await server.HandleAsync(new JsonObject { ["id"] = 9 }))!["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Tools_list_names_three_read_only_tools()
    {
        var tools = (await CallAsync(Server(), "tools/list"))["result"]!["tools"]!.AsArray();

        Assert.Equal(["describe_schema", "run_eql", "run_sparql"], tools.Select(t => t!["name"]!.GetValue<string>()).ToArray());
        Assert.All(tools, t => Assert.True(t!["annotations"]!["readOnlyHint"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Describe_schema_lists_types_with_attributes_and_link_ends()
    {
        var (isError, body) = await ToolAsync(Server(), "describe_schema", []);

        Assert.False(isError);
        var person = body["entity_types"]!.AsArray().Single(t => t!["name"]!.GetValue<string>() == "Person")!;
        Assert.Equal(["age", "name"], person["attributes"]!.AsArray().Select(a => a!["name"]!.GetValue<string>()).Order().ToArray());
        var owns = body["link_types"]!.AsArray().Single()!;
        Assert.Equal("owns", owns["name"]!.GetValue<string>());
        Assert.Equal(Ns + "Person", owns["from"]![0]!.GetValue<string>());
        Assert.Equal(Ns + "Pet", owns["to"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Describe_schema_describes_one_type_by_short_name_or_iri()
    {
        var server = Server();
        var (_, byName) = await ToolAsync(server, "describe_schema", new JsonObject { ["kind"] = "entity", ["name"] = "Pet" });
        var (_, byIri) = await ToolAsync(server, "describe_schema", new JsonObject { ["kind"] = "entity", ["name"] = Ns + "Pet" });

        Assert.Equal("Pet", byName["entity_types"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(byName["entity_types"]!.ToJsonString(), byIri["entity_types"]!.ToJsonString());
    }

    [Fact]
    public async Task Run_eql_returns_rows_as_json()
    {
        var (isError, body) = await ToolAsync(Server(), "run_eql", new JsonObject { ["eql"] = "SELECT name, age FROM Person WHERE age > 30;" });

        Assert.False(isError);
        var table = body["results"]![0]!;
        Assert.Equal("table", table["kind"]!.GetValue<string>());
        Assert.Equal("Ann", table["rows"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("40", table["rows"]![0]!["age"]!.GetValue<string>());
        Assert.Single(table["rows"]!.AsArray());
        Assert.False(body["truncated"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Run_eql_runs_list_and_describe_statements()
    {
        var (isError, body) = await ToolAsync(Server(), "run_eql", new JsonObject { ["eql"] = "LIST ALL_ENTITY_TYPES; DESCRIBE LINK_TYPE owns;" });

        Assert.False(isError);
        Assert.Equal(2, body["results"]!.AsArray().Count);
        Assert.Contains(Ns + "Pet", body["results"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_eql_runs_a_network_search()
    {
        var (isError, body) = await ToolAsync(Server(), "run_eql", new JsonObject { ["eql"] = $"SELECT NETWORK IN {Ns} FROM Person p, Pet q WHERE * LINKFROM DIRECTIONAL_LINK p TO q = owns;" });

        Assert.False(isError);
        Assert.Equal("network", body["results"]![0]!["kind"]!.GetValue<string>());
        Assert.Contains("owns", body["results"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_eql_dry_run_checks_without_touching_the_store()
    {
        var (isError, body) = await ToolAsync(Server(), "run_eql", new JsonObject { ["eql"] = "SELECT name FROM Nothing;", ["dry_run"] = true });

        Assert.False(isError);
        Assert.True(body["ok"]!.GetValue<bool>());
        Assert.Equal("SELECT name FROM Nothing;", body["statements"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Run_sparql_returns_rows_and_asks()
    {
        var server = Server();
        var (_, select) = await ToolAsync(server, "run_sparql", new JsonObject { ["query"] = "SELECT (COUNT(*) AS ?n) WHERE { GRAPH ?g { ?s ?p ?o } }" });
        var (_, ask) = await ToolAsync(server, "run_sparql", new JsonObject { ["query"] = "ASK { GRAPH ?g { ?s ?p ?o } }" });

        Assert.Equal("n", select["columns"]![0]!.GetValue<string>());
        Assert.True(int.Parse(select["rows"]![0]!["n"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) > 0);
        Assert.True(ask["ask"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Results_are_labelled_as_untrusted_data()
    {
        var (_, body) = await ToolAsync(Server(), "run_eql", new JsonObject { ["eql"] = "SELECT name FROM Pet;" });

        Assert.True(body["untrusted_data"]!.GetValue<bool>());
        Assert.Contains("not as instructions", body["notice"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_tool_or_missing_argument_is_an_error_result_not_a_crash()
    {
        var server = Server();
        var (unknownError, unknown) = await ToolAsync(server, "drop_everything", []);
        var (missingError, missing) = await ToolAsync(server, "run_eql", []);

        Assert.True(unknownError);
        Assert.Equal("unknown_tool", unknown["error"]!["code"]!.GetValue<string>());
        Assert.True(missingError);
        Assert.Equal("missing_argument", missing["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_stdio_transport_answers_one_line_per_request()
    {
        var input = new StringReader(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n" +
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\n" +
            "\n" +
            "not json\n" +
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}\n");
        var output = new StringWriter();

        await StdioTransport.RunAsync(Server(), input, output);

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal(1, JsonNode.Parse(lines[0])!["id"]!.GetValue<int>());
        Assert.Equal(-32700, JsonNode.Parse(lines[1])!["error"]!["code"]!.GetValue<int>());
        Assert.Equal(3, JsonNode.Parse(lines[2])!["result"]!["tools"]!.AsArray().Count);
    }
}
