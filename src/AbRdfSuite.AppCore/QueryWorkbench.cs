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

    /// <summary>Tells a SPARQL update from a query by its first keyword after any prologue.</summary>
    /// <param name="sparql">The statement text.</param>
    /// <returns><see langword="true"/> for an update.</returns>
    public static bool IsUpdate(string sparql)
    {
        ArgumentNullException.ThrowIfNull(sparql);
        foreach (var raw in sparql.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var word = line.Split([' ', '\t', '{', '<'], 2)[0];
            if (word.Equals("PREFIX", StringComparison.OrdinalIgnoreCase) || word.Equals("BASE", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return UpdateKeywords.Contains(word, StringComparer.OrdinalIgnoreCase);
        }

        return false;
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

            var result = await connector.QueryAsync(sparql, cancellationToken).ConfigureAwait(false);
            if (result.AskResult is { } answer)
            {
                return new WorkbenchResult(WorkbenchResultKind.Boolean, [], [], answer ? "true" : "false", clock.Elapsed);
            }

            var rows = result.Rows
                .Select(row => (IReadOnlyList<string>)result.Variables.Select(v => row.GetValueOrDefault(v) ?? string.Empty).ToList())
                .ToList();
            var message = string.Create(CultureInfo.InvariantCulture, $"{rows.Count} row(s).");
            return new WorkbenchResult(WorkbenchResultKind.Table, result.Variables, rows, message, clock.Elapsed);
        }
        catch (OperationCanceledException)
        {
            return Error("Cancelled.", clock);
        }
        catch (Exception ex) when (ex is StoreException or HttpRequestException or InvalidOperationException or VDS.RDF.RdfException)
        {
            return Error(ex.Message, clock);
        }
    }

    private static WorkbenchResult Error(string message, Stopwatch clock) =>
        new(WorkbenchResultKind.Error, [], [], message, clock.Elapsed);
}
