using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Mcp;

// abrdf-mcp: a read-only MCP server (stdio) over a SPARQL 1.1 store or an N-Quads file. See src/AbRdfSuite.Mcp/README.md.
var positional = args.TakeWhile(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
var arguments = ParseArguments(args.Skip(positional.Count).ToArray());
StoreArgument.Apply(arguments);
var isChanges = positional.Count > 0 && positional[0] == "changes";
if (arguments.ContainsKey("help") || arguments.ContainsKey("h")
    || (isChanges ? !arguments.ContainsKey("changes") : !arguments.ContainsKey("endpoint") && !arguments.ContainsKey("file")))
{
    await Console.Error.WriteLineAsync("""
        abrdf-mcp: read-only MCP server over an RDF store (stdio)

          --endpoint <url>          SPARQL query endpoint (Fuseki, Oxigraph, GraphDB, ...)
          --update-endpoint <url>   SPARQL update endpoint (approving changes only; defaults to --endpoint)
          --file <path.nq>          an N-Quads file, loaded in memory (never written)
          --store <url or path>     --endpoint when it starts with http:// or https://, otherwise --file
          --namespace <iri>         Ariadne namespace for bare type names
          --max-rows <n>            most rows per call (default 200)
          --timeout <seconds>       most time per call (default 30)
          --changes <folder>        let the agent propose changes (propose_change, list_changes);
                                    a person approves them with: abrdf-mcp changes ...
          --http <port>             serve MCP over HTTP (POST /mcp) instead of stdio
          --bind <address>          address for --http (default 127.0.0.1); anything but loopback needs a token
          --token-env <name>        environment variable holding the bearer token (default ABRDF_MCP_TOKEN)
          --http-allow-changes      with --changes and --http: offer propose_change over HTTP (off by default)

        """ + ChangesCommand.Usage);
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

if (isChanges && positional.ElementAtOrDefault(1) == "approve" && !arguments.ContainsKey("endpoint") && !arguments.ContainsKey("file"))
{
    await Console.Error.WriteLineAsync("Approving needs the store the changes apply to: give --endpoint <url> (and --update-endpoint if it differs) or --file <path.nq>.");
    return 2;
}

using var http = new HttpClient { Timeout = options.Timeout + TimeSpan.FromSeconds(5) };
IStoreConnector connector = arguments.TryGetValue("endpoint", out var endpoint)
    ? new SparqlHttpConnector(http, new Uri(endpoint), arguments.TryGetValue("update-endpoint", out var updateEndpoint) ? new Uri(updateEndpoint) : null)
    : arguments.TryGetValue("file", out var file)
        ? new LocalStoreConnector(file)
        : new LocalStoreConnector();

using var changes = arguments.TryGetValue("changes", out var changesFolder) && changesFolder.Length > 0
    ? new ChangeSetService(connector, new FileChangeSetStore(changesFolder), defaultNamespace: options.DefaultNamespace)
    : null;

var httpPort = 0;
if (arguments.TryGetValue("http", out var httpText) && (!int.TryParse(httpText, out httpPort) || httpPort is < 1 or > 65535))
{
    await Console.Error.WriteLineAsync("--http needs a port number from 1 to 65535.");
    return 2;
}

try
{
    if (httpPort > 0 && !isChanges)
    {
        var token = Environment.GetEnvironmentVariable(arguments.GetValueOrDefault("token-env", "ABRDF_MCP_TOKEN") is { Length: > 0 } name ? name : "ABRDF_MCP_TOKEN");
        var bind = arguments.GetValueOrDefault("bind", "127.0.0.1");
        var offered = arguments.ContainsKey("http-allow-changes") ? changes : null;
        HttpTransport transport;
        try
        {
            transport = new HttpTransport(new McpServer(connector, options, offered), bind, httpPort, token);
        }
        catch (InvalidOperationException e)
        {
            await Console.Error.WriteLineAsync(e.Message);
            return 2;
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        // Start before announcing, so that "listening on" means the socket accepts connections.
        transport.Start();
        await Console.Error.WriteLineAsync($"abrdf-mcp listening on http://{bind}:{httpPort}{HttpTransport.Path} ({(string.IsNullOrEmpty(token) ? "no token" : "bearer token required")}, {(offered is null ? "read-only" : "propose_change on")})");
        await transport.RunAsync(stop.Token);
        return 0;
    }

    if (isChanges)
    {
        return await ChangesCommand.RunAsync(
            positional.ElementAtOrDefault(1) ?? string.Empty,
            positional.ElementAtOrDefault(2),
            arguments.GetValueOrDefault("status"),
            arguments.GetValueOrDefault("note"),
            changes!,
            arguments.GetValueOrDefault("as", Environment.UserName),
            Console.Out);
    }

    await StdioTransport.RunAsync(new McpServer(connector, options, changes), Console.In, Console.Out);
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
