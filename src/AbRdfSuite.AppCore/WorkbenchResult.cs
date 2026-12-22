namespace AbRdfSuite.AppCore;

/// <summary>The outcome of running a statement in the workbench.</summary>
/// <param name="Kind">What was run.</param>
/// <param name="Columns">Column names; empty for updates and errors.</param>
/// <param name="Rows">Rows, each in the order of <paramref name="Columns"/>; unbound values are empty strings.</param>
/// <param name="Message">A one-line summary, or the error text.</param>
/// <param name="Elapsed">How long the request took.</param>
/// <param name="Graph">The graph of a CONSTRUCT or DESCRIBE query; <see langword="null"/> for other kinds.</param>
/// <param name="ResultSet">The typed SELECT or ASK result, kept so it can be written as SPARQL Results XML or JSON; <see langword="null"/> when the connector did not keep it.</param>
public sealed record WorkbenchResult(
    WorkbenchResultKind Kind,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    string Message,
    TimeSpan Elapsed,
    VDS.RDF.IGraph? Graph = null,
    VDS.RDF.Query.SparqlResultSet? ResultSet = null);

/// <summary>What a <see cref="WorkbenchResult"/> holds.</summary>
public enum WorkbenchResultKind
{
    /// <summary>A table from a SELECT query.</summary>
    Table,

    /// <summary>A graph from a CONSTRUCT or DESCRIBE query; <see cref="WorkbenchResult.Rows"/> lists its triples.</summary>
    Graph,

    /// <summary>The answer to an ASK query.</summary>
    Boolean,

    /// <summary>A SPARQL update that completed.</summary>
    Update,

    /// <summary>The request failed.</summary>
    Error,
}
