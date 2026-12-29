using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Transfer;
using VDS.RDF;
using VDS.RDF.Shacl;
using VDS.RDF.Writing;

namespace AbRdfSuite.Ariadne.Shacl;

/// <summary>One thing wrong with the data, in words a person can act on.</summary>
/// <param name="Focus">The entity (or other node) the problem is about.</param>
/// <param name="Path">The attribute concerned, or <see langword="null"/>.</param>
/// <param name="Message">What is wrong.</param>
public sealed record ShaclProblem(string Focus, string? Path, string Message);

/// <summary>The answer of a validation.</summary>
/// <param name="Problems">The problems found; empty when the data conforms.</param>
public sealed record ShaclReport(IReadOnlyList<ShaclProblem> Problems)
{
    /// <summary>Gets a value indicating whether the data conforms to the shapes.</summary>
    public bool Conforms => Problems.Count == 0;

    /// <summary>Gets the problems as one text, one per line.</summary>
    public string Text => string.Join(Environment.NewLine, Problems.Select(p => p.Message));
}

/// <summary>The data does not conform to the shapes generated from the schema.</summary>
/// <param name="report">What is wrong.</param>
public sealed class ShaclValidationException(ShaclReport report)
    : Exception("The data does not conform to the entity types: " + Environment.NewLine + report.Text)
{
    /// <summary>Gets what is wrong.</summary>
    public ShaclReport Report { get; } = report;
}

/// <summary>
/// Generates SHACL shapes from the entity types and attribute types stored as the schema, and checks data against them. An entity type
/// becomes a node shape that targets its class; each attribute becomes a property shape with the attribute's XSD datatype.
/// </summary>
public sealed class ShaclService
{
    private const string Sh = "http://www.w3.org/ns/shacl#";
    private static readonly HashSet<string> XsdTypes = new(StringComparer.Ordinal)
    {
        "string", "integer", "decimal", "float", "double", "boolean", "dateTime", "date", "int", "long", "short", "byte", "time", "anyURI",
    };

    private readonly DescribeService _describe;

    /// <summary>Initializes a new instance of the <see cref="ShaclService"/> class.</summary>
    /// <param name="connector">The store that holds the schema.</param>
    public ShaclService(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _describe = new DescribeService(connector);
    }

    /// <summary>Builds the shapes from the schema in the store.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A graph of SHACL shapes, one node shape per entity type.</returns>
    public async Task<IGraph> GenerateShapesAsync(CancellationToken cancellationToken = default)
    {
        var types = new List<AriadneEntityType>();
        foreach (var uri in await _describe.ListEntityTypesAsync(cancellationToken).ConfigureAwait(false))
        {
            types.Add(await _describe.GetEntityTypeAsync(uri.UriNamespace, uri.UriIdentifier, cancellationToken).ConfigureAwait(false));
        }

        return Generate(types);
    }

    /// <summary>Builds the shapes for entity types that are already described.</summary>
    /// <param name="types">The entity types, each with its attribute types.</param>
    /// <returns>A graph of SHACL shapes.</returns>
    public static IGraph Generate(IEnumerable<AriadneEntityType> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var graph = new Graph();
        graph.NamespaceMap.AddNamespace("sh", new Uri(Sh));
        graph.NamespaceMap.AddNamespace("xsd", new Uri(SchemaVocabulary.XsdNamespace));
        var rdfType = graph.CreateUriNode(new Uri(SchemaVocabulary.RdfType));
        foreach (var type in types)
        {
            var classIri = type.EntityNamespace + type.EntityName;
            var shape = graph.CreateUriNode(new Uri(classIri + "Shape", UriKind.Absolute));
            graph.Assert(shape, rdfType, graph.CreateUriNode(new Uri(Sh + "NodeShape")));
            graph.Assert(shape, graph.CreateUriNode(new Uri(Sh + "targetClass")), graph.CreateUriNode(new Uri(classIri)));
            foreach (var attribute in type.EntAttributes)
            {
                var property = graph.CreateBlankNode();
                graph.Assert(shape, graph.CreateUriNode(new Uri(Sh + "property")), property);
                graph.Assert(property, graph.CreateUriNode(new Uri(Sh + "path")), graph.CreateUriNode(new Uri(attribute.AttributeNamespace + attribute.AttributeName)));
                if (XsdTypes.Contains(attribute.DataType))
                {
                    graph.Assert(property, graph.CreateUriNode(new Uri(Sh + "datatype")), graph.CreateUriNode(new Uri(SchemaVocabulary.XsdNamespace + attribute.DataType)));
                }

                graph.Assert(property, graph.CreateUriNode(new Uri(Sh + "name")), graph.CreateLiteralNode(attribute.AttributeName));
            }
        }

        return graph;
    }

    /// <summary>Writes shapes as Turtle.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <returns>The Turtle document.</returns>
    public static string ToTurtle(IGraph shapes)
    {
        using var writer = new System.IO.StringWriter();
        new CompressingTurtleWriter().Save(shapes, writer);
        return writer.ToString();
    }

    /// <summary>Checks a graph against shapes.</summary>
    /// <param name="data">The data.</param>
    /// <param name="shapes">The shapes, for example from <see cref="GenerateShapesAsync"/>.</param>
    /// <returns>The problems, in readable form.</returns>
    public static ShaclReport Validate(IGraph data, IGraph shapes)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(shapes);
        var report = new ShapesGraph(shapes).Validate(data);
        if (report.Conforms)
        {
            return new ShaclReport([]);
        }

        var problems = report.Results.Select(result =>
        {
            var focus = Label(result.FocusNode);
            var path = result.ResultPath is { } p ? Label(p) : null;
            var text = result.Message is { } m && m.ToString().Length > 0 ? m.ToString() : "does not match the shape";
            var value = result.ResultValue is { } v ? " (value " + Label(v) + ")" : string.Empty;
            return new ShaclProblem(focus, path, focus + (path is null ? string.Empty : ", attribute " + path) + ": " + text + value);
        }).ToList();
        return new ShaclReport(problems);
    }

    /// <summary>Checks an RDF document against the shapes of the schema in the store, before it is imported.</summary>
    /// <param name="text">The document.</param>
    /// <param name="format">Its syntax.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The problems; empty when the document conforms.</returns>
    public async Task<ShaclReport> ValidateDocumentAsync(string text, RdfFormat format, CancellationToken cancellationToken = default)
    {
        return await ValidateAsync(RdfTransfer.Parse(text, format), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks already parsed graphs against the shapes of the schema in the store.</summary>
    /// <param name="store">The graphs of a document.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The problems; empty when the data conforms.</returns>
    public async Task<ShaclReport> ValidateAsync(ITripleStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        var shapes = await GenerateShapesAsync(cancellationToken).ConfigureAwait(false);
        var data = new Graph();
        foreach (var graph in store.Graphs)
        {
            data.Merge(graph);
        }

        return Validate(data, shapes);
    }

    private static string Label(INode node) => node switch
    {
        IUriNode uri => uri.Uri.AbsoluteUri,
        ILiteralNode literal => literal.Value,
        IBlankNode blank => "_:" + blank.InternalID,
        _ => node.ToString() ?? string.Empty,
    };
}
