using System.Diagnostics;
using System.Globalization;
using AbRdfSuite.Ariadne.Connectors;

namespace AbRdfSuite.AppCore;

/// <summary>Runs SPARQL queries and updates for a UI and turns the answer into a table. Holds no UI types.</summary>
public sealed class QueryWorkbench
{
    private static readonly string[] UpdateKeywords =
        ["INSERT", "DELETE", "LOAD", "CLEAR", "CREATE", "DROP", "COPY", "MOVE", "ADD", "WITH"];

    private readonly IStoreConnector connector;

    /// <summary>Initializes a new instance of the <see cref="QueryWorkbench"/> class.</summary>
    /// <param name="connector">The store to run against.</param>
    public QueryWorkbench(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        this.connector = connector;
    }

    /// <summary>Gets the store this workbench runs against, for imports and exports.</summary>
    public IStoreConnector Connector => connector;

    /// <summary>Tells a SPARQL update from a query by its first keyword after any prologue.</summary>
    /// <param name="sparql">The statement text.</param>
    /// <returns><see langword="true"/> for an update.</returns>
    public static bool IsUpdate(string sparql) => UpdateKeywords.Contains(FirstKeyword(sparql), StringComparer.OrdinalIgnoreCase);

    /// <summary>Tells a CONSTRUCT or DESCRIBE query, which answers with a graph, by its first keyword after any prologue.</summary>
    /// <param name="sparql">The statement text.</param>
    /// <returns><see langword="true"/> for a CONSTRUCT or DESCRIBE query.</returns>
    public static bool IsGraphQuery(string sparql)
    {
        var word = FirstKeyword(sparql);
        return word.Equals("CONSTRUCT", StringComparison.OrdinalIgnoreCase) || word.Equals("DESCRIBE", StringComparison.OrdinalIgnoreCase);
    }

    private static string FirstKeyword(string sparql)
    {
        ArgumentNullException.ThrowIfNull(sparql);
        var i = 0;
        while (i < sparql.Length)
        {
            if (char.IsWhiteSpace(sparql[i]))
            {
                i++;
                continue;
            }

            if (sparql[i] == '#')
            {
                while (i < sparql.Length && sparql[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            var start = i;
            while (i < sparql.Length && !char.IsWhiteSpace(sparql[i]) && sparql[i] is not ('{' or '<'))
            {
                i++;
            }

            var word = sparql[start..i];
            if (word.Equals("PREFIX", StringComparison.OrdinalIgnoreCase) || word.Equals("BASE", StringComparison.OrdinalIgnoreCase))
            {
                // Skip the rest of the declaration: an optional prefix name, then the <iri>.
                var open = sparql.IndexOf('<', i);
                var close = open < 0 ? -1 : sparql.IndexOf('>', open);
                if (close < 0)
                {
                    return word;
                }

                i = close + 1;
                continue;
            }

            return word;
        }

        return string.Empty;
    }

    /// <summary>Runs a statement and never throws for a store error: the error is returned in the result.</summary>
    /// <param name="sparql">A SPARQL query or update.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The result to show.</returns>
    public async Task<WorkbenchResult> RunAsync(string sparql, CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            if (string.IsNullOrWhiteSpace(sparql))
            {
                return Error("There is nothing to run.", clock);
            }

            if (IsUpdate(sparql))
            {
                await connector.UpdateAsync(sparql, cancellationToken).ConfigureAwait(false);
                return new WorkbenchResult(WorkbenchResultKind.Update, [], [], "Update completed.", clock.Elapsed);
            }

            if (IsGraphQuery(sparql))
            {
                if (connector is not IGraphQueryConnector graphs)
                {
                    return Error("This connection cannot run CONSTRUCT or DESCRIBE queries.", clock);
                }

                var graph = await graphs.QueryGraphAsync(sparql, cancellationToken).ConfigureAwait(false);
                var triples = graph.Triples
                    .Select(t => (IReadOnlyList<string>)[NodeText(t.Subject), NodeText(t.Predicate), NodeText(t.Object)])
                    .ToList();
                return new WorkbenchResult(
                    WorkbenchResultKind.Graph,
                    ["subject", "predicate", "object"],
                    triples,
                    string.Create(CultureInfo.InvariantCulture, $"{triples.Count} triple(s)."),
                    clock.Elapsed,
                    graph);
            }

            var result = await connector.QueryAsync(sparql, cancellationToken).ConfigureAwait(false);
            if (result.AskResult is { } answer)
            {
                return new WorkbenchResult(WorkbenchResultKind.Boolean, [], [], answer ? "true" : "false", clock.Elapsed, ResultSet: result.ResultSet);
            }

            var rows = result.Rows
                .Select(row => (IReadOnlyList<string>)result.Variables.Select(v => row.GetValueOrDefault(v) ?? string.Empty).ToList())
                .ToList();
            var message = string.Create(CultureInfo.InvariantCulture, $"{rows.Count} row(s).");
            return new WorkbenchResult(WorkbenchResultKind.Table, result.Variables, rows, message, clock.Elapsed, ResultSet: result.ResultSet);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error("Cancelled.", clock);
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            return Error("The store did not answer in time.", clock);
        }
        catch (AggregateException ex)
        {
            return Error(ex.GetBaseException().Message, clock);
        }
        catch (Exception ex) when (ex is StoreException or HttpRequestException or InvalidOperationException or VDS.RDF.RdfException or IOException)
        {
            return Error(ex.Message, clock);
        }
    }

    private static string NodeText(VDS.RDF.INode node) => node switch
    {
        VDS.RDF.IUriNode uri => uri.Uri.AbsoluteUri,
        VDS.RDF.ILiteralNode literal => literal.Value,
        VDS.RDF.IBlankNode blank => "_:" + blank.InternalID,
        _ => node.ToString() ?? string.Empty,
    };

    private static WorkbenchResult Error(string message, Stopwatch clock) =>
        new(WorkbenchResultKind.Error, [], [], message, clock.Elapsed);
}
