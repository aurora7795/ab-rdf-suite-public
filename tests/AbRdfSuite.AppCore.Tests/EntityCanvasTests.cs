using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EntityCanvasTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector store = new();

    public void Dispose() => store.Dispose();

    private async Task<EntityCanvasViewModel> OpenAsync()
    {
        var editor = new SchemaEditor(store, Ns);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
        await editor.CreateEntityTypeAsync("Company", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        await editor.CreateLinkTypeAsync("worksFor", true, ["Person"], ["Company"]);
        await editor.CreateLinkTypeAsync("knows", false, ["Person"], ["Person"]);
        var canvas = new EntityCanvasViewModel(store, Ns);
        await canvas.RefreshAsync();
        return canvas;
    }

    private static EntityFormViewModel Form(EntityCanvasViewModel canvas, string type, params (string Name, string Value)[] values)
    {
        var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == type));
        foreach (var (name, value) in values)
        {
            form.Fields.Single(f => f.Name == name).Text = value;
        }

        return form;
    }

    [Fact]
    public async Task The_palette_lists_the_types_and_adding_an_entity_puts_a_labelled_node_on_the_canvas()
    {
        var canvas = await OpenAsync();
        Assert.Equal(["Company", "Person"], canvas.Palette.Select(t => t.Name));

        Assert.True(await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann"), ("age", "40")), 100, 80));

        var node = Assert.Single(canvas.Nodes);
        Assert.Equal("Ann", node.Label);
        Assert.Equal("Person", node.TypeName);
        Assert.Equal((100, 80), (node.X, node.Y));
        Assert.Equal(["age=40", "name=Ann"], node.Attributes.Select(a => $"{a.Name}={a.Value}"));
        Assert.Same(node, canvas.SelectedNode);
        Assert.Equal("Added Ann.", canvas.Status);
    }

    [Fact]
    public async Task A_value_of_the_wrong_data_type_is_refused_before_the_store_is_touched()
    {
        var canvas = await OpenAsync();

        Assert.False(await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann"), ("age", "forty"))));

        Assert.Empty(canvas.Nodes);
        Assert.Equal("Error: age must be a whole number.", canvas.Status);
    }

    [Fact]
    public async Task Editing_changes_values_clears_emptied_ones_and_updates_the_label()
    {
        var canvas = await OpenAsync();
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann"), ("age", "40")));
        var node = canvas.Nodes.Single();

        var form = new EntityFormViewModel(canvas.TypeOf(node)!, node);
        form.Fields.Single(f => f.Name == "name").Text = "Anna";
        form.Fields.Single(f => f.Name == "age").Text = string.Empty;
        form.Label = "Anna B";
        Assert.True(await canvas.UpdateEntityAsync(form));

        Assert.Equal("Anna B", node.Label);
        Assert.Equal(["name=Anna"], node.Attributes.Select(a => $"{a.Name}={a.Value}"));
    }

    [Fact]
    public async Task Links_are_offered_only_where_the_domain_and_range_fit_and_are_created_and_deleted()
    {
        var canvas = await OpenAsync();
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann")));
        await canvas.AddEntityAsync(Form(canvas, "Company", ("name", "Acme")));
        var ann = canvas.Nodes[0];
        var acme = canvas.Nodes[1];

        Assert.Equal(["worksFor"], canvas.LinkChoices(ann, acme).Select(l => l.Name));
        Assert.DoesNotContain(canvas.LinkChoices(acme, ann), l => l.Name == "worksFor");

        Assert.True(await canvas.LinkAsync(ann, acme, canvas.LinkChoices(ann, acme).Single()));
        Assert.Equal(new CanvasEdge(ann.Id, acme.Id, Ns, "worksFor"), Assert.Single(canvas.Edges));
        Assert.False(await canvas.LinkAsync(ann, acme, canvas.LinkTypes.Single(l => l.Name == "worksFor")));
        Assert.StartsWith("Error:", canvas.Status, StringComparison.Ordinal);

        Assert.True(await canvas.DeleteSelectedAsync());
        Assert.Empty(canvas.Edges);
        Assert.Equal(2, canvas.Nodes.Count);
    }

    [Fact]
    public async Task Deleting_an_entity_removes_its_links_and_expanding_brings_neighbours_back()
    {
        var canvas = await OpenAsync();
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann")));
        await canvas.AddEntityAsync(Form(canvas, "Company", ("name", "Acme")));
        await canvas.AddEntityAsync(Form(canvas, "Company", ("name", "Globex")));
        var ann = canvas.Nodes[0];
        var worksFor = canvas.LinkTypes.Single(l => l.Name == "worksFor");
        await canvas.LinkAsync(ann, canvas.Nodes[1], worksFor);
        await canvas.LinkAsync(ann, canvas.Nodes[2], worksFor);

        canvas.Select(canvas.Nodes[1]);
        await canvas.DeleteSelectedAsync();
        Assert.Equal(2, canvas.Nodes.Count);
        Assert.Single(canvas.Edges);

        canvas.Clear();
        await canvas.AddExistingAsync(ann.Namespace, ann.Uid);
        Assert.Single(canvas.Nodes);
        Assert.True(await canvas.ExpandAsync(canvas.Nodes[0]));
        Assert.Equal(["Ann", "Globex"], canvas.Nodes.Select(n => n.Label).Order(StringComparer.Ordinal));
        Assert.Single(canvas.Edges);
        Assert.Equal("Added 1 entities around Ann.", canvas.Status);
    }

    [Fact]
    public async Task Layout_moves_nodes_apart()
    {
        var canvas = await OpenAsync();
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann")), 0, 0);
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Bob")), 0, 0);
        await canvas.LinkAsync(canvas.Nodes[0], canvas.Nodes[1], canvas.LinkTypes.Single(l => l.Name == "knows"));

        canvas.Layout();

        Assert.NotEqual((canvas.Nodes[0].X, canvas.Nodes[0].Y), (canvas.Nodes[1].X, canvas.Nodes[1].Y));
    }

    [Fact]
    public void Type_images_are_kept_per_type_replaced_and_removed_and_colours_are_stable()
    {
        var folder = Path.Combine(Path.GetTempPath(), "abrdf-img-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new TypeImageStore(folder);
            var picture = Path.Combine(Path.GetTempPath(), "abrdf-pic-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(picture, [1, 2, 3]);
            Assert.Null(store.Get("http://x#Person"));

            var kept = store.Set("http://x#Person", picture);

            Assert.Equal(kept, store.Get("http://x#Person"));
            Assert.Null(store.Get("http://x#Company"));
            store.Remove("http://x#Person");
            Assert.Null(store.Get("http://x#Person"));
            File.Delete(picture);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        Assert.Equal(EntityPalette.ColourFor("Person", true), EntityPalette.ColourFor("Person", true));
        Assert.Matches("^#[0-9A-F]{6}$", EntityPalette.ColourFor("Person", false));
    }

    [Fact]
    public async Task A_rectangle_marks_the_boxes_it_touches_and_they_move_together()
    {
        var canvas = await OpenAsync();
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann")), 100, 80);
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Bob")), 300, 80);
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Cy")), 100, 400);

        var inside = canvas.NodesIn(350, 120, 40, 20);
        Assert.Equal(["Ann", "Bob"], inside.Select(n => n.Label).Order());
        canvas.Mark(inside);
        Assert.Null(canvas.SelectedNode);
        Assert.Equal(2, canvas.Marked.Count);

        canvas.MoveMarked(25, 10);

        Assert.Equal([125.0, 325.0, 100.0], canvas.Nodes.Select(n => n.X));
        Assert.Equal([90.0, 90.0, 400.0], canvas.Nodes.Select(n => n.Y));
    }

    [Fact]
    public async Task Marked_boxes_stop_at_the_top_left_edge_together_and_selecting_clears_the_marks()
    {
        var canvas = await OpenAsync();
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Ann")), 100, 80);
        await canvas.AddEntityAsync(Form(canvas, "Person", ("name", "Bob")), 300, 80);
        canvas.Mark(canvas.Nodes);
        var gap = canvas.Nodes[1].X - canvas.Nodes[0].X;

        canvas.MoveMarked(-1000, -1000);

        Assert.Equal(gap, canvas.Nodes[1].X - canvas.Nodes[0].X, 6);
        Assert.True(canvas.Nodes[0].X - (EdgeGeometry.WidthOf(canvas.Nodes[0]) / 2) >= -0.0001);
        Assert.True(canvas.Nodes.All(n => n.Y - (EdgeGeometry.BoxHeight / 2) >= -0.0001));
        canvas.Select(canvas.Nodes[0]);
        Assert.Empty(canvas.Marked);
    }
}
