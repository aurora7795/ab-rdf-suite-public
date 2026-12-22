using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class GraphExplorerTests
{
    private static NetworkSearchResult Net(params (string From, string Type, string To)[] links) => new(
        [.. links.SelectMany(l => new[] { l.From, l.To }).Distinct().Select(i => new NetworkResultEntity(i, i))],
        [.. links.Select(l => new NetworkResultLink(l.From, l.To, l.Type))]);

    [Fact]
    public void A_small_result_is_shown_whole_and_merged_across_networks()
    {
        var explorer = new GraphExplorer([Net(("a", "knows", "b")), Net(("b", "worksFor", "c"))]);

        Assert.Equal(3, explorer.TotalEntities);
        Assert.Equal(3, explorer.VisibleEntities);
        Assert.Equal(["knows", "worksFor"], explorer.LinkTypes.Select(f => f.Name));
        Assert.Equal(2, explorer.Drawing.Edges.Count);
    }

    [Fact]
    public void Turning_a_link_type_off_removes_its_edges()
    {
        var explorer = new GraphExplorer([Net(("a", "knows", "b"), ("b", "worksFor", "c"))]);

        explorer.LinkTypes.Single(f => f.Name == "worksFor").IsEnabled = false;

        Assert.Equal(["knows"], explorer.Drawing.Edges.Select(e => e.Label));
    }

    [Fact]
    public void A_large_result_starts_with_one_node_and_expanding_reveals_neighbours()
    {
        var links = Enumerable.Range(1, 60).Select(i => ("hub", "knows", "n" + i)).ToArray();
        var explorer = new GraphExplorer([Net(links)]);

        Assert.Equal(61, explorer.TotalEntities);
        Assert.Equal(1, explorer.VisibleEntities);
        Assert.Equal("hub", explorer.Drawing.Nodes.Single().Id);

        Assert.Equal(60, explorer.Expand("hub"));
        Assert.Equal(61, explorer.VisibleEntities);
        Assert.Equal(60, explorer.Drawing.Edges.Count);

        explorer.Reset();
        Assert.Equal(1, explorer.VisibleEntities);
    }

    [Fact]
    public void Expanding_follows_only_enabled_link_types()
    {
        var links = Enumerable.Range(1, 45).Select(i => ("hub", i % 2 == 0 ? "knows" : "owns", "n" + i)).ToArray();
        var explorer = new GraphExplorer([Net(links)]);
        explorer.LinkTypes.Single(f => f.Name == "owns").IsEnabled = false;

        Assert.Equal(22, explorer.Expand("hub"));
    }

    [Fact]
    public void Empty_labels_fall_back_to_the_end_of_the_iri_and_unknown_nodes_are_not_selectable()
    {
        var explorer = new GraphExplorer([new NetworkSearchResult([new NetworkResultEntity("http://x/y#Ann", string.Empty)], [])]);

        Assert.Equal("Ann", explorer.Drawing.Nodes.Single().Label);
        explorer.Select("nope");
        Assert.Null(explorer.Selected);
        explorer.Select("http://x/y#Ann");
        Assert.Equal("http://x/y#Ann", explorer.Selected);
    }

    [Fact]
    public async Task A_network_search_in_the_console_produces_a_graph()
    {
        using var store = new InMemoryStoreConnector();
        var model = new EqlConsoleViewModel(new EqlConsole(store, "http://example.org/ont#"));
        model.Script = """
            CREATE ENTITY_TYPE Person (name STRING);
            CREATE ENTITY_TYPE Company (name STRING);
            CREATE DIRECTIONAL_LINK_TYPE worksfor LINKFROM Person, LINKTO Company;
            CREATE ENTITY Person (name 'Ann');
            CREATE ENTITY Company (name 'Acme');
            """;
        await model.RunAsync();
        var ids = model.Outcomes.Where(o => o.Message.Contains('(', StringComparison.Ordinal)).Select(o => o.Message.Split('(', ')')[1]).ToList();
        Assert.Equal(2, ids.Count);
        model.Script = $"CREATE LINK worksfor LINKFROM {ids[0]}, LINKTO {ids[1]};\nSELECT NETWORK IN http://example.org/ont# FROM Person p, Company c WHERE * LINKFROM DIRECTIONAL_LINK p TO c = worksfor;";
        await model.RunAsync();

        Assert.True(model.Outcomes.All(o => o.Kind != EqlOutcomeKind.Error), string.Join("; ", model.Outcomes.Select(o => o.Message)));
        var last = model.Outcomes.Last();
        Assert.True(model.Graph is not null, last.Kind + "|" + last.Message + "|" + string.Join(";", last.Rows.Select(r => string.Join(",", r))) + "|" + string.Join(" ", last.Sparql));
        Assert.Equal(2, model.Graph!.Drawing.Nodes.Count);
        Assert.Equal("worksfor", model.Graph.Drawing.Edges.Single().Label);
    }
}
