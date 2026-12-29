using System.Globalization;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Sparql;
using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Writing;
using Triple = AbRdfSuite.Ariadne.Sparql.Triple;

namespace AbRdfSuite.Ariadne.Transfer;

/// <summary>An RDF syntax that <see cref="RdfTransfer"/> reads and writes.</summary>
public enum RdfFormat
{
    /// <summary>Turtle (<c>.ttl</c>): triples.</summary>
    Turtle,

    /// <summary>N-Quads (<c>.nq</c>): triples with an optional graph name.</summary>
    NQuads,

    /// <summary>JSON-LD (<c>.jsonld</c>): triples, or named graphs.</summary>
    JsonLd,
}

/// <summary>
/// Moves RDF between text and a store: import a Turtle, N-Quads or JSON-LD document into a graph, and export the data of an
/// entity type, or a whole graph, in the same syntaxes. It uses only SPARQL 1.1 through <see cref="IStoreConnector"/>.
/// </summary>
/// <remarks>
/// Blank nodes are scoped to one SPARQL request, so a document that has any is sent as one request; a document without is sent in
/// batches of <see cref="BatchSize"/> triples. Export needs a connector that also implements <see cref="IGraphQueryConnector"/>.
/// </remarks>
public sealed partial class RdfTransfer
{
    private readonly IStoreConnector _connector;

    /// <summary>Initializes a new instance of the <see cref="RdfTransfer"/> class.</summary>
    /// <param name="connector">The store.</param>
    public RdfTransfer(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _connector = connector;
    }

    /// <summary>Gets or sets how many triples go into one update when the document has no blank nodes.</summary>
    public int BatchSize { get; set; } = 500;

    /// <summary>Gets or sets a value indicating whether <see cref="ImportAsync"/> first checks the document against SHACL shapes generated from the entity types in the store and refuses data that does not conform. Off by default.</summary>
    public bool ValidateAgainstSchema { get; set; }

