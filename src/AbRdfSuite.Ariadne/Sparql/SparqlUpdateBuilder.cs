using System.Text;

namespace AbRdfSuite.Ariadne.Sparql;

/// <summary>
/// Builds SPARQL 1.1 Update operations with a single, consistent graph strategy. Replaces the legacy
/// <c>MODIFY GRAPH</c>, <c>DELETE from GRAPH</c> and <c>INSERT DATA into</c> forms,
/// which Fuseki and Oxigraph reject.
/// </summary>
public static class SparqlUpdateBuilder
{
    /// <summary>Builds <c>INSERT DATA { GRAPH &lt;g&gt; { ... } }</c>.</summary>
    /// <param name="graph">The target graph, or <see langword="null"/> for the default graph.</param>
    /// <param name="triples">The ground triples to insert.</param>
    /// <returns>The update operation.</returns>
    public static string InsertData(Uri? graph, IEnumerable<Triple> triples) =>
        "INSERT DATA { " + InGraph(graph, Patterns(triples)) + " }";

    /// <summary>Builds <c>DELETE DATA { GRAPH &lt;g&gt; { ... } }</c>.</summary>
    /// <param name="graph">The target graph, or <see langword="null"/> for the default graph.</param>
    /// <param name="triples">The ground triples to delete.</param>
    /// <returns>The update operation.</returns>
    public static string DeleteData(Uri? graph, IEnumerable<Triple> triples) =>
        "DELETE DATA { " + InGraph(graph, Patterns(triples)) + " }";

    /// <summary>Builds <c>WITH &lt;g&gt; DELETE { ... } WHERE { ... }</c>.</summary>
    /// <param name="graph">The graph to modify, or <see langword="null"/> for the default graph.</param>
    /// <param name="delete">Patterns to delete.</param>
    /// <param name="where">Patterns to match.</param>
    /// <returns>The update operation.</returns>
    public static string DeleteWhere(Uri? graph, IEnumerable<Triple> delete, IEnumerable<Triple> where) =>
        With(graph) + "DELETE { " + Patterns(delete) + " } WHERE { " + Patterns(where) + " }";

    /// <summary>Builds <c>WITH &lt;g&gt; DELETE { ... } INSERT { ... } WHERE { ... }</c>, the standard form of the legacy <c>MODIFY</c>.</summary>
    /// <param name="graph">The graph to modify, or <see langword="null"/> for the default graph.</param>
    /// <param name="delete">Patterns to delete.</param>
    /// <param name="insert">Patterns to insert.</param>
    /// <param name="where">Patterns to match. May be empty when the data is ground.</param>
    /// <returns>The update operation.</returns>
    public static string Modify(Uri? graph, IEnumerable<Triple> delete, IEnumerable<Triple> insert, IEnumerable<Triple> where) =>
        With(graph)
        + "DELETE { " + Patterns(delete) + " } INSERT { " + Patterns(insert) + " } WHERE { " + Patterns(where) + " }";

    /// <summary>Joins operations into one request. SPARQL 1.1 Update applies the whole request atomically per the Protocol and removes the need for the legacy regex splitter.</summary>
    /// <param name="operations">The operations in execution order.</param>
    /// <returns>The request text.</returns>
    public static string Script(IEnumerable<string> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var list = operations.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim().TrimEnd(';').TrimEnd()).ToList();
        return string.Join(" ;\n", list);
    }

    /// <summary>Wraps a group pattern in <c>GRAPH &lt;g&gt; { ... }</c>, or returns it unchanged for the default graph. Use for SELECT patterns; prefer <c>FROM</c> only for read-only default datasets.</summary>
    /// <param name="graph">The graph, or <see langword="null"/> for the default graph.</param>
    /// <param name="body">The pattern text.</param>
    /// <returns>The pattern text, wrapped when a graph is given.</returns>
    public static string InGraph(Uri? graph, string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return graph is null ? body : "GRAPH " + SparqlTerms.Iri(graph.AbsoluteUri) + " { " + body + " }";
    }

    private static string With(Uri? graph) =>
        graph is null ? string.Empty : "WITH " + SparqlTerms.Iri(graph.AbsoluteUri) + " ";

    private static string Patterns(IEnumerable<Triple> triples)
    {
        ArgumentNullException.ThrowIfNull(triples);
        var builder = new StringBuilder();
        foreach (var triple in triples)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(triple);
        }

        return builder.ToString();
    }
}
