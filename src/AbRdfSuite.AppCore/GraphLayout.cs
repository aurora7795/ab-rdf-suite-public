using AbRdfSuite.Ariadne.NetworkSearch;
using Microsoft.Msagl.Core.Geometry.Curves;
using Microsoft.Msagl.Core.Layout;
using Microsoft.Msagl.Layout.Layered;
using MsaglPoint = Microsoft.Msagl.Core.Geometry.Point;

namespace AbRdfSuite.AppCore;

/// <summary>A node of a laid-out graph. Coordinates are in device-independent units, y increasing downwards.</summary>
/// <param name="Id">The entity IRI.</param>
/// <param name="Label">The text to draw.</param>
/// <param name="X">The centre x.</param>
/// <param name="Y">The centre y.</param>
/// <param name="Width">The box width.</param>
/// <param name="Height">The box height.</param>
public sealed record GraphNode(string Id, string Label, double X, double Y, double Width, double Height);

/// <summary>An edge of a laid-out graph, as a polyline from the source node to the target node.</summary>
/// <param name="FromId">The source node.</param>
/// <param name="ToId">The target node.</param>
/// <param name="Label">The link type.</param>
/// <param name="Points">The route, at least two points.</param>
public sealed record GraphEdge(string FromId, string ToId, string Label, IReadOnlyList<(double X, double Y)> Points);

/// <summary>A laid-out graph, ready for any UI to draw.</summary>
/// <param name="Nodes">The nodes.</param>
/// <param name="Edges">The edges.</param>
/// <param name="Width">The drawing width.</param>
/// <param name="Height">The drawing height.</param>
public sealed record GraphDrawing(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, double Width, double Height);

/// <summary>
/// Lays out network search results with Microsoft Automatic Graph Layout (MIT). The library has no UI dependency, so the
/// layout is computed in the shared layer and each client only draws the boxes and lines.
/// </summary>
public static class GraphLayout
{
    /// <summary>How big the boxes are drawn and how far apart to put them.</summary>
    /// <param name="NodeHeight">The height of every box.</param>
    /// <param name="CharacterWidth">The width one character of a label needs.</param>
    /// <param name="NodePadding">Space added to a label's width.</param>
    /// <param name="MinimumWidth">The narrowest a box may be.</param>
    /// <param name="NodeSeparation">The gap between boxes on a row.</param>
    /// <param name="LayerSeparation">The gap between rows.</param>
    public sealed record Options(double NodeHeight, double CharacterWidth, double NodePadding, double MinimumWidth, double NodeSeparation, double LayerSeparation)
    {
        /// <summary>Gets the small boxes of the graph view.</summary>
        public static Options Graph { get; } = new(30, 7, 20, 0, 20, 30);

        /// <summary>Gets the larger boxes of the canvas, which match how the canvas draws them (see its box width rule).</summary>
        public static Options Canvas { get; } = new(46, 7.5, 30, 96, 30, 48);
    }

    /// <summary>Merges the entities and links of several results into one graph and lays it out.</summary>
    /// <param name="results">Results of a network search.</param>
    /// <returns>The drawing; empty when there are no entities.</returns>
    public static GraphDrawing Layout(IEnumerable<NetworkSearchResult> results) => Layout(results, Options.Graph);

    /// <summary>Merges the entities and links of several results into one graph and lays it out with the given box sizes.</summary>
    /// <param name="results">Results of a network search.</param>
    /// <param name="options">The box sizes and gaps.</param>
    /// <returns>The drawing; empty when there are no entities.</returns>
    public static GraphDrawing Layout(IEnumerable<NetworkSearchResult> results, Options options)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(options);
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var links = new HashSet<NetworkResultLink>();
        foreach (var result in results)
        {
            foreach (var entity in result.Entities)
            {
                labels[entity.Iri] = entity.Label;
            }

            foreach (var link in result.Links)
            {
                links.Add(link);
            }
        }

        if (labels.Count == 0)
        {
            return new GraphDrawing([], [], 0, 0);
        }

        var graph = new GeometryGraph();
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var (iri, label) in labels.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var width = Math.Max(options.MinimumWidth, (label.Length * options.CharacterWidth) + options.NodePadding);
            var node = new Node(CurveFactory.CreateRectangle(width, options.NodeHeight, new MsaglPoint()), iri);
            nodes[iri] = node;
            graph.Nodes.Add(node);
        }

        var edges = new List<(Edge Edge, NetworkResultLink Link)>();
        foreach (var link in links.OrderBy(l => l.FromIri + l.Description + l.ToIri, StringComparer.Ordinal))
        {
            if (nodes.TryGetValue(link.FromIri, out var from) && nodes.TryGetValue(link.ToIri, out var to))
            {
                var edge = new Edge(from, to);
                graph.Edges.Add(edge);
                edges.Add((edge, link));
            }
        }

        var settings = new SugiyamaLayoutSettings { NodeSeparation = options.NodeSeparation, LayerSeparation = options.LayerSeparation };
        var layout = new LayeredLayout(graph, settings);
        layout.Run();
        graph.UpdateBoundingBox();

        var box = graph.BoundingBox;
        double X(double x) => x - box.Left;
        double Y(double y) => box.Top - y;

        var drawnNodes = nodes.Select(p => new GraphNode(
            p.Key, labels[p.Key], X(p.Value.Center.X), Y(p.Value.Center.Y), p.Value.Width, p.Value.Height)).ToList();
        var drawnEdges = edges.Select(pair =>
        {
            var points = new List<(double, double)>();
            var curve = pair.Edge.Curve;
            if (curve is not null)
            {
                const int Samples = 12;
                for (var i = 0; i <= Samples; i++)
                {
                    var p = curve[curve.ParStart + ((curve.ParEnd - curve.ParStart) * i / Samples)];
                    points.Add((X(p.X), Y(p.Y)));
                }
            }
            else
            {
                points.Add((X(pair.Edge.Source.Center.X), Y(pair.Edge.Source.Center.Y)));
                points.Add((X(pair.Edge.Target.Center.X), Y(pair.Edge.Target.Center.Y)));
            }

            return new GraphEdge(pair.Link.FromIri, pair.Link.ToIri, pair.Link.Description, points);
        }).ToList();

        return new GraphDrawing(drawnNodes, drawnEdges, box.Width, box.Height);
    }
}
