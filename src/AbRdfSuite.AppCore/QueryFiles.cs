namespace AbRdfSuite.AppCore;

/// <summary>Opening and saving statements as files: which syntax a file name means, and which extension a syntax gets.</summary>
public static class QueryFiles
{
    private static readonly (string Syntax, string Extension)[] Map =
    [
        ("SparqlQuery11", ".rq"),
        ("SparqlUpdate11", ".ru"),
        ("Turtle", ".ttl"),
        ("Notation3", ".n3"),
        ("NTriples", ".nt"),
        ("NQuads", ".nq"),
        ("TriG", ".trig"),
        ("RdfXml", ".rdf"),
        ("RdfJson", ".json"),
    ];

    /// <summary>Gets the patterns an Open dialog offers.</summary>
    public static IReadOnlyList<string> OpenPatterns { get; } = ["*.rq", "*.sparql", "*.ru", "*.ttl", "*.n3", "*.nt", "*.nq", "*.trig", "*.rdf", "*.json", "*.txt"];

    /// <summary>Gets the syntax to highlight a file with, from its extension.</summary>
    /// <param name="path">A file name or path.</param>
    /// <returns>The highlighting name, or <see langword="null"/> when the extension says nothing (keep the current syntax).</returns>
    public static string? SyntaxOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".rq" or ".sparql" => "SparqlQuery11",
        ".ru" or ".sparqlu" => "SparqlUpdate11",
        ".xml" => "RdfXml",
        { } ext => Map.FirstOrDefault(m => m.Extension == ext).Syntax,
    };

    /// <summary>Gets the extension, with its dot, to suggest when saving text in a syntax.</summary>
    /// <param name="syntax">The highlighting name.</param>
    /// <returns>The extension; <c>.txt</c> for an unknown syntax.</returns>
    public static string ExtensionOf(string syntax) => Map.FirstOrDefault(m => m.Syntax == syntax).Extension ?? ".txt";
}
