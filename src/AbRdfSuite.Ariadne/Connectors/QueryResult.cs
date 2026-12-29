namespace AbRdfSuite.Ariadne.Connectors;

/// <summary>A SPARQL query result: variable names plus rows, or a boolean for ASK queries.</summary>
/// <param name="Variables">Variable names in result order.</param>
/// <param name="Rows">One dictionary per solution; unbound variables are <see langword="null"/>. IRIs are returned as their text, literals as their lexical form.</param>
/// <param name="AskResult">The answer to an ASK query, otherwise <see langword="null"/>.</param>
/// <param name="ResultSet">The typed result (IRI, literal, language, datatype, blank node) as the store returned it, when the connector keeps it; used to write SPARQL Results XML and JSON.</param>
public sealed record QueryResult(
    IReadOnlyList<string> Variables,
    IReadOnlyList<IReadOnlyDictionary<string, string?>> Rows,
    bool? AskResult = null,
    VDS.RDF.Query.SparqlResultSet? ResultSet = null)
{
    /// <summary>Gets an empty result.</summary>
    public static QueryResult Empty { get; } = new([], []);
}
