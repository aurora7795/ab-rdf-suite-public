using System.Net;
using System.Text;
using VDS.RDF;
using VDS.RDF.Writing;

namespace AbRdfSuite.AppCore;

/// <summary>One way to show or save a result.</summary>
/// <param name="Name">The name on the tab, for example <c>Turtle</c>.</param>
/// <param name="Extension">The file extension without a dot, for export.</param>
/// <param name="Highlighting">The editor highlighting to use, or <see langword="null"/> for none; <see langword="null"/> for the grid, which is not text.</param>
/// <param name="IsGrid">Whether the view is the data grid and not text.</param>
public sealed record ResultView(string Name, string Extension, string? Highlighting, bool IsGrid = false)
{
    /// <summary>Gets the data grid view.</summary>
    public static ResultView Grid { get; } = new("Grid", "csv", null, IsGrid: true);

    /// <summary>Gets the plain text view: tab-separated rows for a table, the answer for an ASK.</summary>
    public static ResultView Text { get; } = new("Text", "tsv", null);

    /// <summary>Gets the comma-separated view of a table or graph.</summary>
    public static ResultView Csv { get; } = new("CSV", "csv", null);

    /// <summary>Gets the HTML table view.</summary>
    public static ResultView Html { get; } = new("HTML", "html", null);

    /// <summary>Gets the Turtle view of a graph.</summary>
    public static ResultView Turtle { get; } = new("Turtle", "ttl", "Turtle");

    /// <summary>Gets the RDF/XML view of a graph.</summary>
    public static ResultView RdfXml { get; } = new("RDF/XML", "rdf", "RdfXml");

    /// <summary>Gets the RDF/JSON view of a graph.</summary>
    public static ResultView RdfJson { get; } = new("RDF/JSON", "json", "RdfJson");

    /// <summary>Gets the N-Triples view of a graph.</summary>
    public static ResultView NTriples { get; } = new("N-Triples", "nt", "NTriples");

    /// <summary>Gets the SPARQL Results XML view of a SELECT or ASK result.</summary>
    public static ResultView SparqlXml { get; } = new("SPARQL XML", "srx", "RdfXml");

    /// <summary>Gets the SPARQL Results JSON view of a SELECT or ASK result.</summary>
    public static ResultView SparqlJson { get; } = new("SPARQL JSON", "srj", "RdfJson");

    /// <summary>Gets the views that fit a result, in tab order; the first is the one to show first.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The views; empty for an update or an error.</returns>
    public static IReadOnlyList<ResultView> For(WorkbenchResult? result) => result?.Kind switch
    {
        WorkbenchResultKind.Table when result.ResultSet is not null => [Grid, Text, Csv, Html, SparqlXml, SparqlJson],
        WorkbenchResultKind.Table => [Grid, Text, Csv, Html],
        WorkbenchResultKind.Graph => [Grid, Turtle, RdfXml, RdfJson, NTriples, Html],
        WorkbenchResultKind.Boolean when result.ResultSet is not null => [Text, SparqlXml, SparqlJson],
        WorkbenchResultKind.Boolean => [Text],
        _ => [],
    };

    /// <summary>Writes a result in this view.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The text; empty when the view does not fit the result.</returns>
    public string Render(WorkbenchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!For(result).Contains(this))
        {
            return string.Empty;
        }

        if (this == SparqlXml || this == SparqlJson)
        {
            return WriteResultSet(result.ResultSet!, this);
        }

        if (result.Kind == WorkbenchResultKind.Boolean)
        {
            return result.Message;
        }

        if (this == Text)
        {
            return ResultExport.ToTsv(result);
        }

        if (this == Csv || this == Grid)
        {
            return ResultExport.ToCsv(result);
        }

        if (this == Html)
        {
            return ToHtml(result);
        }

        return WriteGraph(result.Graph!, this);
    }

    private static string WriteResultSet(VDS.RDF.Query.SparqlResultSet set, ResultView view)
    {
        ISparqlResultsWriter writer = view == SparqlXml ? new SparqlXmlWriter() : new SparqlJsonWriter();
        using var text = new System.IO.StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        writer.Save(set, text);
        return text.ToString();
    }

    private static string WriteGraph(IGraph graph, ResultView view)
    {
        IRdfWriter writer = view == Turtle ? new CompressingTurtleWriter()
            : view == RdfXml ? new RdfXmlWriter()
            : view == RdfJson ? new RdfJsonWriter()
            : new NTriplesWriter();
        using var text = new System.IO.StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        writer.Save(graph, text);
        return text.ToString();
    }

    private static string ToHtml(WorkbenchResult result)
    {
        var html = new StringBuilder("<table border=\"1\">\n<tr>");
        foreach (var column in result.Columns)
        {
            html.Append("<th>").Append(WebUtility.HtmlEncode(column)).Append("</th>");
        }

        html.Append("</tr>\n");
        foreach (var row in result.Rows)
        {
            html.Append("<tr>");
            foreach (var cell in row)
            {
                html.Append("<td>").Append(WebUtility.HtmlEncode(cell)).Append("</td>");
            }

            html.Append("</tr>\n");
        }

        return html.Append("</table>\n").ToString();
    }
}
