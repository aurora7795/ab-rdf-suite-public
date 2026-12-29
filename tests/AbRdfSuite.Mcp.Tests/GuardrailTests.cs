using System.Text.Json.Nodes;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.Mcp.Tests;

/// <summary>Guardrails for model-written queries (#43): read-only, bounded, and refused with an error a model can act on.</summary>
public sealed class GuardrailTests : IDisposable
{
    private const string Ns = "http://example.org/mcp#";

    private readonly LocalStoreConnector _store = new();
    private int _id;

    public GuardrailTests() => McpServerTests.Seed(_store);

    public void Dispose() => _store.Dispose();

    private async Task<(bool IsError, JsonObject Body)> ToolAsync(string tool, JsonObject arguments, McpOptions? options = null, IStoreConnector? store = null)
    {
        var server = new McpServer(store ?? _store, options ?? new McpOptions { DefaultNamespace = Ns });
        var request = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = ++_id,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        };
        var result = (await server.HandleAsync(request))!["result"]!.AsObject();
        return (result["isError"]!.GetValue<bool>(), JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!.AsObject());
    }

    [Theory]
    [InlineData("CREATE ENTITY Person (name 'Eve');", "CREATE ENTITY")]
    [InlineData("UPDATE ENTITY Person SET (age 1) WHERE name = 'Ann';", "UPDATE ENTITY")]
    [InlineData("DELETE ENTITY Person WHERE name = 'Ann';", "DELETE ENTITY")]
    [InlineData("CREATE ENTITY_TYPE Cat (name STRING);", "entity type")]
    [InlineData("DELETE LINK_TYPE owns;", "link type")]
    [InlineData("CREATE LINK owns LINKFROM e1, LINKTO e3;", "link")]
    [InlineData("BEGIN TRANSACTION IN http://example.org/t;", "transaction")]
    public async Task Eql_that_changes_data_is_refused_and_the_store_is_untouched(string eql, string mention)
    {
        var (isError, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = eql });

        Assert.True(isError);
        Assert.Equal("read_only", body["error"]!["code"]!.GetValue<string>());
        Assert.Contains(mention, body["error"]!["message"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SELECT", body["error"]!["hint"]!.GetValue<string>(), StringComparison.Ordinal);
        var (_, after) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person;" });
        Assert.Equal(2, after["results"]![0]!["rows"]!.AsArray().Count);
    }

    [Fact]
    public async Task A_write_hidden_after_a_select_refuses_the_whole_call()
    {
        var (isError, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person; DELETE ENTITY Person WHERE name = 'Ann';" });

        Assert.True(isError);
        Assert.Equal("read_only", body["error"]!["code"]!.GetValue<string>());
        var (_, after) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person;" });
        Assert.Equal(2, after["results"]![0]!["rows"]!.AsArray().Count);
    }

    [Fact]
    public async Task A_syntax_error_says_where_it_is()
    {
        var (isError, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM ;" });

        Assert.True(isError);
        var error = body["error"]!;
        Assert.Equal("syntax", error["code"]!.GetValue<string>());
        Assert.Equal(1, error["line"]!.GetValue<int>());
        Assert.True(error["column"]!.GetValue<int>() > 1);
        Assert.False(string.IsNullOrWhiteSpace(error["hint"]!.GetValue<string>()));
    }

    [Fact]
    public async Task A_syntax_error_on_a_later_line_reports_that_line()
    {
        var (_, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person;\nSELECT name FROM ;" });

        Assert.Equal("syntax", body["error"]!["code"]!.GetValue<string>());
        Assert.Equal(2, body["error"]!["line"]!.GetValue<int>());
    }

    [Fact]
    public async Task Empty_and_oversized_eql_is_refused()
    {
        var (_, empty) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "  " });
        var (_, many) = await ToolAsync("run_eql", new JsonObject { ["eql"] = string.Concat(Enumerable.Repeat("SELECT name FROM Pet;", 6)) });

        Assert.Equal("empty", empty["error"]!["code"]!.GetValue<string>());
        Assert.Equal("too_many_statements", many["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Rows_over_the_limit_are_cut_and_the_result_says_so()
    {
        var (isError, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM Person;" }, new McpOptions { MaxRows = 1, DefaultNamespace = Ns });

        Assert.False(isError);
        Assert.Single(body["results"]![0]!["rows"]!.AsArray());
        Assert.True(body["truncated"]!.GetValue<bool>());
        Assert.Equal(1, body["max_rows"]!.GetValue<int>());
    }

    [Fact]
    public async Task Sparql_without_a_limit_gets_one_and_a_long_limit_is_lowered()
    {
        var options = new McpOptions { MaxRows = 3 };
        var (_, plain) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT ?s WHERE { GRAPH ?g { ?s ?p ?o } }" }, options);
        var (_, huge) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT ?s WHERE { GRAPH ?g { ?s ?p ?o } } LIMIT 100000" }, options);
        var (_, small) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT ?s WHERE { GRAPH ?g { ?s ?p ?o } } LIMIT 2" }, options);

        Assert.Equal(3, plain["rows"]!.AsArray().Count);
        Assert.True(plain["truncated"]!.GetValue<bool>());
        Assert.Equal(3, huge["rows"]!.AsArray().Count);
        Assert.True(huge["truncated"]!.GetValue<bool>());
        Assert.Equal(2, small["rows"]!.AsArray().Count);
        Assert.False(small["truncated"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("INSERT DATA { GRAPH <http://example.org/g> { <http://example.org/a> <http://example.org/b> 'c' } }")]
    [InlineData("DELETE WHERE { GRAPH ?g { ?s ?p ?o } }")]
    [InlineData("CLEAR ALL")]
    [InlineData("DROP GRAPH <http://example.org/g>")]
    [InlineData("LOAD <http://example.org/data.ttl>")]
    public async Task Sparql_updates_are_refused(string update)
    {
        var (isError, body) = await ToolAsync("run_sparql", new JsonObject { ["query"] = update });

        Assert.True(isError);
        Assert.Equal("read_only", body["error"]!["code"]!.GetValue<string>());
        var (_, count) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT (COUNT(*) AS ?n) WHERE { GRAPH ?g { ?s ?p ?o } }" });
        Assert.NotEqual("0", count["rows"]![0]!["n"]!.GetValue<string>());
    }

    [Fact]
    public async Task Sparql_construct_and_describe_are_refused_with_advice()
    {
        var (_, construct) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "CONSTRUCT { ?s ?p ?o } WHERE { ?s ?p ?o }" });
        var (_, describe) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "DESCRIBE <http://example.org/a>" });

        Assert.Equal("read_only", construct["error"]!["code"]!.GetValue<string>());
        Assert.Equal("read_only", describe["error"]!["code"]!.GetValue<string>());
        Assert.Contains("SELECT", construct["error"]!["hint"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sparql_service_is_refused_but_the_word_inside_a_string_is_fine()
    {
        var (_, federated) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT * WHERE { SERVICE <http://example.org/sparql> { ?s ?p ?o } }" });
        var (isError, harmless) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT * WHERE { GRAPH ?g { ?s ?p ?o FILTER(?o = \"service\" || ?o = \"DELETE me\") } }" });

        Assert.Equal("federation", federated["error"]!["code"]!.GetValue<string>());
        Assert.False(isError);
        Assert.Empty(harmless["rows"]!.AsArray());
    }

    [Theory]
    [InlineData("SELECT * WHERE { <http://example.org/ns#a> ?p ?o . SERVICE <http://example.org/sparql> { ?s ?p2 ?o2 } }")]
    [InlineData("SELECT * WHERE { ?s <http://example.org/ns#p> ?o . SERVICE SILENT <http://example.org/sparql> { ?s ?p2 ?o2 } }")]
    public async Task Sparql_service_after_an_iri_with_a_hash_is_still_refused(string query)
    {
        var (_, federated) = await ToolAsync("run_sparql", new JsonObject { ["query"] = query });

        Assert.Equal("federation", federated["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_sparql_syntax_error_says_where_it_is()
    {
        var (isError, body) = await ToolAsync("run_sparql", new JsonObject { ["query"] = "SELECT ?s WHERE {\n  ?s ?p \n" });

        Assert.True(isError);
        Assert.Equal("syntax", body["error"]!["code"]!.GetValue<string>());
        Assert.True(body["error"]!["line"]!.GetValue<int>() >= 1);
    }

    [Fact]
    public async Task A_slow_store_is_abandoned_after_the_timeout()
    {
        var (isError, body) = await ToolAsync(
            "run_sparql",
            new JsonObject { ["query"] = "SELECT * WHERE { ?s ?p ?o }" },
            new McpOptions { Timeout = TimeSpan.FromMilliseconds(100) },
            new SlowStore());

        Assert.True(isError);
        Assert.Equal("timeout", body["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_result_that_is_too_large_is_refused_with_advice()
    {
        var (isError, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name, age FROM Person;" }, new McpOptions { MaxResultCharacters = 50, DefaultNamespace = Ns });

        Assert.True(isError);
        Assert.Equal("too_large", body["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Store_errors_come_back_as_readable_results()
    {
        var (isError, body) = await ToolAsync("describe_schema", new JsonObject { ["kind"] = "entity" });

        Assert.True(isError);
        Assert.Equal("missing_argument", body["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_unknown_type_name_is_a_readable_error_that_lists_the_known_types()
    {
        var (isError, body) = await ToolAsync("run_eql", new JsonObject { ["eql"] = "SELECT name FROM Persn;" });

        Assert.True(isError);
        Assert.Equal("store_error", body["error"]!["code"]!.GetValue<string>());
        Assert.Contains("Known types: ", body["error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Person", body["error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    private sealed class SlowStore : IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public async Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None);
            return QueryResult.Empty;
        }

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Updates must never be called.");
    }
}
