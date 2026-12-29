using System.Text.Json.Nodes;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.Mcp.Tests;

/// <summary>Proposing changes over MCP (#45): an agent can propose, a person approves, and nothing reaches the store before then.</summary>
public sealed class ChangeSetToolTests : IDisposable
{
    private const string Ns = "http://example.org/mcp#";

    private readonly CountingStore _store = new(new LocalStoreConnector());
    private readonly InMemoryChangeSetStore _sets = new();
    private readonly ChangeSetService _changes;
    private int _id;
    private int _uid;

    public ChangeSetToolTests()
    {
        McpServerTests.Seed(_store.Inner);
        _changes = new ChangeSetService(_store, _sets, newUid: () => "n" + ++_uid, defaultNamespace: Ns);
    }

    public void Dispose()
    {
        _changes.Dispose();
        (_store.Inner as IDisposable)?.Dispose();
    }

    private McpServer Server(bool withChanges = true) =>
        new(_store, new McpOptions { DefaultNamespace = Ns }, withChanges ? _changes : null);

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
        var result = (await CallAsync(server, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))["result"]!.AsObject();
        return (result["isError"]!.GetValue<bool>(), JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!.AsObject());
    }

    private async Task<int> PersonCountAsync()
    {
        var (_, body) = await ToolAsync(Server(), "run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person;" });
        return body["results"]![0]!["rows"]!.AsArray().Count;
    }

    [Fact]
    public async Task Without_a_change_service_the_server_has_no_way_to_propose_anything()
    {
        var server = Server(withChanges: false);
        var tools = (await CallAsync(server, "tools/list"))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToArray();
        var (isError, body) = await ToolAsync(server, "propose_change", new JsonObject { ["eql"] = "CREATE ENTITY Person (name 'X', age 1);", ["title"] = "x" });

        Assert.Equal(["describe_schema", "run_eql", "run_sparql"], tools);
        Assert.True(isError);
        Assert.Equal("unknown_tool", body["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task With_a_change_service_the_server_offers_propose_and_list_but_never_approve()
    {
        var tools = (await CallAsync(Server(), "tools/list"))["result"]!["tools"]!.AsArray();

        Assert.Equal(["describe_schema", "run_eql", "run_sparql", "propose_change", "list_changes"], tools.Select(t => t!["name"]!.GetValue<string>()).ToArray());
        Assert.False(tools[3]!["annotations"]!["readOnlyHint"]!.GetValue<bool>());
        Assert.True(tools[4]!["annotations"]!["readOnlyHint"]!.GetValue<bool>());
        Assert.DoesNotContain(tools, t => t!["name"]!.GetValue<string>().Contains("approve", StringComparison.Ordinal));
        var (isError, body) = await ToolAsync(Server(), "approve_change", new JsonObject { ["id"] = "cs-00000000" });
        Assert.True(isError);
        Assert.Equal("unknown_tool", body["error"]!["code"]!.GetValue<string>());
        Assert.Contains("approves", (await CallAsync(Server(), "initialize", new JsonObject()))["result"]!["instructions"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Propose_stages_a_set_and_changes_nothing_in_the_store()
    {
        var server = Server();
        await CallAsync(server, "initialize", new JsonObject { ["clientInfo"] = new JsonObject { ["name"] = "test-agent", ["version"] = "1" } });
        var before = _store.UpdateCalls;

        var (isError, body) = await ToolAsync(server, "propose_change", new JsonObject { ["eql"] = "CREATE ENTITY Person (name 'Cy', age 77);", ["title"] = "Add Cy" });

        Assert.False(isError);
        Assert.Matches("^cs-[0-9a-f]{8}$", body["id"]!.GetValue<string>());
        Assert.Equal("pending", body["status"]!.GetValue<string>());
        Assert.Equal("test-agent", body["proposer"]!.GetValue<string>());
        Assert.Equal("CreateEntity", body["statements"]![0]!["kind"]!.GetValue<string>());
        Assert.StartsWith("INSERT DATA", body["statements"]![0]!["sparql_update"]![0]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("A person must approve", body["next"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(before, _store.UpdateCalls);
        Assert.Equal(2, await PersonCountAsync());
    }

    [Fact]
    public async Task A_person_approving_makes_it_real_and_the_agent_can_see_the_outcome()
    {
        var server = Server();
        var (_, proposed) = await ToolAsync(server, "propose_change", new JsonObject { ["eql"] = "CREATE ENTITY Person (name 'Cy', age 77);", ["title"] = "Add Cy" });
        var id = proposed["id"]!.GetValue<string>();

        var (_, pending) = await ToolAsync(server, "list_changes", new JsonObject { ["status"] = "pending" });
        Assert.Equal(id, pending["change_sets"]![0]!["id"]!.GetValue<string>());

        await _changes.ApproveAsync(id, "martin");

        var (_, shown) = await ToolAsync(server, "list_changes", new JsonObject { ["id"] = id });
        Assert.Equal("approved", shown["status"]!.GetValue<string>());
        Assert.Equal("martin", shown["decided_by"]!.GetValue<string>());
        Assert.Equal(3, await PersonCountAsync());
        var (_, stillPending) = await ToolAsync(server, "list_changes", new JsonObject { ["status"] = "pending" });
        Assert.Empty(stillPending["change_sets"]!.AsArray());
    }

    [Fact]
    public async Task A_rejected_proposal_shows_its_reason_to_the_agent()
    {
        var server = Server();
        var (_, proposed) = await ToolAsync(server, "propose_change", new JsonObject { ["eql"] = "DELETE ENTITY Person WHERE name = 'Ann';", ["title"] = "Remove Ann" });
        await _changes.RejectAsync(proposed["id"]!.GetValue<string>(), "martin", "Ann stays");

        var (_, shown) = await ToolAsync(server, "list_changes", new JsonObject { ["id"] = proposed["id"]!.GetValue<string>() });

        Assert.Equal("rejected", shown["status"]!.GetValue<string>());
        Assert.Equal("Ann stays", shown["note"]!.GetValue<string>());
        Assert.Equal(2, await PersonCountAsync());
    }

    [Theory]
    [InlineData("SELECT name FROM Person;", "not_a_change")]
    [InlineData("LIST ALL_ENTITY_TYPES;", "not_a_change")]
    [InlineData("BEGIN TRANSACTION IN http://example.org/g; CREATE ENTITY Person (name 'X', age 1); END TRANSACTION;", "not_a_change")]
    [InlineData("CREATE ENTITY ;", "syntax")]
    [InlineData("  ", "empty")]
    [InlineData("DELETE ENTITY Person WHERE name = 'Nobody';", "change_set")]
    public async Task Proposals_that_are_not_changes_or_not_valid_are_refused_and_nothing_is_staged(string eql, string code)
    {
        var (isError, body) = await ToolAsync(Server(), "propose_change", new JsonObject { ["eql"] = eql, ["title"] = "t" });

        Assert.True(isError);
        Assert.Equal(code, body["error"]!["code"]!.GetValue<string>());
        Assert.Empty(await _changes.ListAsync());
        Assert.Equal(0, _store.UpdateCalls);
    }

    [Fact]
    public async Task A_syntax_error_in_a_proposal_says_where_it_is()
    {
        var (_, body) = await ToolAsync(Server(), "propose_change", new JsonObject { ["eql"] = "CREATE ENTITY Person (name 'A', age 1);\nCREATE ENTITY ;", ["title"] = "t" });

        Assert.Equal("syntax", body["error"]!["code"]!.GetValue<string>());
        Assert.Equal(2, body["error"]!["line"]!.GetValue<int>());
    }

    [Fact]
    public async Task Missing_arguments_and_unknown_ids_are_readable_errors()
    {
        var server = Server();
        var (_, noTitle) = await ToolAsync(server, "propose_change", new JsonObject { ["eql"] = "CREATE ENTITY Person (name 'X', age 1);" });
        var (_, unknown) = await ToolAsync(server, "list_changes", new JsonObject { ["id"] = "cs-00000000" });
        var (_, badStatus) = await ToolAsync(server, "list_changes", new JsonObject { ["status"] = "done" });

        Assert.Equal("missing_argument", noTitle["error"]!["code"]!.GetValue<string>());
        Assert.Equal("not_found", unknown["error"]!["code"]!.GetValue<string>());
        Assert.Equal("bad_argument", badStatus["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_change_commands_list_show_approve_and_reject()
    {
        var first = await _changes.StageAsync("CREATE ENTITY Person (name 'Cy', age 1);", "Add Cy", "agent");
        var second = await _changes.StageAsync("DELETE ENTITY Person WHERE name = 'Bob';", "Remove Bob", "agent");

        var list = new StringWriter();
        Assert.Equal(0, await ChangesCommand.RunAsync("list", null, "pending", null, _changes, "martin", list));
        Assert.Contains(first.Id, list.ToString(), StringComparison.Ordinal);
        Assert.Contains("Remove Bob", list.ToString(), StringComparison.Ordinal);

        var show = new StringWriter();
        Assert.Equal(0, await ChangesCommand.RunAsync("show", first.Id, null, null, _changes, "martin", show));
        Assert.Contains("CreateEntity: CREATE ENTITY Person", show.ToString(), StringComparison.Ordinal);
        Assert.Contains("INSERT DATA", show.ToString(), StringComparison.Ordinal);

        var approve = new StringWriter();
        Assert.Equal(0, await ChangesCommand.RunAsync("approve", first.Id, null, null, _changes, "martin", approve));
        Assert.Contains("approved and applied", approve.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, await PersonCountAsync());

        var reject = new StringWriter();
        Assert.Equal(0, await ChangesCommand.RunAsync("reject", second.Id, null, "keep Bob", _changes, "martin", reject));
        Assert.Contains("store was not touched", reject.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, await PersonCountAsync());

        var again = new StringWriter();
        Assert.Equal(1, await ChangesCommand.RunAsync("approve", second.Id, null, null, _changes, "martin", again));
        Assert.Contains("rejected, not pending", again.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_change_commands_report_usage_problems()
    {
        var output = new StringWriter();

        Assert.Equal(2, await ChangesCommand.RunAsync("explode", null, null, null, _changes, "martin", output));
        Assert.Equal(2, await ChangesCommand.RunAsync("list", null, "bogus", null, _changes, "martin", output));
        Assert.Equal(1, await ChangesCommand.RunAsync("show", null, null, null, _changes, "martin", output));
        Assert.Equal(1, await ChangesCommand.RunAsync("show", "cs-00000000", null, null, _changes, "martin", output));
        Assert.Contains("abrdf-mcp changes", output.ToString(), StringComparison.Ordinal);

        var empty = new StringWriter();
        Assert.Equal(0, await ChangesCommand.RunAsync("list", null, null, null, _changes, "martin", empty));
        Assert.Contains("No change sets", empty.ToString(), StringComparison.Ordinal);
    }

    private sealed class CountingStore(IStoreConnector inner) : IStoreConnector
    {
        public IStoreConnector Inner { get; } = inner;

        public int UpdateCalls { get; private set; }

        public Uri? DefaultGraph => Inner.DefaultGraph;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) => Inner.QueryAsync(sparqlQuery, cancellationToken);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
        {
            UpdateCalls++;
            return Inner.UpdateAsync(sparqlUpdate, cancellationToken);
        }
    }
}
