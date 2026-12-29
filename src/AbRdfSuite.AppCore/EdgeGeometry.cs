namespace AbRdfSuite.AppCore;

/// <summary>Where an arrow runs on the canvas: from the edge of one box to the edge of another.</summary>
/// <param name="X1">The start, horizontally.</param>
/// <param name="Y1">The start, vertically.</param>
/// <param name="X2">The end, horizontally.</param>
/// <param name="Y2">The end, vertically.</param>
public readonly record struct EdgeSegment(double X1, double Y1, double X2, double Y2);

/// <summary>
/// Works out where the arrows between canvas boxes run, spreading apart the links that join the same two entities so
/// that each can be read and selected. It holds no UI types.
/// </summary>
public static class EdgeGeometry
{
    /// <summary>The height of an entity box.</summary>
    public const double BoxHeight = 46;

    /// <summary>The gap between two parallel arrows.</summary>
    public const double Spacing = 18;

    /// <summary>Gets the width of the box drawn for an entity.</summary>
    /// <param name="node">The entity.</param>
    /// <returns>The width in pixels.</returns>
    public static double WidthOf(CanvasNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Math.Max(96, (node.Label.Length * 7.5) + 30);
    }

    /// <summary>
    /// Gives each link a sideways offset. Links between the same two entities, in either direction, get different
    /// offsets centred on zero; a link alone on its pair gets zero.
    /// </summary>
    /// <param name="edges">The links on the canvas.</param>
    /// <returns>One offset for each link, in the order given, in pixels. It is measured to the left of the way from the entity with the smaller identifier to the other.</returns>
    public static IReadOnlyList<double> Offsets(IReadOnlyList<CanvasEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        var result = new double[edges.Count];
        var groups = new Dictionary<(string, string), List<int>>();
        for (var i = 0; i < edges.Count; i++)
        {
            var key = string.CompareOrdinal(edges[i].FromId, edges[i].ToId) <= 0 ? (edges[i].FromId, edges[i].ToId) : (edges[i].ToId, edges[i].FromId);
            if (!groups.TryGetValue(key, out var list))
            {
                groups[key] = list = [];
            }

            list.Add(i);
        }

        foreach (var members in groups.Values)
        {
            for (var k = 0; k < members.Count; k++)
            {
                result[members[k]] = (k - ((members.Count - 1) / 2.0)) * Spacing;
            }
        }

        return result;
    }

    /// <summary>Finds where the arrow for one link runs.</summary>
    /// <param name="from">The entity the link starts at.</param>
    /// <param name="to">The entity it ends at.</param>
    /// <param name="offset">The sideways offset from <see cref="Offsets"/>.</param>
    /// <returns>The start and end of the arrow, on the edges of the two boxes.</returns>
    public static EdgeSegment Segment(CanvasNode from, CanvasNode to, double offset)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        // Shift both centres along the normal of the line from the smaller identifier to the other, so an arrow back
        // the other way lands on the opposite side.
        var forward = string.CompareOrdinal(from.Id, to.Id) <= 0;
        var (a, b) = forward ? (from, to) : (to, from);
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        var (nx, ny) = length == 0 ? (0.0, 0.0) : (-dy / length, dx / length);
        var (ax, ay, bx, by) = (a.X + (nx * offset), a.Y + (ny * offset), b.X + (nx * offset), b.Y + (ny * offset));
        var (fx, fy, tx, ty) = forward ? (ax, ay, bx, by) : (bx, by, ax, ay);
        var start = Exit(from, fx, fy, tx - fx, ty - fy);
        var end = Exit(to, tx, ty, fx - tx, fy - ty);
        return new EdgeSegment(start.X, start.Y, end.X, end.Y);
    }

    // Where the line leaving (ox, oy) in the direction (dx, dy) crosses the edge of the entity's own box.
    private static (double X, double Y) Exit(CanvasNode node, double ox, double oy, double dx, double dy)
    {
        if (dx == 0 && dy == 0)
        {
            return (ox, oy);
        }

        var halfWidth = WidthOf(node) / 2;
        var halfHeight = BoxHeight / 2;
        var tx = dx == 0 ? double.MaxValue : (((dx > 0 ? halfWidth : -halfWidth) + node.X) - ox) / dx;
        var ty = dy == 0 ? double.MaxValue : (((dy > 0 ? halfHeight : -halfHeight) + node.Y) - oy) / dy;
        var t = Math.Max(0, Math.Min(tx, ty));
        return (ox + (dx * t), oy + (dy * t));
    }
}
