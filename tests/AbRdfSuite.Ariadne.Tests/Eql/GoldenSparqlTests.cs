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
    internal static async Task<int> RunGoldenScriptAsync(IStoreConnector connector, string ns, bool keepWithinNamespace = false)
    {
        var counter = 0;
        var session = new AriadneSession(connector, new EqlTranslator(), newUid: () => "g" + ++counter, defaultNamespace: ns);
        var completed = 0;
        foreach (var statement in GoldenEqlTests.ValidStatements())
        {
            try
            {
                // A shared live store must not receive data outside the test namespace, so absolute IRIs are moved into it.
                await session.ExecuteEqlAsync(keepWithinNamespace ? statement.Replace("http://example.org/ns#", ns, StringComparison.Ordinal).Replace("http://example.org/graph", ns + "graph", StringComparison.Ordinal) : statement);
                completed++;
            }
            catch (AriadneGeneralException)
            {
                // The statement is well formed but this store does not hold what it refers to.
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
}
