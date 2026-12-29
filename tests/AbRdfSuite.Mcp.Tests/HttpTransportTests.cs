using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.Mcp.Tests;

/// <summary>The MCP Streamable HTTP transport (#191).</summary>
public sealed class HttpTransportTests : IDisposable
{
    private readonly LocalStoreConnector _store = new();
    private readonly HttpClient _client = new();

    public HttpTransportTests() => McpServerTests.Seed(_store);

    public void Dispose()
    {
        _client.Dispose();
        _store.Dispose();
    }

    private static readonly HashSet<int> HandedOut = [];

    /// <summary>Finds a free port that no other test of this run has been given, because the system may hand a just-freed port to two tests.</summary>
    /// <returns>The port.</returns>
    private static int FreePort()
    {
        lock (HandedOut)
        {
            while (true)
            {
                using var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                if (HandedOut.Add(port))
                {
                    return port;
                }
            }
        }
    }

    private HttpTransport Start(int port, string? token = null)
    {
        var transport = new HttpTransport(new McpServer(_store, new McpOptions { DefaultNamespace = "http://example.org/mcp#" }), "127.0.0.1", port, token);
        transport.Start();
        return transport;
    }

    private static HttpRequestMessage Post(int port, object body, string? token = null, string? origin = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/mcp") { Content = new StringContent(body.ToString()!, Encoding.UTF8, "application/json") };
        if (token is not null)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (origin is not null)
        {
            message.Headers.TryAddWithoutValidation("Origin", origin);
        }

        return message;
    }

    private static JsonObject Rpc(int id, string method, JsonObject? parameters = null) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters };

    [Fact]
    public async Task A_client_can_initialise_list_tools_and_call_a_tool()
    {
        var port = FreePort();
        using var transport = Start(port);

        var init = JsonNode.Parse(await (await _client.SendAsync(Post(port, Rpc(1, "initialize", new JsonObject { ["protocolVersion"] = "2025-06-18" })))).Content.ReadAsStringAsync())!;
        Assert.Equal("2025-06-18", init["result"]!["protocolVersion"]!.GetValue<string>());

        var note = await _client.SendAsync(Post(port, new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }));
        Assert.Equal(HttpStatusCode.Accepted, note.StatusCode);

        var tools = JsonNode.Parse(await (await _client.SendAsync(Post(port, Rpc(2, "tools/list")))).Content.ReadAsStringAsync())!;
        var names = tools["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("describe_schema", names);
        Assert.Contains("run_eql", names);
        Assert.Contains("run_sparql", names);
        Assert.DoesNotContain("propose_change", names);

        var call = Rpc(3, "tools/call", new JsonObject { ["name"] = "run_eql", ["arguments"] = new JsonObject { ["eql"] = "SELECT name FROM Person" } });
        var result = JsonNode.Parse(await (await _client.SendAsync(Post(port, call))).Content.ReadAsStringAsync())!;
        Assert.False(result["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("Ann", result["result"]!["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_non_loopback_address_without_a_token_is_refused_at_start_up()
    {
        var server = new McpServer(_store);
        Assert.Throws<InvalidOperationException>(() => new HttpTransport(server, "0.0.0.0", FreePort(), null));
        Assert.Throws<InvalidOperationException>(() => new HttpTransport(server, "192.0.2.10", FreePort(), string.Empty));
        using var ok = new HttpTransport(server, "0.0.0.0", FreePort(), "secret");
        using var loopback = new HttpTransport(server, "localhost", FreePort(), null);
    }

    [Fact]
    public async Task A_token_is_required_when_one_is_set()
    {
        var port = FreePort();
        using var transport = Start(port, "s3cret");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(Post(port, Rpc(1, "ping")))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(Post(port, Rpc(1, "ping"), "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(Post(port, Rpc(1, "ping"), "s3cret"))).StatusCode);
    }

    [Fact]
    public async Task A_web_page_on_another_origin_cannot_reach_a_tokenless_server()
    {
        var port = FreePort();
        using var transport = Start(port);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(Post(port, Rpc(1, "ping"), origin: "https://evil.example"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(Post(port, Rpc(1, "ping"), origin: "http://localhost:5173"))).StatusCode);
    }

    [Fact]
    public async Task Other_methods_bad_json_and_batches_are_answered_cleanly()
    {
        var port = FreePort();
        using var transport = Start(port);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _client.GetAsync($"http://127.0.0.1:{port}/mcp")).StatusCode);

        var bad = await _client.PostAsync($"http://127.0.0.1:{port}/mcp", new StringContent("{nope", Encoding.UTF8, "application/json"));
        Assert.Equal(-32700, JsonNode.Parse(await bad.Content.ReadAsStringAsync())!["error"]!["code"]!.GetValue<int>());

        var batch = await _client.PostAsync($"http://127.0.0.1:{port}/mcp", new StringContent("[]", Encoding.UTF8, "application/json"));
        Assert.Equal(-32600, JsonNode.Parse(await batch.Content.ReadAsStringAsync())!["error"]!["code"]!.GetValue<int>());
    }
}
