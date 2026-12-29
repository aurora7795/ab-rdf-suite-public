using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Eql;

/// <summary>
/// Runs every golden EQL statement through the whole path (EQL, XML, services, SPARQL) and checks that each query and
/// update that reaches the store is valid SPARQL 1.1 (#32). The same script runs on Fuseki and Oxigraph in the live tests.
/// </summary>
public sealed class GoldenSparqlTests
{
    private const string Ns = "http://example.org/golden#";

    /// <summary>Runs the golden script. Statements that the store state cannot satisfy raise an Ariadne error and are skipped.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="ns">The namespace for unqualified type names.</param>
    /// <returns>The number of statements that ran to completion.</returns>
    internal static async Task<int> RunGoldenScriptAsync(IStoreConnector connector, string ns, bool keepWithinNamespace = false, Action<string, int>? afterStatement = null)
    {
        var counter = 0;
        var session = new AriadneSession(connector, new EqlTranslator(), newUid: () => "g" + ++counter, defaultNamespace: ns);
        var completed = 0;
        foreach (var (name, statement) in GoldenEqlTests.ValidCases())
        {
            try
            {
                // A shared live store must not receive data outside the test namespace, so absolute IRIs are moved into it.
                await session.ExecuteEqlAsync(keepWithinNamespace ? statement.Replace("http://example.org/ns#", ns, StringComparison.Ordinal).Replace("http://example.org/graph", ns + "graph", StringComparison.Ordinal) : statement);
                completed++;
                afterStatement?.Invoke(name, 0);
            }
            catch (AriadneGeneralException e)
            {
                // The statement is well formed but this store does not hold what it refers to.
                afterStatement?.Invoke(name, 1);
                _ = e;
            }
        }

        return completed;
    }

    [Fact]
    public async Task Every_golden_statement_sends_only_valid_sparql_11()
    {
        using var store = new InMemoryStoreConnector();
        var checking = new SyntaxCheckingConnector(store);

        var completed = await RunGoldenScriptAsync(checking, Ns);

        Assert.True(checking.Checked > 40, $"Only {checking.Checked} queries and updates were sent");
        Assert.True(completed > 20, $"Only {completed} statements completed");
    }

    /// <summary>
    /// Pins what every golden statement sends to the store (#54, replaces the comparison with the legacy XML). The files in
    /// <c>tests/golden/sparql</c> hold the queries and updates in the order they were sent. To change them on purpose, run the
    /// test with the environment variable <c>UPDATE_GOLDEN=1</c>, review the diff and say why in the commit message.
    /// </summary>
    [Fact]
    public async Task Every_golden_statement_sends_the_recorded_sparql()
    {
        using var store = new InMemoryStoreConnector();
        var recording = new RecordingConnector(store);
        var seen = 0;
        var actual = new Dictionary<string, string>();

        await RunGoldenScriptAsync(recording, Ns, afterStatement: (name, failed) =>
        {
            var text = string.Join("\n\n", recording.Sent.Skip(seen).Select(sent => sent.TrimEnd()));
            seen = recording.Sent.Count;
            actual[name] = (failed == 1 ? "# the store rejected this statement\n" : string.Empty) + text + "\n";
        });

        var update = Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1";
        Directory.CreateDirectory(GoldenEqlTests.SparqlDirectory);
        var problems = new List<string>();
        foreach (var (name, text) in actual)
        {
            var path = Path.Combine(GoldenEqlTests.SparqlDirectory, name + ".sparql");
            if (update)
            {
                File.WriteAllText(path, text);
            }
            else if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != text)
            {
                problems.Add(name);
            }
        }

        Assert.True(problems.Count == 0, "The SPARQL sent differs from tests/golden/sparql for: " + string.Join(", ", problems));
        Assert.Equal(GoldenEqlTests.ValidCases().Count(), actual.Count);
    }
}
