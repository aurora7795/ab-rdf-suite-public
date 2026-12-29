using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>Shared plumbing for the DDL classes: query helpers, IRI resolution and graph selection.</summary>
internal sealed class DdlContext
{
    public DdlContext(IStoreConnector connector, Func<string, Uri?> graphFor)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(graphFor);
        Connector = connector;
        GraphFor = graphFor;
    }

    public IStoreConnector Connector { get; }

    public Func<string, Uri?> GraphFor { get; }

    /// <summary>Resolves a name against a namespace. A name that is already an absolute IRI is returned unchanged.</summary>
    public static string Resolve(string namespaceIri, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return RdfNames.IsAbsoluteIri(name) ? name : namespaceIri + name;
    }

    /// <summary>Splits a name into namespace and local name, using the given namespace when the name is not an IRI.</summary>
    public static (string Namespace, string LocalName) Split(string namespaceIri, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return RdfNames.IsAbsoluteIri(name) ? RdfNames.SplitIri(name) : (namespaceIri, name);
    }

    public static string Iri(string iri) => SparqlTerms.Iri(iri);

    /// <summary>Wraps a pattern so it matches in the default graph or in any named graph.</summary>
    public static string Anywhere(string pattern, string graphVariable = "g") =>
        "{ " + pattern + " } UNION { GRAPH ?" + graphVariable + " { " + pattern + " } }";

    public async Task<bool> AskAsync(string subject, string predicate, string obj, CancellationToken cancellationToken)
    {
        var pattern = $"{Iri(subject)} {Iri(predicate)} {Iri(obj)} .";
        var result = await Connector.QueryAsync("ASK { " + Anywhere(pattern) + " }", cancellationToken).ConfigureAwait(false);
        return result.AskResult ?? false;
    }

    public async Task<bool> AskPatternAsync(string pattern, CancellationToken cancellationToken)
    {
        var result = await Connector.QueryAsync("ASK { " + Anywhere(pattern) + " }", cancellationToken).ConfigureAwait(false);
        return result.AskResult ?? false;
    }

    /// <summary>Runs a SELECT over a pattern that is matched in any graph and returns the distinct values of one variable.</summary>
    public async Task<IReadOnlyList<string>> SelectColumnAsync(string variable, string pattern, CancellationToken cancellationToken)
    {
        var query = $"SELECT DISTINCT {SparqlTerms.Variable(variable)} WHERE {{ {Anywhere(pattern)} }}";
        var result = await Connector.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        // A SELECT without ORDER BY has no fixed order and stores differ (and one store differs between runs), so sort for a stable result.
        return [.. result.Rows.Select(row => row[variable]).OfType<string>().Order(StringComparer.Ordinal)];
    }

    public Task UpdateAsync(IEnumerable<string> operations, CancellationToken cancellationToken)
    {
        var script = SparqlUpdateBuilder.Script(operations);
        return script.Length == 0 ? Task.CompletedTask : Connector.UpdateAsync(script, cancellationToken);
    }

    public Task UpdateAsync(string operation, CancellationToken cancellationToken) =>
        Connector.UpdateAsync(operation, cancellationToken);

    /// <summary>
    /// Builds an update that replaces one IRI by another wherever it occurs as a subject, predicate or object,
    /// in the default graph and in every named graph.
    /// </summary>
    public static IEnumerable<string> RenameIri(string oldIri, string newIri)
    {
        var from = Iri(oldIri);
        var to = Iri(newIri);
        foreach (var (match, replace) in new[]
        {
            ($"?s ?p {from}", $"?s ?p {to}"),
            ($"{from} ?p ?o", $"{to} ?p ?o"),
            ($"?s {from} ?o", $"?s {to} ?o"),
        })
        {
            yield return $"DELETE {{ {match} . }} INSERT {{ {replace} . }} WHERE {{ {match} . }}";
            yield return $"DELETE {{ GRAPH ?g {{ {match} . }} }} INSERT {{ GRAPH ?g {{ {replace} . }} }} WHERE {{ GRAPH ?g {{ {match} . }} }}";
        }
    }

    /// <summary>Builds updates that delete every triple matching a pattern, in the default graph and every named graph.</summary>
    public static IEnumerable<string> DeleteAnywhere(string deletePattern, string wherePattern)
    {
        yield return $"DELETE {{ {deletePattern} }} WHERE {{ {wherePattern} }}";
        yield return $"DELETE {{ GRAPH ?g {{ {deletePattern} }} }} WHERE {{ GRAPH ?g {{ {wherePattern} }} }}";
    }
}
