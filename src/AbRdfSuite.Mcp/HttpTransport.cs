using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AbRdfSuite.Mcp;

/// <summary>
/// Carries <see cref="McpServer"/> over the MCP Streamable HTTP transport: one JSON-RPC message per <c>POST /mcp</c>, answered with
/// <c>application/json</c>. It is stateless (no session ids) and offers no server-to-client stream, which the specification allows.
/// It binds to loopback by default; any other address needs a bearer token.
/// </summary>
public sealed class HttpTransport : IDisposable
{
    /// <summary>The path the server answers on.</summary>
    public const string Path = "/mcp";

    private const int MaxBodyBytes = 1_000_000;

    private readonly McpServer _server;
    private readonly byte[]? _token;
    private readonly HttpListener _listener = new();
    private CancellationTokenSource? _stop;
    private Task? _loop;

    /// <summary>Initializes a new instance of the <see cref="HttpTransport"/> class.</summary>
    /// <param name="server">The server.</param>
    /// <param name="bindAddress">The address to listen on: <c>127.0.0.1</c>, <c>localhost</c>, or another IPv4 address, which needs a token.</param>
    /// <param name="port">The port.</param>
    /// <param name="token">The bearer token every request must carry, or <see langword="null"/> or empty for none (loopback only).</param>
    /// <exception cref="InvalidOperationException">The address is not loopback and there is no token.</exception>
    public HttpTransport(McpServer server, string bindAddress, int port, string? token)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindAddress);
        _server = server;
        _token = string.IsNullOrEmpty(token) ? null : Encoding.UTF8.GetBytes(token);
        if (_token is null && !IsLoopback(bindAddress))
        {
            throw new InvalidOperationException($"Refusing to listen on {bindAddress}: an address that is not loopback needs a bearer token (set the environment variable named by --token-env).");
        }

        var host = bindAddress is "0.0.0.0" or "::" or "*" ? "+" : bindAddress.Contains(':', StringComparison.Ordinal) ? "[" + bindAddress.Trim('[', ']') + "]" : bindAddress;
        _listener.Prefixes.Add($"http://{host}:{port}/");
    }

    /// <summary>Tells whether an address only reaches this machine.</summary>
    /// <param name="address">An IP address or host name.</param>
    /// <returns><see langword="true"/> for <c>localhost</c> and loopback IP addresses.</returns>
    public static bool IsLoopback(string address) =>
        string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(address.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    /// <summary>Starts accepting requests in the background.</summary>
    public void Start()
    {
        if (_loop is not null)
        {
            return;
        }

        _listener.Start();
        _stop = new CancellationTokenSource();
        _loop = Task.Run(() => AcceptAsync(_stop.Token));
    }

    /// <summary>Accepts requests until cancelled.</summary>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>A task that completes when the server has stopped.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Start();
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        finally
        {
            Dispose();
        }
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        _stop?.Cancel();
        try
        {
            if (_listener.IsListening)
            {
                _listener.Stop();
            }

            _listener.Close();
        }
        catch (HttpListenerException)
        {
            // Closing a listener whose port was taken by another process must not hide the real outcome.
        }

        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The loop ends with the listener.
        }

        _stop?.Dispose();
    }

    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(context, cancellationToken), CancellationToken.None);
        }
    }

    private async Task HandleAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        var request = context.Request;
        var response = context.Response;
        try
        {
            if (request.Url?.AbsolutePath.TrimEnd('/') != Path)
            {
                await WriteAsync(response, 404, "Not found").ConfigureAwait(false);
                return;
            }

            if (!IsAuthorised(request))
            {
                response.AddHeader("WWW-Authenticate", "Bearer");
                await WriteAsync(response, 401, "Unauthorised").ConfigureAwait(false);
                return;
            }

            if (_token is null && !IsLocalOrigin(request))
            {
                await WriteAsync(response, 403, "Forbidden origin").ConfigureAwait(false);
                return;
            }

            if (request.HttpMethod != "POST")
            {
                response.AddHeader("Allow", "POST");
                await WriteAsync(response, 405, "Use POST").ConfigureAwait(false);
                return;
            }

            if (request.ContentLength64 > MaxBodyBytes)
            {
                await WriteAsync(response, 413, "Request too large").ConfigureAwait(false);
                return;
            }

            var body = await ReadBodyAsync(request.InputStream, cancellationToken).ConfigureAwait(false);
            if (body is null)
            {
                await WriteAsync(response, 413, "Request too large").ConfigureAwait(false);
                return;
            }

            JsonObject? reply;
            try
            {
                var node = JsonNode.Parse(body);
                reply = node is JsonArray
                    ? Error(-32600, "Batches are not supported; send one message per request")
                    : await _server.HandleAsync(node, cancellationToken).ConfigureAwait(false);
                if (node is not JsonArray && reply is null)
                {
                    await WriteAsync(response, 202, string.Empty).ConfigureAwait(false);
                    return;
                }
            }
            catch (JsonException)
            {
                reply = Error(-32700, "Parse error");
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                reply = Error(-32603, "Internal error: " + e.Message);
            }

            response.ContentType = "application/json";
            await WriteAsync(response, 200, reply!.ToJsonString()).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The client went away.
        }
    }

    private static JsonObject Error(int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = null,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    private static async Task<string?> ReadBodyAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBodyBytes)
            {
                return null;
            }
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static async Task WriteAsync(HttpListenerResponse response, int status, string text)
    {
        response.StatusCode = status;
        var bytes = Encoding.UTF8.GetBytes(text);
        response.ContentLength64 = bytes.Length;
        if (bytes.Length > 0)
        {
            await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        }

        response.Close();
    }

    private bool IsAuthorised(HttpListenerRequest request)
    {
        if (_token is null)
        {
            return true;
        }

        var header = request.Headers["Authorization"];
        if (header is null || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header[7..].Trim()), _token);
    }

    // Without a token the only protection against a web page reaching the server (DNS rebinding) is the origin check.
    private static bool IsLocalOrigin(HttpListenerRequest request)
    {
        var origin = request.Headers["Origin"];
        return origin is null || (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && IsLoopback(uri.Host));
    }
}
