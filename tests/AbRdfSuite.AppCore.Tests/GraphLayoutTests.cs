using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.NetworkSearch;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class GraphLayoutTests
{
    private static NetworkResultEntity E(string name) => new("http://example.org/" + name, name);

    private static NetworkResultLink L(string from, string to, string kind) =>
        new("http://example.org/" + from, "http://example.org/" + to, kind);

    [Fact]
    public void Overlapping_results_are_merged_and_no_two_boxes_overlap()
    {
        var results = new[]
        {
            new NetworkSearchResult([E("ada"), E("babbage"), E("analytical")], [L("ada", "babbage", "knows"), L("babbage", "analytical", "built")]),
            new NetworkSearchResult([E("ada"), E("lovelace"), E("analytical")], [L("ada", "lovelace", "isA"), L("ada", "analytical", "describes")]),
        };

        var drawing = GraphLayout.Layout(results);

        Assert.Equal(4, drawing.Nodes.Count);
        Assert.Equal(4, drawing.Edges.Count);
        Assert.True(drawing.Width > 0 && drawing.Height > 0);
        foreach (var node in drawing.Nodes)
        {
            Assert.InRange(node.X, 0, drawing.Width);
            Assert.InRange(node.Y, 0, drawing.Height);
        }

        foreach (var (a, b) in drawing.Nodes.SelectMany((a, i) => drawing.Nodes.Skip(i + 1), (a, b) => (a, b)))
        {
            var overlapX = Math.Abs(a.X - b.X) < (a.Width + b.Width) / 2;
            var overlapY = Math.Abs(a.Y - b.Y) < (a.Height + b.Height) / 2;
            Assert.False(overlapX && overlapY, $"{a.Label} overlaps {b.Label}");
        }

        Assert.All(drawing.Edges, e => Assert.True(e.Points.Count >= 2));
    }

    [Fact]
    public void A_directed_chain_is_laid_out_in_layers_top_to_bottom()
    {
        var drawing = GraphLayout.Layout([new NetworkSearchResult([E("a"), E("b"), E("c")], [L("a", "b", "x"), L("b", "c", "x")])]);
        var y = drawing.Nodes.ToDictionary(n => n.Label, n => n.Y);
        Assert.True(y["a"] < y["b"] && y["b"] < y["c"]);
    }

    [Fact]
    public void No_results_give_an_empty_drawing_and_unknown_link_ends_are_ignored()
    {
        Assert.Empty(GraphLayout.Layout([]).Nodes);
        var drawing = GraphLayout.Layout([new NetworkSearchResult([E("a")], [L("a", "ghost", "x")])]);
        Assert.Single(drawing.Nodes);
        Assert.Empty(drawing.Edges);
    }
}