    /// <summary>Guesses the syntax from a file extension.</summary>
    /// <param name="path">A file name or path.</param>
    /// <returns>The format, or <see langword="null"/> when the extension is not one of <c>.ttl</c>, <c>.nq</c>, <c>.jsonld</c> or <c>.json</c>.</returns>
    public static RdfFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".ttl" => RdfFormat.Turtle,
        ".nq" => RdfFormat.NQuads,
        ".jsonld" or ".json" => RdfFormat.JsonLd,
        _ => null,
    };

    /// <summary>Gets the file extension, with its dot, for a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The extension.</returns>
    public static string ExtensionOf(RdfFormat format) => format switch
    {
        RdfFormat.Turtle => ".ttl",
        RdfFormat.NQuads => ".nq",
        RdfFormat.JsonLd => ".jsonld",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    /// <summary>Reads a document and adds its triples to the store.</summary>
    /// <param name="text">The document.</param>
    /// <param name="format">Its syntax.</param>
    /// <param name="graph">The graph that receives every triple. When <see langword="null"/>, triples of an N-Quads or JSON-LD document go to the graph the document names, and the rest to the default graph.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The number of triples read.</returns>
    /// <exception cref="RdfParseException">The document is not valid in that syntax; nothing was sent to the store.</exception>
    /// <exception cref="NotSupportedException">The document holds a term the suite cannot store yet, such as an RDF-star quoted triple (see ADR 0012); nothing was sent to the store.</exception>
    /// <exception cref="Shacl.ShaclValidationException">Validation is on (<see cref="ValidateAgainstSchema"/>) and the document does not conform; nothing was sent to the store.</exception>
    public async Task<int> ImportAsync(string text, RdfFormat format, Uri? graph = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var store = Parse(text, format);
        if (ValidateAgainstSchema)
        {
            var report = await new Shacl.ShaclService(_connector).ValidateAsync(store, cancellationToken).ConfigureAwait(false);
            if (!report.Conforms)
            {
                throw new Shacl.ShaclValidationException(report);
            }
        }

        // Convert every triple before the first update, so a term that cannot be stored fails the import before anything is written.
        var documents = store.Graphs
            .Select(source => (source.Name, Triples: source.Triples.ToList()))
            .Where(g => g.Triples.Count > 0)
            .Select(g => (g.Name, g.Triples, Terms: g.Triples.Select(Term).ToList()))
            .ToList();

        var count = 0;
        foreach (var (name, triples, terms) in documents)
        {
            var target = graph ?? (name is IUriNode graphName ? graphName.Uri : null);
            var hasBlankNodes = triples.Any(t => t.Subject is IBlankNode || t.Object is IBlankNode);
            var size = hasBlankNodes ? triples.Count : Math.Max(1, BatchSize);
            foreach (var batch in terms.Chunk(size))
            {
                await _connector.UpdateAsync(SparqlUpdateBuilder.InsertData(target, batch), cancellationToken).ConfigureAwait(false);
            }

            count += triples.Count;
        }

        return count;
    }

    /// <summary>Writes the data of one entity type: every statement about its entities (attributes, label, type and links they own).</summary>
    /// <param name="entityNamespace">The namespace of the entity type.</param>
    /// <param name="entityName">The entity type name.</param>
    /// <param name="format">The syntax to write.</param>
    /// <param name="graph">The graph to read, or <see langword="null"/> for the default graph and every named graph.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The document; the data is in the default graph of an N-Quads or JSON-LD document, as the store answers a CONSTRUCT with triples.</returns>
    /// <exception cref="NotSupportedException">The connector cannot run CONSTRUCT queries.</exception>
    public async Task<string> ExportEntitiesAsync(string entityNamespace, string entityName, RdfFormat format, Uri? graph = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityName);
        var type = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace ?? string.Empty, entityName));
        var pattern = $"?s {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {type} . ?s ?p ?o .";
        return await ExportAsync(pattern, format, graph, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes every triple of one graph, or of the whole store.</summary>
    /// <param name="format">The syntax to write.</param>
    /// <param name="graph">The graph to read, or <see langword="null"/> for the default graph and every named graph.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The document.</returns>
    /// <exception cref="NotSupportedException">The connector cannot run CONSTRUCT queries.</exception>
    public Task<string> ExportGraphAsync(RdfFormat format, Uri? graph = null, CancellationToken cancellationToken = default) =>
        ExportAsync("?s ?p ?o .", format, graph, cancellationToken);

    /// <summary>
    /// Finds IRIs in a document that the parser will store in another form: dotNetRDF holds IRIs as <see cref="Uri"/>, which adds a slash after
    /// a bare host, escapes non-ASCII letters, decodes escaped unreserved characters and lower-cases the host (#215).
    /// </summary>
    /// <param name="text">The document.</param>
    /// <param name="format">Its syntax.</param>
    /// <param name="limit">The most changes to report.</param>
    /// <returns>Pairs of the IRI as written and as it will be stored. Empty when nothing changes. The scan reads the text, so an IRI written with <c>\u</c> escapes is not seen.</returns>
    public static IReadOnlyList<(string Written, string Stored)> FindChangedIris(string text, RdfFormat format, int limit = 5)
    {
        ArgumentNullException.ThrowIfNull(text);
        var pattern = format == RdfFormat.JsonLd ? JsonLdIri() : AngleIri();
        var changes = new List<(string, string)>();
        foreach (System.Text.RegularExpressions.Match match in pattern.Matches(text))
        {
            var written = match.Groups[1].Value;
            if (Uri.TryCreate(written, UriKind.Absolute, out var uri) && !string.Equals(uri.AbsoluteUri, written, StringComparison.Ordinal)
                && !changes.Any(c => c.Item1 == written))
            {
                changes.Add((written, uri.AbsoluteUri));
                if (changes.Count >= limit)
                {
                    break;
                }
            }
        }

        return changes;
    }

    [System.Text.RegularExpressions.GeneratedRegex("<([^<>\"{}|^`\\\\\\s]+)>", System.Text.RegularExpressions.RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial System.Text.RegularExpressions.Regex AngleIri();

    [System.Text.RegularExpressions.GeneratedRegex("\"@id\"\\s*:\\s*\"([^\"\\\\]+)\"", System.Text.RegularExpressions.RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial System.Text.RegularExpressions.Regex JsonLdIri();

    /// <summary>Reads a document into a store of graphs. Exposed so a client can check a file before it imports it.</summary>
    /// <param name="text">The document.</param>
    /// <param name="format">Its syntax.</param>
    /// <returns>The graphs of the document; the default graph has no name.</returns>
    /// <exception cref="RdfParseException">The document is not valid in that syntax.</exception>
    public static ITripleStore Parse(string text, RdfFormat format)
    {
        ArgumentNullException.ThrowIfNull(text);
        var store = new TripleStore();
        using var reader = new StringReader(text);
        switch (format)
        {
            case RdfFormat.Turtle:
                var graph = new Graph();
                new TurtleParser().Load(graph, reader);
                store.Add(graph);
                break;
            case RdfFormat.NQuads:
                new NQuadsParser().Load(store, reader);
                break;
            case RdfFormat.JsonLd:
                try
                {
                    new JsonLdParser().Load(store, reader);
                }
                catch (Newtonsoft.Json.JsonException ex)
                {
                    // The JSON-LD parser lets the JSON reader's exception through; callers expect RdfParseException for any bad document.
                    throw new RdfParseException("The JSON is not valid: " + ex.Message, ex);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }

        return store;
    }

    private static string NodeTerm(INode node) => node switch
    {
        IUriNode uri => SparqlTerms.Iri(uri.Uri.AbsoluteUri),
        IBlankNode blank => SparqlTerms.BlankNode(new string([.. blank.InternalID.Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_')]) is { Length: > 0 } label ? label : "b"),
        ILiteralNode { Language.Length: > 0 } literal => SparqlTerms.Literal(literal.Value, literal.Language),
        ILiteralNode { DataType: { } type } literal when type.AbsoluteUri != "http://www.w3.org/2001/XMLSchema#string" => SparqlTerms.TypedLiteral(literal.Value, type.AbsoluteUri),
        ILiteralNode literal => SparqlTerms.Literal(literal.Value),
        ITripleNode => throw new NotSupportedException("An RDF-star quoted triple cannot be imported: the suite does not store triple terms yet (ADR 0012)."),
        _ => throw new NotSupportedException($"A {node.NodeType} cannot be imported."),
    };

    private static Triple Term(VDS.RDF.Triple triple) => new(NodeTerm(triple.Subject), NodeTerm(triple.Predicate), NodeTerm(triple.Object));

    private async Task<string> ExportAsync(string pattern, RdfFormat format, Uri? graph, CancellationToken cancellationToken)
    {
        if (_connector is not IGraphQueryConnector graphs)
        {
            throw new NotSupportedException("This connection cannot run CONSTRUCT queries, which export needs.");
        }

        var where = graph is null ? DdlContext.Anywhere(pattern) : SparqlUpdateBuilder.InGraph(graph, pattern);
        var query = $"CONSTRUCT {{ ?s ?p ?o }} WHERE {{ {where} }}";
        var result = await graphs.QueryGraphAsync(query, cancellationToken).ConfigureAwait(false);
        return Write(result, format);
    }

    private static string Write(IGraph graph, RdfFormat format)
    {
        using var text = new System.IO.StringWriter(CultureInfo.InvariantCulture);
        switch (format)
        {
            case RdfFormat.Turtle:
                new CompressingTurtleWriter().Save(graph, text);
                break;
            case RdfFormat.NQuads:
                using (var store = new TripleStore())
                {
                    store.Add(graph);
                    new NQuadsWriter().Save(store, text);
                }

                break;
            case RdfFormat.JsonLd:
                using (var store = new TripleStore())
                {
                    store.Add(graph);
                    new JsonLdWriter().Save(store, text);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }

        return text.ToString();
    }
}
