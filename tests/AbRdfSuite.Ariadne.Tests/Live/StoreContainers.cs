using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace AbRdfSuite.Ariadne.Tests.Live;

/// <summary>
/// Starts Apache Jena Fuseki and Oxigraph in Docker for the live tests, once per test run, so that
/// <c>dotnet test</c> needs nothing but Docker. Containers are used when Docker is detected, unless
/// <c>ABRDF_TESTCONTAINERS=0</c>. On Windows, where Docker usually runs Windows containers, set <c>ABRDF_TESTCONTAINERS=1</c> to opt in.
/// <c>ABRDF_LIVE_FUSEKI</c> and <c>ABRDF_LIVE_OXIGRAPH</c> take precedence and point the tests at an existing store.
/// </summary>
internal static class StoreContainers
{
    private const string FusekiImage = "secoresearch/fuseki:6.4.0";
    private const string OxigraphImage = "ghcr.io/oxigraph/oxigraph:0.5.14";

    private static readonly Lazy<Task<(Uri Query, Uri Update)>> Fuseki = new(StartFusekiAsync);
    private static readonly Lazy<Task<(Uri Query, Uri Update)>> Oxigraph = new(StartOxigraphAsync);
    private static readonly List<IContainer> Started = [];

    static StoreContainers()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => StopAll();
    }

    /// <summary>Gets a value indicating whether the live tests should start containers.</summary>
    public static bool Enabled { get; } = DetectDocker();

    /// <summary>Starts (once) and returns the Fuseki endpoints.</summary>
    /// <returns>Query and update endpoints.</returns>
    public static Task<(Uri Query, Uri Update)> FusekiAsync() => Fuseki.Value;

    /// <summary>Starts (once) and returns the Oxigraph endpoints.</summary>
    /// <returns>Query and update endpoints.</returns>
    public static Task<(Uri Query, Uri Update)> OxigraphAsync() => Oxigraph.Value;

    private static bool DetectDocker()
    {
        var setting = Environment.GetEnvironmentVariable("ABRDF_TESTCONTAINERS");
        if (setting is "0" or "false")
        {
            return false;
        }

        if (setting is "1" or "true")
        {
            return true;
        }

        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        return Environment.GetEnvironmentVariable("DOCKER_HOST") is { Length: > 0 }
            || File.Exists("/var/run/docker.sock")
            || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker", "run", "docker.sock"));
    }

    private static async Task<(Uri, Uri)> StartFusekiAsync()
    {
        var config = await File.ReadAllBytesAsync(FindRepositoryFile("docker/fuseki/ds.ttl")).ConfigureAwait(false);
        var container = new ContainerBuilder(FusekiImage)
            .WithPortBinding(3030, assignRandomHostPort: true)
            .WithEnvironment("JAVA_OPTIONS", "-Xmx1g")
            .WithResourceMapping(config, FilePath.Of("/fuseki-base/configuration/assembler.ttl"))
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(3030).ForPath("/$/ping")))
            .Build();
        await StartAsync(container).ConfigureAwait(false);
        var root = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(3030)}/ds/");
        return (new Uri(root, "sparql"), new Uri(root, "update"));
    }

    private static async Task<(Uri, Uri)> StartOxigraphAsync()
    {
        var container = new ContainerBuilder(OxigraphImage)
            .WithPortBinding(7878, assignRandomHostPort: true)
            .WithCommand("serve", "--location", "/data", "--bind", "0.0.0.0:7878")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(7878).ForPath("/")))
            .Build();
        await StartAsync(container).ConfigureAwait(false);
        var root = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(7878)}/");
        return (new Uri(root, "query"), new Uri(root, "update"));
    }

    private static async Task StartAsync(IContainer container)
    {
        await container.StartAsync().ConfigureAwait(false);
        lock (Started)
        {
            Started.Add(container);
        }
    }

    private static void StopAll()
    {
        lock (Started)
        {
            foreach (var container in Started)
            {
                container.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            Started.Clear();
        }
    }

    private static string FindRepositoryFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"Could not find '{relativePath}' above '{AppContext.BaseDirectory}'.");
    }
}
