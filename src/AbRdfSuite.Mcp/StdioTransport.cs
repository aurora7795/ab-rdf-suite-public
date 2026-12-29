using System.Text.Json;
using System.Text.Json.Nodes;

namespace AbRdfSuite.Mcp;

/// <summary>Carries <see cref="McpServer"/> over a pair of streams, one JSON message per line (the MCP stdio transport).</summary>
public static class StdioTransport
{
    /// <summary>Reads requests until the input ends and writes each response.</summary>
    /// <param name="server">The server.</param>
    /// <param name="input">Where requests arrive, one per line.</param>
    /// <param name="output">Where responses go, one per line. Nothing else is ever written here.</param>
    /// <param name="cancellationToken">Stops the loop.</param>
    /// <returns>A task that completes when the input ends.</returns>
    public static async Task RunAsync(McpServer server, TextReader input, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        while (await input.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonObject? response;
            try
            {
                response = await server.HandleAsync(JsonNode.Parse(line), cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                response = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = new JsonObject { ["code"] = -32700, ["message"] = "Parse error" } };
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One bad request must never end the session.
                response = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = new JsonObject { ["code"] = -32603, ["message"] = "Internal error: " + e.Message } };
            }

            if (response is not null)
            {
                await output.WriteLineAsync(response.ToJsonString().AsMemory(), cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
