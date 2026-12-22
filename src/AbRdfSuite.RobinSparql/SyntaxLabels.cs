using Avalonia.Data.Converters;

namespace AbRdfSuite.RobinSparql;

/// <summary>Readable names for the syntax list; the list itself keeps the highlighting definition names.</summary>
public static class SyntaxLabels
{
    /// <summary>Gets the converter that turns a definition name into its readable name.</summary>
    public static FuncValueConverter<string?, string?> Label { get; } = new(name => name switch
    {
        "SparqlQuery11" => "SPARQL 1.1 query",
        "SparqlQuery10" => "SPARQL 1.0 query",
        "SparqlUpdate11" => "SPARQL 1.1 update",
        "NTriples" => "N-Triples",
        "NQuads" => "N-Quads",
        "RdfXml" => "RDF/XML",
        "RdfJson" => "RDF/JSON",
        _ => name,
    });
}
