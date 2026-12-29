using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using AbRdfSuite.Ariadne.Connectors;

namespace AbRdfSuite.AppCore;

/// <summary>An open connection: the store connector and the HTTP client behind it, which the session owns.</summary>
public sealed class ConnectionSession : IDisposable
{
    private readonly HttpClient? http;

    internal ConnectionSession(ConnectionProfile profile, IStoreConnector connector, HttpClient? http)
    {
        Profile = profile;
        Connector = connector;
        this.http = http;
    }

    /// <summary>Gets the profile this session was opened from.</summary>
    public ConnectionProfile Profile { get; }

    /// <summary>Gets the connector for the store.</summary>
    public IStoreConnector Connector { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        http?.Dispose();
        (Connector as IDisposable)?.Dispose();
    }
}

/// <summary>The result of <see cref="ConnectionFactory.TestAsync"/>.</summary>
/// <param name="Succeeded">Whether the endpoint answered a query.</param>
/// <param name="Message">A one-line explanation, which never contains the password.</param>
/// <param name="Elapsed">How long the request took.</param>
public sealed record ConnectionTestResult(bool Succeeded, string Message, TimeSpan Elapsed);

/// <summary>Opens connections for profiles, adding HTTP Basic authentication from the credential store.</summary>
/// <param name="credentials">Where passwords are looked up.</param>
/// <param name="handler">An optional message handler, for tests. The factory does not dispose it.</param>
/// <param name="fileQueriesSeeNamedGraphs">Whether queries on a file connection also match named graphs without a <c>GRAPH</c> clause, for clients where people write their own queries.</param>
public sealed class ConnectionFactory(ICredentialStore credentials, HttpMessageHandler? handler = null, bool fileQueriesSeeNamedGraphs = false)
{
    /// <summary>Opens a connection. Nothing is sent until the first query.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="password">A password to use instead of the stored one, for example one just typed; never kept.</param>
    /// <returns>The session; the caller disposes it.</returns>
    public ConnectionSession Open(ConnectionProfile profile, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.IsFile)
        {
            return new ConnectionSession(profile, new LocalStoreConnector(profile.FilePath, fileQueriesSeeNamedGraphs), null);
        }

        var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = TimeSpan.FromSeconds(100);
        if (!string.IsNullOrEmpty(profile.Username))
        {
            var secret = !string.IsNullOrEmpty(password) ? password : profile.CredentialKey is null ? null : credentials.GetSecret(profile.CredentialKey);
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes(profile.Username + ":" + (secret ?? string.Empty)));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        var connector = new SparqlHttpConnector(http, profile.QueryEndpoint, profile.UpdateEndpoint, profile.DefaultGraph);
        return new ConnectionSession(profile, connector, http);
    }

    /// <summary>Checks that the query endpoint answers a trivial <c>ASK</c> query. Never throws for a connection problem.</summary>
    /// <param name="profile">The profile to test.</param>
    /// <param name="password">A password to use instead of the stored one; never kept.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The outcome.</returns>
    public async Task<ConnectionTestResult> TestAsync(ConnectionProfile profile, string? password = null, CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            using var session = Open(profile, password);
            var result = await session.Connector.QueryAsync("ASK { }", cancellationToken).ConfigureAwait(false);
            return result.AskResult is null
                ? new ConnectionTestResult(false, "The endpoint answered, but not with a SPARQL ASK result.", clock.Elapsed)
                : new ConnectionTestResult(true, profile.IsFile ? "Opened " + Path.GetFileName(profile.FilePath) + "." : "Connected to " + profile.QueryEndpoint.Host + ".", clock.Elapsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ConnectionTestResult(false, "Cancelled.", clock.Elapsed);
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            return new ConnectionTestResult(false, "The endpoint did not answer in time.", clock.Elapsed);
        }
        catch (Exception ex) when (ex is StoreException or HttpRequestException or InvalidOperationException or VDS.RDF.RdfException or IOException or UnauthorizedAccessException)
        {
            // A local file that is damaged or locked fails while it is opened, before any query is sent.
            return new ConnectionTestResult(false, ex.Message, clock.Elapsed);
        }
    }
}
