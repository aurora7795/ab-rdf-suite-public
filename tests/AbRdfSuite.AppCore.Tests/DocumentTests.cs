using AbRdfSuite.AppCore;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.AppCore.Tests;

public sealed class DocumentTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly string directory = IoPath.Combine(IoPath.GetTempPath(), "abrdf-docs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private ShellViewModel Shell()
    {
        var credentials = new InMemoryCredentialStore();
        var shell = new ShellViewModel(credentials, new ConnectionFactory(credentials), null, null, new LayoutStore(IoPath.Combine(directory, "layout.json")))
        {
            Recents = new RecentFiles(IoPath.Combine(directory, "recent.json")),
            ImageStore = new TypeImageStore(IoPath.Combine(directory, "images")),
        };
        shell.New();
        shell.UseFile(IoPath.Combine(directory, "s.nq"));
        shell.AriadneNamespace = Ns;
        return shell;
    }

    [Fact]
    public async Task A_tab_dragged_onto_another_takes_its_place()
    {
        using var shell = Shell();
        await shell.ConnectAsync();
        var search = shell.Documents[2];
        var overview = shell.Documents[0];

        shell.MoveDocumentTo(overview, search);
        Assert.Equal(["Canvas", "Search", "Overview", "Reports", "EQL", "Types"], shell.Documents.Select(d => d.Title));
        shell.MoveDocumentTo(overview, overview);
        shell.MoveDocumentTo(shell.Documents[5], shell.Documents[0]);

        Assert.Equal(["Types", "Canvas", "Search", "Overview", "Reports", "EQL"], shell.Documents.Select(d => d.Title));
    }

    [Fact]
    public async Task The_last_tab_of_a_kind_cannot_be_closed()
    {
        using var shell = Shell();
        await shell.ConnectAsync();
        var canvas = shell.Documents.First(d => d.Kind == DocumentKind.Canvas);
        Assert.All(shell.Documents, d => Assert.False(d.CanClose));

        shell.CloseDocument(canvas);
        Assert.Contains(canvas, shell.Documents);

        var second = shell.OpenDocument(DocumentKind.Canvas)!;
        Assert.True(canvas.CanClose);
        Assert.True(second.CanClose);

        shell.CloseDocument(second);
        Assert.DoesNotContain(second, shell.Documents);
        Assert.False(canvas.CanClose);
    }

    [Fact]
    public async Task A_detached_tab_leaves_the_strip_stays_alive_and_can_be_put_back()
    {
        using var shell = Shell();
        await shell.ConnectAsync();
        var search = shell.Documents[2];
        var content = search.Content;

        Assert.True(shell.Detach(search));
        Assert.False(shell.Detach(search));
        Assert.DoesNotContain(search, shell.Documents);
        Assert.Same(search, Assert.Single(shell.Floating));

        shell.Redock(search);

        Assert.Same(search, shell.Documents[^1]);
        Assert.Same(search, shell.ActiveDocument);
        Assert.Same(content, search.Content);
        Assert.Empty(shell.Floating);
    }

    [Fact]
    public async Task Disconnecting_drops_the_tabs_that_were_in_their_own_windows()
    {
        using var shell = Shell();
        await shell.ConnectAsync();
        shell.Detach(shell.Documents[2]);

        shell.Disconnect();

        Assert.Empty(shell.Floating);
        Assert.Empty(shell.Documents);
    }

    [Fact]
    public void A_layout_animation_eases_out_and_ends_exactly_on_the_targets()
    {
        var a = new CanvasNode("http://e/", "a", "T") { X = 0, Y = 0 };
        var b = new CanvasNode("http://e/", "b", "T") { X = 100, Y = 50 };
        var animation = new LayoutAnimation([(a, 200, 100), (b, 100, 50)]);

        animation.Advance(LayoutAnimation.Duration / 2);

        Assert.False(animation.IsFinished);
        Assert.InRange(a.X, 150, 199);
        Assert.Equal(100, b.X);
        Assert.True(LayoutAnimation.EaseOut(0.5) > 0.5);
        Assert.Equal(0, LayoutAnimation.EaseOut(-1));
        Assert.Equal(1, LayoutAnimation.EaseOut(5));

        animation.Advance(LayoutAnimation.Duration * 2);

        Assert.True(animation.IsFinished);
        Assert.Equal((200, 100), (a.X, a.Y));
    }

    [Fact]
    public void Hidden_panes_are_remembered_in_a_file_and_a_damaged_file_hides_none()
    {
        var file = IoPath.Combine(directory, "panes.json");
        var store = new PaneStateStore(file);
        Assert.Empty(store.LoadHidden());

        store.SaveHidden(["Types", "Properties"]);
        Assert.Equal(["Properties", "Types"], store.LoadHidden().Order());

        File.WriteAllText(file, "not json");
        Assert.Empty(store.LoadHidden());
    }

    [Fact]
    public async Task Tabs_can_be_opened_titled_moved_and_closed_and_the_search_follows_the_front_canvas()
    {
        using var shell = Shell();
        await shell.ConnectAsync();
        Assert.Equal(["Overview", "Canvas", "Search", "Reports", "EQL", "Types"], shell.Documents.Select(d => d.Title));
        Assert.Same(shell.Documents[0], shell.ActiveDocument);

        var second = shell.OpenDocument(DocumentKind.Canvas)!;
        var secondSearch = shell.OpenDocument(DocumentKind.Search)!;
        var secondEql = shell.OpenDocument(DocumentKind.Eql)!;
        Assert.Equal(["Canvas 2", "Search 2", "EQL 2"], [second.Title, secondSearch.Title, secondEql.Title]);
        Assert.Same(secondEql, shell.ActiveDocument);
        Assert.NotSame(shell.Canvas, second.Content);
        Assert.NotSame(shell.Eql, secondEql.Content);

        shell.MoveDocument(second, -1);
        Assert.Equal(shell.Documents.Count - 4, shell.Documents.IndexOf(second));
        shell.MoveDocument(shell.Documents[0], -1);
        Assert.Equal("Overview", shell.Documents[0].Title);

        shell.CloseDocument(secondEql);
        Assert.Same(secondSearch, shell.ActiveDocument);
        Assert.Equal("EQL 2", shell.OpenDocument(DocumentKind.Eql)!.Title);

        shell.Disconnect();
        Assert.Empty(shell.Documents);
        Assert.Null(shell.OpenDocument(DocumentKind.Canvas));
    }

    [Fact]
    public async Task Two_views_and_a_search_come_back_after_a_restart_with_their_reports_and_the_tab_in_front()
    {
        var first = IoPath.Combine(directory, "a.morseview.json");
        var secondFile = IoPath.Combine(directory, "b.morseview.json");
        using (var shell = Shell())
        {
            await shell.ConnectAsync();
            var editor = new SchemaEditor(shell.Session!.Connector, Ns);
            await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
            var one = shell.Canvas!;
            await one.RefreshAsync();
            one.SelectedType = one.Palette.Single();
            var form = new EntityFormViewModel(one.Palette.Single());
            form.Fields.Single(f => f.Name == "name").Text = "Ann";
            Assert.True(await one.AddEntityAsync(form), one.Status);
            Assert.True(one.SaveView(first), one.Status);

            var twoTab = shell.OpenDocument(DocumentKind.Canvas)!;
            var two = (EntityCanvasViewModel)twoTab.Content!;
            await two.RefreshAsync();
            Assert.True(two.SaveView(secondFile), two.Status);

            var searchTab = shell.OpenDocument(DocumentKind.Search)!;
            var search = (SearchBuilderViewModel)searchTab.Content!;
            var person = search.AddEntityAt("Person", 120, 80);
            person.AddCondition().Attribute = "name";
            person.Conditions[0].Value = "Ann";
            search.AddEntityAt("Person", 400, 80);
            search.Connect(person, search.Entities[1])!.LinkType = "knows";

            var reportsTab = shell.OpenDocument(DocumentKind.Reports)!;
            shell.ActiveDocument = shell.Documents[2];
            Assert.Same(two, ((ReportViewModel)reportsTab.Content!).Canvas);
            shell.MoveDocument(searchTab, -1);
            shell.ActiveDocument = searchTab;
        }

        using var restarted = Shell();
        await restarted.ConnectAsync();
        Assert.Equal(9, restarted.Documents.Count);
        Assert.Equal(["Canvas", "Canvas 2"], restarted.Documents.Where(d => d.Kind == DocumentKind.Canvas).Select(d => d.Title).Order());
        var canvases = restarted.Documents.Select(d => d.Content).OfType<EntityCanvasViewModel>().ToList();
        Assert.Equal([first, secondFile], canvases.Select(c => c.CurrentViewPath));
        Assert.Single(canvases[0].Nodes);
        var restoredSearch = restarted.Documents.Where(d => d.Kind == DocumentKind.Search).Select(d => (SearchBuilderViewModel)d.Content!).Single(s => s.Entities.Count == 2);
        Assert.Equal("name = Ann", restoredSearch.Entities[0].Conditions[0].ToString());
        Assert.Equal("knows", restoredSearch.Links.Single().LinkType);
        Assert.Equal((120, 80), (restoredSearch.Entities[0].X, restoredSearch.Entities[0].Y));
        var restoredReports = restarted.Documents.Where(d => d.Kind == DocumentKind.Reports).Select(d => (ReportViewModel)d.Content!).ToList();
        Assert.Contains(restoredReports, r => ReferenceEquals(r.Canvas, canvases[1]));
        Assert.Equal(DocumentKind.Search, restarted.ActiveDocument!.Kind);
        Assert.Same(restoredSearch, restarted.ActiveDocument.Content);
    }
}
