using AbRdfSuite.AppCore;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EdgeGeometryTests
{
    private static CanvasNode Node(string uid, double x, double y) => new("http://example.org/", uid, "Person") { Label = uid, X = x, Y = y };

    private static CanvasEdge Edge(string from, string to, string name) =>
        new("http://example.org/" + from, "http://example.org/" + to, "http://example.org/", name);

    [Fact]
    public void A_single_link_is_not_moved()
    {
        Assert.Equal([0.0], EdgeGeometry.Offsets([Edge("a", "b", "knows")]));
    }

    [Fact]
    public void Links_between_the_same_pair_get_different_offsets_centred_on_zero()
    {
        var offsets = EdgeGeometry.Offsets([Edge("a", "b", "knows"), Edge("a", "b", "likes"), Edge("a", "b", "owes")]);
        Assert.Equal(3, offsets.Distinct().Count());
        Assert.Equal(0, offsets.Sum(), 6);
    }

    [Fact]
    public void A_link_back_the_other_way_counts_as_the_same_pair()
    {
        var offsets = EdgeGeometry.Offsets([Edge("a", "b", "knows"), Edge("b", "a", "knows"), Edge("a", "c", "knows")]);
        Assert.NotEqual(offsets[0], offsets[1]);
        Assert.Equal(0, offsets[2]);
    }

    [Fact]
    public void Parallel_arrows_run_side_by_side_and_leave_from_the_box()
    {
        var a = Node("a", 100, 100);
        var b = Node("b", 400, 100);
        var up = EdgeGeometry.Segment(a, b, -EdgeGeometry.Spacing / 2);
        var down = EdgeGeometry.Segment(a, b, EdgeGeometry.Spacing / 2);
        Assert.Equal(EdgeGeometry.Spacing, Math.Abs(up.Y1 - down.Y1), 6);
        Assert.Equal(up.Y1, up.Y2, 6);
        Assert.Equal(a.X + (EdgeGeometry.WidthOf(a) / 2), up.X1, 6);
        Assert.Equal(b.X - (EdgeGeometry.WidthOf(b) / 2), up.X2, 6);
    }

    [Fact]
    public void A_link_back_lands_on_the_opposite_side()
    {
        var a = Node("a", 100, 100);
        var b = Node("b", 400, 100);
        var offsets = EdgeGeometry.Offsets([Edge("a", "b", "knows"), Edge("b", "a", "knows")]);
        var forward = EdgeGeometry.Segment(a, b, offsets[0]);
        var back = EdgeGeometry.Segment(b, a, offsets[1]);
        Assert.NotEqual(forward.Y1, back.Y2);
        Assert.Equal(forward.Y1, forward.Y2, 6);
    }

    [Fact]
    public void Two_entities_at_the_same_place_give_a_point()
    {
        var a = Node("a", 50, 50);
        var b = Node("b", 50, 50);
        var s = EdgeGeometry.Segment(a, b, 0);
        Assert.Equal(new EdgeSegment(50, 50, 50, 50), s);
    }
}
