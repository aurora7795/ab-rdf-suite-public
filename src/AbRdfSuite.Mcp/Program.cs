using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Mcp;

// abrdf-mcp: a read-only MCP server (stdio) over a SPARQL 1.1 store or an N-Quads file. See src/AbRdfSuite.Mcp/README.md.
var arguments = ParseArguments(args);
if (arguments.ContainsKey("help") || arguments.ContainsKey("h") || (!arguments.ContainsKey("endpoint") && !arguments.ContainsKey("file")))
{
    await Console.Error.WriteLineAsync("""
        abrdf-mcp: read-only MCP server over an RDF store (stdio)

          --endpoint <url>          SPARQL query endpoint (Fuseki, Oxigraph, GraphDB, ...)
          --update-endpoint <url>   SPARQL update endpoint (not used; the server is read-only)
          --file <path.nq>          an N-Quads file, loaded in memory (never written)
          --namespace <iri>         Ariadne namespace for bare type names
          --max-rows <n>            most rows per call (default 200)
          --timeout <seconds>       most time per call (default 30)
        """);
    return arguments.ContainsKey("help") || arguments.ContainsKey("h") ? 0 : 2;
}

var options = new McpOptions { DefaultNamespace = arguments.GetValueOrDefault("namespace", string.Empty) };
if (arguments.TryGetValue("max-rows", out var rows) && int.TryParse(rows, out var maxRows) && maxRows > 0)
{
    options.MaxRows = maxRows;
}

if (arguments.TryGetValue("timeout", out var seconds) && double.TryParse(seconds, out var timeout) && timeout > 0)
{
    options.Timeout = TimeSpan.FromSeconds(timeout);
}

using var http = new HttpClient { Timeout = options.Timeout + TimeSpan.FromSeconds(5) };
IStoreConnector connector = arguments.TryGetValue("endpoint", out var endpoint)
    ? new SparqlHttpConnector(http, new Uri(endpoint))
    : new LocalStoreConnector(arguments["file"]);

try
{
    await StdioTransport.RunAsync(new McpServer(connector, options), Console.In, Console.Out);
    return 0;
}
finally
{
    (connector as IDisposable)?.Dispose();
}

static Dictionary<string, string> ParseArguments(string[] args)
{
    var parsed = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i].StartsWith("--", StringComparison.Ordinal))
        {
            var key = args[i][2..];
            parsed[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : string.Empty;
        }
    }

    return parsed;
}
