using System.Net;
using System.Text;
using AbRdfSuite.AppCore;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class ShellTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "abrdf-shell-" + Guid.NewGuid().ToString("N"));
    private readonly StubHandler handler = new();

    public void Dispose()
    {
        handler.Dispose();
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private string WorkspacePath => Path.Combine(directory, "workspace.json");

    private ShellViewModel Open(ICredentialStore? credentials = null, bool persist = true) =>
        new(credentials ?? new InMemoryCredentialStore(), new ConnectionFactory(credentials ?? new InMemoryCredentialStore(), handler), persist ? new WorkspaceStore(WorkspacePath) : null);

    [Fact]
    public void The_environment_store_maps_keys_to_variable_names_and_is_read_only()
    {
        Assert.Equal("ABRDF_SECRET_MORSE_MY_STORE", EnvironmentCredentialStore.VariableName("morse:My Store"));
        var store = new EnvironmentCredentialStore();
        Assert.False(store.CanStore);
        Assert.Throws<NotSupportedException>(() => store.SetSecret("k", "v"));
        Environment.SetEnvironmentVariable("ABRDF_SECRET_TEST_KEY_1", "s3cret");
        try
        {
            Assert.Equal("s3cret", store.GetSecret("test-key-1"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ABRDF_SECRET_TEST_KEY_1", null);
        }

        Assert.Null(store.GetSecret("no-such-key-xyz"));
    }

    [Fact]
    public void The_chain_reads_from_the_first_store_that_has_a_key_and_writes_to_the_first_that_can()
    {
        var memory = new InMemoryCredentialStore();
        var chain = new ChainedCredentialStore(new EnvironmentCredentialStore(), memory);
        Assert.True(chain.CanStore);
        chain.SetSecret("a", "1");
        Assert.Equal("1", memory.GetSecret("a"));
        Assert.Equal("1", chain.GetSecret("a"));
        chain.RemoveSecret("a");
        Assert.Null(chain.GetSecret("a"));
        Assert.Throws<NotSupportedException>(() => new ChainedCredentialStore(new EnvironmentCredentialStore()).SetSecret("a", "1"));
    }

    [Fact]
    public async Task A_test_sends_basic_credentials_from_the_store_and_reports_success()
    {
        var credentials = new InMemoryCredentialStore();
        credentials.SetSecret("key", "pw");
        var factory = new ConnectionFactory(credentials, handler);
        var profile = new ConnectionProfile("P", new Uri("http://store.example/sparql"), CredentialKey: "key", Username: "ada");

        var result = await factory.TestAsync(profile);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("ada:pw")), handler.LastAuthorization);
        Assert.DoesNotContain("pw", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_endpoint_gives_a_failed_result_not_an_exception()
    {
        handler.Status = HttpStatusCode.Unauthorized;
        var result = await new ConnectionFactory(new InMemoryCredentialStore(), handler).TestAsync(ConnectionProfile.LocalFuseki);
        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Message);
    }

    [Fact]
    public void A_workspace_file_that_cannot_be_written_is_logged_and_does_not_fail_the_save()
    {
        Directory.CreateDirectory(directory);
        var blocker = Path.Combine(directory, "blocker");
        File.WriteAllText(blocker, "a file where a folder is needed");
        var credentials = new InMemoryCredentialStore();
        using var shell = new ShellViewModel(credentials, new ConnectionFactory(credentials, handler), new WorkspaceStore(Path.Combine(blocker, "workspace.json")));
        shell.New();
        shell.Name = "Blocked";
        shell.QueryEndpoint = "http://blocked.example/sparql";

        Assert.True(shell.Save());

        Assert.Contains(shell.Log.Entries, e => e.Message.Contains("could not be saved", StringComparison.Ordinal));
    }

    [Fact]
    public void Saving_validates_the_form_and_keeps_the_password_out_of_the_workspace_file()
    {
        var credentials = new InMemoryCredentialStore();
        using var shell = Open(credentials);
        shell.New();
        shell.Name = "Secure";
        shell.QueryEndpoint = "http://secure.example/sparql";
        shell.Username = "ada";
        shell.Password = "hunter2-very-secret";

        Assert.True(shell.Save());

        Assert.Equal(string.Empty, shell.Password);
        Assert.Equal("hunter2-very-secret", credentials.GetSecret("morse:Secure"));
        var file = File.ReadAllText(WorkspacePath);
        Assert.DoesNotContain("hunter2", file, StringComparison.Ordinal);
        Assert.Contains("morse:Secure", file, StringComparison.Ordinal);
        Assert.Contains("ada", file, StringComparison.Ordinal);
    }

    [Fact]
    public void With_a_read_only_store_the_password_is_dropped_and_the_variable_to_set_is_named()
    {
        using var shell = Open(new EnvironmentCredentialStore());
        shell.New();
        shell.Name = "Env";
        shell.QueryEndpoint = "http://env.example/sparql";
        shell.Username = "ada";
        shell.Password = "typed";

        Assert.True(shell.Save());

        Assert.Contains("ABRDF_SECRET_MORSE_ENV", shell.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("typed", File.ReadAllText(WorkspacePath), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "http://a/sparql", "", "", "name")]
    [InlineData("N", "not a url", "", "", "query endpoint")]
    [InlineData("N", "ftp://a/sparql", "", "", "query endpoint")]
    [InlineData("N", "http://a/sparql", "nope", "", "update endpoint")]
    [InlineData("N", "http://a/sparql", "", "relative", "default graph")]
    public void Invalid_forms_are_rejected_with_a_reason(string name, string query, string update, string graph, string expected)
    {
        using var shell = Open(persist: false);
        shell.New();
        shell.Name = name;
        shell.QueryEndpoint = query;
        shell.UpdateEndpoint = update;
        shell.DefaultGraph = graph;

        Assert.False(shell.Save());
        Assert.Contains(expected, shell.Status, StringComparison.OrdinalIgnoreCase);
        Assert.Single(shell.Profiles);
    }

    [Fact]
    public void Profiles_can_be_created_selected_deleted_and_survive_a_restart()
    {
        using (var shell = Open())
        {
            shell.New();
            shell.Name = "Oxigraph";
            shell.QueryEndpoint = "http://localhost:7878/query";
            shell.AriadneNamespace = "http://example.org/ont#";
            Assert.True(shell.Save());
            Assert.Equal(2, shell.Profiles.Count);
        }

        using (var shell = Open())
        {
            Assert.Equal(["Local Fuseki", "Oxigraph"], shell.Profiles.Select(p => p.Name));
            shell.Selected = shell.Profiles[1];
            Assert.Equal("http://example.org/ont#", shell.AriadneNamespace);
            Assert.True(shell.Delete());
            Assert.Equal("Local Fuseki", shell.Name);
            Assert.False(shell.Delete());
        }

        using var again = Open();
        Assert.Single(again.Profiles);
    }

    [Fact]
    public async Task Connect_tests_saves_and_opens_a_session_and_disconnect_closes_it()
    {
        var credentials = new InMemoryCredentialStore();
        using var shell = Open(credentials);
        shell.New();
        shell.Name = "Live";
        shell.QueryEndpoint = "http://live.example/sparql";
        shell.Username = "ada";
        shell.Password = "pw";

        await shell.ConnectAsync();

        Assert.True(shell.IsConnected, shell.Status);
        Assert.Equal("Connected to Live.", shell.Status);
        Assert.Equal("pw", credentials.GetSecret("morse:Live"));
        Assert.Contains(shell.Profiles, p => p.Name == "Live");
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("ada:pw")), handler.LastAuthorization);

        shell.Disconnect();
        Assert.False(shell.IsConnected);
    }

    [Fact]
    public async Task Connect_to_a_dead_endpoint_saves_nothing_and_stays_disconnected()
    {
        handler.Status = HttpStatusCode.ServiceUnavailable;
        using var shell = Open();
        shell.New();
        shell.Name = "Dead";
        shell.QueryEndpoint = "http://dead.example/sparql";

        await shell.ConnectAsync();

        Assert.False(shell.IsConnected);
        Assert.StartsWith("Failed:", shell.Status, StringComparison.Ordinal);
        Assert.Single(shell.Profiles);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string? LastAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastAuthorization = request.Headers.Authorization?.ToString();
            var response = new HttpResponseMessage(Status)
            {
                Content = new StringContent("{\"head\":{},\"boolean\":true}", Encoding.UTF8, "application/sparql-results+json"),
            };
            return Task.FromResult(response);
        }
    }
}
