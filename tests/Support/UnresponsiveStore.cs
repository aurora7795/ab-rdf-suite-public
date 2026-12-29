using System.Net;
using System.Net.Sockets;
using AbRdfSuite.Ariadne.Connectors;

namespace AbRdfSuite.Support;

/// <summary>A TCP server that accepts connections and never answers: what a firewalled or paused store looks like to a client.</summary>
internal sealed class HungServer : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> held = [];
    private readonly CancellationTokenSource stop = new();

    public HungServer()
    {
        listener.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(stop.Token);
                    lock (held)
                    {
                        held.Add(client);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Stopped.
            }
            catch (ObjectDisposedException)
            {
                // Stopped.
            }
        });
    }

    /// <summary>Gets a SPARQL query address that this server owns.</summary>
    public Uri Endpoint => new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/sparql");

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
        lock (held)
        {
            foreach (var client in held)
            {
                client.Dispose();
            }
        }

        stop.Dispose();
    }
}

/// <summary>Builds connectors for a store that is stopped or hung, using the real HTTP connector and a short real HTTP timeout.</summary>
internal static class StoreFailures
{
    /// <summary>Gets a query address on which nothing listens, as when the store has been stopped.</summary>
    public static Uri StoppedEndpoint
    {
        get
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/sparql");
        }
    }

    public static SparqlHttpConnector Connector(Uri endpoint, TimeSpan? timeout = null) =>
        new(new HttpClient { Timeout = timeout ?? TimeSpan.FromMilliseconds(500) }, endpoint, endpoint);
}

/// <summary>A store that can be pointed somewhere else half way through a test, to stop it "while Morse is open".</summary>
/// <param name="inner">The store to start with.</param>
internal sealed class SwitchableStore(IStoreConnector inner) : IStoreConnector
{
    private volatile IStoreConnector current = inner;

    public Uri? DefaultGraph => current.DefaultGraph;

    public void SwitchTo(IStoreConnector other) => current = other;

    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) => current.QueryAsync(sparqlQuery, cancellationToken);

    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => current.UpdateAsync(sparqlUpdate, cancellationToken);
}
