using System.Net;
using System.Net.Http.Headers;
using AbRdfSuite.AppCore;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class WorkbenchPoolTests
{
    private static readonly ConnectionProfile Secured = new("Secured", new Uri("http://store.test/sparql"), CredentialKey: "robinsparql:Secured", Username: "ada");

    [Fact]
    public async Task A_profile_with_a_user_name_signs_in_with_the_stored_password()
    {
        var handler = new RecordingHandler();
        var credentials = new InMemoryCredentialStore();
        credentials.SetSecret("robinsparql:Secured", "s3cret");
        using var pool = new WorkbenchPool(new ConnectionFactory(credentials, handler));

        var result = await pool.Get(Secured).RunAsync("ASK { }");

        Assert.Equal(WorkbenchResultKind.Boolean, result.Kind);
        Assert.Equal(new AuthenticationHeaderValue("Basic", Convert.ToBase64String("ada:s3cret"u8.ToArray())), handler.Authorization);
    }

    [Fact]
    public async Task A_profile_without_a_user_name_sends_no_credentials()
    {
        var handler = new RecordingHandler();
        using var pool = new WorkbenchPool(new ConnectionFactory(new InMemoryCredentialStore(), handler));

        await pool.Get(new ConnectionProfile("Open", new Uri("http://store.test/sparql"))).RunAsync("ASK { }");

        Assert.Null(handler.Authorization);
    }

    [Fact]
    public async Task The_connection_is_reused_until_it_is_reset_and_then_reads_the_new_password()
    {
        var handler = new RecordingHandler();
        var credentials = new InMemoryCredentialStore();
        credentials.SetSecret("robinsparql:Secured", "one");
        using var pool = new WorkbenchPool(new ConnectionFactory(credentials, handler));

        var first = pool.Get(Secured);
        Assert.Same(first, pool.Get(Secured));

        credentials.SetSecret("robinsparql:Secured", "two");
        pool.Reset();
        await pool.Get(Secured).RunAsync("ASK { }");

        Assert.NotSame(first, pool.Get(Secured));
        Assert.Equal(new AuthenticationHeaderValue("Basic", Convert.ToBase64String("ada:two"u8.ToArray())), handler.Authorization);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public AuthenticationHeaderValue? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"head\":{},\"boolean\":true}", System.Text.Encoding.UTF8, "application/sparql-results+json"),
            });
        }
    }
}
