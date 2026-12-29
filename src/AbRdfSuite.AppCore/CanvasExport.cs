using System.Globalization;
using System.Security;
using System.Text;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.AppCore;

/// <summary>One statement read from the store for an export.</summary>
/// <param name="Subject">The subject IRI.</param>
/// <param name="Predicate">The predicate IRI.</param>
/// <param name="Value">The object: an IRI or the text of a literal.</param>
/// <param name="IsIri">Whether the object is an IRI.</param>
/// <param name="Datatype">The datatype IRI of a literal, or empty.</param>
/// <param name="Language">The language tag of a literal, or empty.</param>
public sealed record ExportedTriple(string Subject, string Predicate, string Value, bool IsIri, string Datatype, string Language);

/// <summary>Writes what is on the canvas to files other programs can open: an SVG picture, N-Triples and CSV.</summary>
public static class CanvasExport
{
    private const double BoxHeight = 46;

    /// <summary>Draws the canvas as an SVG document.</summary>
    /// <param name="nodes">The entities, with their positions.</param>
    /// <param name="edges">The links between them.</param>
    /// <returns>The SVG text, on a white page with the light-theme type colours.</returns>
    public static string ToSvg(IReadOnlyList<CanvasNode> nodes, IReadOnlyList<CanvasEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        static double WidthOf(CanvasNode node) => Math.Max(96, (node.Label.Length * 7.5) + 30);
        static string N(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

        var width = nodes.Count == 0 ? 200 : nodes.Max(n => n.X + (WidthOf(n) / 2)) + 40;
        var height = nodes.Count == 0 ? 100 : nodes.Max(n => n.Y + (BoxHeight / 2)) + 40;
        var byId = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(width)}\" height=\"{N(height)}\" viewBox=\"0 0 {N(width)} {N(height)}\" font-family=\"sans-serif\" font-size=\"13\">\n");
        svg.Append("<rect width=\"100%\" height=\"100%\" fill=\"white\"/>\n");
        var offsets = EdgeGeometry.Offsets(edges);
        for (var i = 0; i < edges.Count; i++)
        {
            var edge = edges[i];
            if (byId.TryGetValue(edge.FromId, out var from) && byId.TryGetValue(edge.ToId, out var to))
            {
                var s = EdgeGeometry.Segment(from, to, offsets[i]);
                svg.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(s.X1)}\" y1=\"{N(s.Y1)}\" x2=\"{N(s.X2)}\" y2=\"{N(s.Y2)}\" stroke=\"gray\" stroke-width=\"1.5\"/>\n");
                svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{N((s.X1 + s.X2) / 2)}\" y=\"{N((s.Y1 + s.Y2) / 2)}\" text-anchor=\"middle\" fill=\"dimgray\" font-size=\"11\">{SecurityElement.Escape(edge.LinkName)}</text>\n");
            }
        }

        foreach (var node in nodes)
        {
            var w = WidthOf(node);
            var colour = EntityPalette.ColourFor(node.TypeName, dark: false);
            svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{N(node.X - (w / 2))}\" y=\"{N(node.Y - (BoxHeight / 2))}\" width=\"{N(w)}\" height=\"{N(BoxHeight)}\" rx=\"6\" fill=\"{colour}\" fill-opacity=\"{EntityPalette.FillOpacity(false).ToString("0.##", CultureInfo.InvariantCulture)}\" stroke=\"{colour}\"/>\n");
            svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(node.X)}\" y=\"{N(node.Y - 3)}\" text-anchor=\"middle\">{SecurityElement.Escape(node.Label)}</text>\n");
            svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(node.X)}\" y=\"{N(node.Y + 12)}\" text-anchor=\"middle\" fill=\"gray\" font-size=\"10\">{SecurityElement.Escape(node.TypeName)}</text>\n");
        }

        return svg.Append("</svg>\n").ToString();
    }

    /// <summary>Reads every statement whose subject is one of the entities, so links held as statements come with them.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="nodes">The entities.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The statements, sorted and without duplicates.</returns>
    public static async Task<IReadOnlyList<ExportedTriple>> ReadTriplesAsync(IStoreConnector connector, IReadOnlyList<CanvasNode> nodes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(nodes);
        var triples = new HashSet<ExportedTriple>();
        foreach (var batch in nodes.Select(n => n.Id).Chunk(50))
        {
            var values = string.Join(' ', batch.Select(SparqlTerms.Iri));
            var pattern = $"VALUES ?s {{ {values} }} ?s ?p ?o .";
            var query = "SELECT DISTINCT ?s ?p ?o (isIRI(?o) AS ?iri) (datatype(?o) AS ?dt) (lang(?o) AS ?lang) WHERE { " + "{ " + pattern + " } UNION { GRAPH ?g { " + pattern + " } }" + " }";
            var result = await connector.QueryAsync(query, cancellationToken).ConfigureAwait(false);
            foreach (var row in result.Rows)
            {
                triples.Add(new ExportedTriple(
                    row["s"] ?? string.Empty,
                    row["p"] ?? string.Empty,
                    row["o"] ?? string.Empty,
                    string.Equals(row.GetValueOrDefault("iri"), "true", StringComparison.OrdinalIgnoreCase),
                    row.GetValueOrDefault("dt") ?? string.Empty,
                    row.GetValueOrDefault("lang") ?? string.Empty));
            }
        }

        return [.. triples.OrderBy(t => t.Subject, StringComparer.Ordinal).ThenBy(t => t.Predicate, StringComparer.Ordinal).ThenBy(t => t.Value, StringComparer.Ordinal)];
    }

    /// <summary>Writes statements as N-Triples.</summary>
    /// <param name="triples">The statements.</param>
    /// <returns>The N-Triples text, UTF-8, one statement per line.</returns>
    public static string ToNTriples(IEnumerable<ExportedTriple> triples)
    {
        ArgumentNullException.ThrowIfNull(triples);
        var text = new StringBuilder();
        foreach (var t in triples)
        {
            text.Append('<').Append(t.Subject).Append("> <").Append(t.Predicate).Append("> ");
            if (t.IsIri)
            {
                text.Append('<').Append(t.Value).Append('>');
            }
            else
            {
                text.Append('"');
                foreach (var c in t.Value)
                {
                    text.Append(c switch { '\\' => "\\\\", '"' => "\\\"", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", _ => c.ToString() });
                }

                text.Append('"');
                if (t.Language.Length > 0)
                {
                    text.Append('@').Append(t.Language);
                }
                else if (t.Datatype.Length > 0 && t.Datatype != "http://www.w3.org/2001/XMLSchema#string")
                {
                    text.Append("^^<").Append(t.Datatype).Append('>');
                }
            }

            text.Append(" .\n");
        }

        return text.ToString();
    }

    /// <summary>Writes statements as CSV with the columns subject, predicate, object, kind (iri or literal), datatype and language.</summary>
    /// <param name="triples">The statements.</param>
    /// <returns>The CSV text with a header row.</returns>
    public static string ToCsv(IEnumerable<ExportedTriple> triples)
    {
        ArgumentNullException.ThrowIfNull(triples);
        static string Q(string value) => value.IndexOfAny(['"', ',', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
        var text = new StringBuilder("subject,predicate,object,kind,datatype,language\r\n");
        foreach (var t in triples)
        {
            text.Append(Q(t.Subject)).Append(',').Append(Q(t.Predicate)).Append(',').Append(Q(t.Value)).Append(',')
                .Append(t.IsIri ? "iri" : "literal").Append(',').Append(Q(t.Datatype)).Append(',').Append(Q(t.Language)).Append("\r\n");
        }

        return text.ToString();
    }
}
