namespace AbRdfSuite.AppCore;

/// <summary>The outcome of running a statement in the workbench.</summary>
/// <param name="Kind">What was run.</param>
/// <param name="Columns">Column names; empty for updates and errors.</param>
/// <param name="Rows">Rows, each in the order of <paramref name="Columns"/>; unbound values are empty strings.</param>
/// <param name="Message">A one-line summary, or the error text.</param>
/// <param name="Elapsed">How long the request took.</param>
public sealed record WorkbenchResult(
    WorkbenchResultKind Kind,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    string Message,
    TimeSpan Elapsed);

/// <summary>What a <see cref="WorkbenchResult"/> holds.</summary>
public enum WorkbenchResultKind
{
    /// <summary>A table from a SELECT query.</summary>
    Table,

    /// <summary>The answer to an ASK query.</summary>
    Boolean,

    /// <summary>A SPARQL update that completed.</summary>
    Update,

    /// <summary>The request failed.</summary>
    Error,
}
