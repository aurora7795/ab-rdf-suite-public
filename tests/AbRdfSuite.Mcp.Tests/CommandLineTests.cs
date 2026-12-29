using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace AbRdfSuite.Mcp.Tests;

/// <summary>The real <c>abrdf-mcp</c> program started as a separate process, as the manual check for the HTTP transport does (#191).</summary>
public sealed class CommandLineTests
{
    private const string Tools = """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""";

    private static string Demo()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "demo.nq");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("samples/demo.nq was not found above the test folder.");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [Fact]
    public async Task StoreSettingGivenAPathLoadsThatFile()
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "abrdf-mcp.dll"));
        foreach (var argument in new[] { "--store", Demo(), "--namespace", "http://example.org/demo#" })
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"describe_schema","arguments":{}}}""");
        process.StandardInput.Close();
        var line = await process.StandardOutput.ReadLineAsync();
        await process.WaitForExitAsync();
        Assert.Contains("Person", line, StringComparison.Ordinal);
    }

    private sealed class Server : IDisposable
    {
        private readonly Process process;
        private readonly StringBuilder error = new();
        private readonly TaskCompletionSource listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Server(int port, string? token, params string[] extra)
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "abrdf-mcp.dll"));
            foreach (var argument in new[] { "--file", Demo(), "--http", port.ToString(System.Globalization.CultureInfo.InvariantCulture) }.Concat(extra))
            {
                info.ArgumentList.Add(argument);
            }

            info.Environment.Remove("ABRDF_MCP_TOKEN");
            if (token is not null)
            {
                info.Environment["ABRDF_MCP_TOKEN"] = token;
            }

            process = Process.Start(info)!;
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null)
                {
                    return;
                }

                lock (error)
                {
                    error.AppendLine(e.Data);
                }

                if (e.Data.Contains("listening on", StringComparison.Ordinal))
                {
                    listening.TrySetResult();
                }
            };
            process.BeginErrorReadLine();
            process.OutputDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
        }

        public string Error
        {
            get
            {
                lock (error)
                {
                    return error.ToString();
                }
            }
        }

        public async Task<bool> WaitUntilListeningAsync()
        {
            try
            {
                await listening.Task.WaitAsync(TimeSpan.FromSeconds(60));
                return true;
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        public bool WaitForExit(TimeSpan time)
        {
            if (!process.WaitForExit(time))
            {
                return false;
            }

            // Waiting without a limit as well lets the asynchronous error reader finish what the program printed.
            process.WaitForExit();
            return true;
        }

        public int ExitCode => process.ExitCode;

        public void Dispose()
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            process.WaitForExit();
            process.Dispose();
        }
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, int port, string body, string? token = null)
    {
        // The program prints that it is listening a moment before the socket accepts, so retry a refused connection.
        for (var attempt = 0; ; attempt++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/mcp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            try
            {
                return await client.SendAsync(request);
            }
            catch (HttpRequestException) when (attempt < 50)
            {
                await Task.Delay(100);
            }
        }
    }

    [Fact]
    public async Task The_program_serves_the_tool_list_over_http_and_describe_schema_works()
    {
        var port = FreePort();
        using var server = new Server(port, null);
        Assert.True(await server.WaitUntilListeningAsync(), server.Error);
        using var client = new HttpClient();

        var list = JsonNode.Parse(await (await PostAsync(client, port, Tools)).Content.ReadAsStringAsync())!;
        var names = list["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("describe_schema", names);

        var call = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"describe_schema","arguments":{}}}""";
        var described = JsonNode.Parse(await (await PostAsync(client, port, call)).Content.ReadAsStringAsync())!;
        Assert.False(described["result"]!["isError"]?.GetValue<bool>() ?? false);
    }

    [Fact]
    public void Binding_to_every_address_without_a_token_refuses_to_start()
    {
        using var server = new Server(FreePort(), null, "--bind", "0.0.0.0");
        Assert.True(server.WaitForExit(TimeSpan.FromSeconds(60)), "The program kept running.");
        Assert.Equal(2, server.ExitCode);
        Assert.Contains("token", server.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task With_a_token_set_and_every_address_bound_the_server_answers_only_with_the_bearer_header()
    {
        var port = FreePort();
        using var server = new Server(port, "dummy-token-for-test", "--bind", "0.0.0.0");
        Assert.True(await server.WaitUntilListeningAsync(), server.Error);
        using var client = new HttpClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, port, Tools)).StatusCode);
        var ok = await PostAsync(client, port, Tools, "dummy-token-for-test");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("describe_schema", await ok.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
