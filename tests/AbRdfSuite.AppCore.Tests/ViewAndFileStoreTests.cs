using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class ViewAndFileStoreTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly string folder = Path.Combine(Path.GetTempPath(), "abrdf-views-" + Guid.NewGuid().ToString("N"));

    public ViewAndFileStoreTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string P(string name) => Path.Combine(folder, name);

    private static EntityFormViewModel Form(EntityCanvasViewModel canvas, string name)
    {
        var form = new EntityFormViewModel(canvas.Palette.Single());
        form.Fields.Single().Text = name;
        return form;
    }

    private static async Task<EntityCanvasViewModel> PersonCanvasAsync(Ariadne.Connectors.IStoreConnector store, RecentFiles? recents = null)
    {
        var editor = new SchemaEditor(store, Ns);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        await editor.CreateLinkTypeAsync("knows", false, ["Person"], ["Person"]);
        var canvas = new EntityCanvasViewModel(store, Ns, null, recents);
        await canvas.RefreshAsync();
        return canvas;
    }

    [Fact]
    public async Task A_saved_view_comes_back_with_the_same_entities_places_and_links()
    {
        using var store = new InMemoryStoreConnector();
        var recents = new RecentFiles(P("recent.json"));
        var canvas = await PersonCanvasAsync(store, recents);
        await canvas.AddEntityAsync(Form(canvas, "Ann"), 100, 50);
        await canvas.AddEntityAsync(Form(canvas, "Bob"), 300, 250);
        await canvas.LinkAsync(canvas.Nodes[0], canvas.Nodes[1], canvas.LinkTypes.Single());
        Assert.True(canvas.SaveView(P("people.morseview.json")));
        Assert.Equal(P("people.morseview.json"), canvas.CurrentViewPath);

        var other = await PersonCanvasAsync2(store, recents);
        Assert.True(await other.OpenViewAsync(P("people.morseview.json")), other.Status);

        Assert.Equal(["Ann", "Bob"], other.Nodes.Select(n => n.Label));
        Assert.Equal([(100.0, 50.0), (300.0, 250.0)], other.Nodes.Select(n => (n.X, n.Y)));
        Assert.Single(other.Edges);
        Assert.Equal([P("people.morseview.json")], recents.Items);
        Assert.StartsWith("Opened people.morseview.json: 2 entities, 1 links.", other.Status, StringComparison.Ordinal);
    }

    private static async Task<EntityCanvasViewModel> PersonCanvasAsync2(Ariadne.Connectors.IStoreConnector store, RecentFiles recents)
    {
        var canvas = new EntityCanvasViewModel(store, Ns, null, recents);
        await canvas.RefreshAsync();
        return canvas;
    }

    [Fact]
    public async Task Entities_deleted_since_the_view_was_saved_are_skipped_and_counted()
    {
        using var store = new InMemoryStoreConnector();
        var canvas = await PersonCanvasAsync(store);
        await canvas.AddEntityAsync(Form(canvas, "Ann"));
        await canvas.AddEntityAsync(Form(canvas, "Bob"));
        canvas.SaveView(P("v.json"));
        canvas.Select(canvas.Nodes[1]);
        await canvas.DeleteSelectedAsync();

        Assert.True(await canvas.OpenViewAsync(P("v.json")));

        Assert.Equal(["Ann"], canvas.Nodes.Select(n => n.Label));
        Assert.EndsWith("1 no longer exist in the store.", canvas.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_not_a_view_is_refused_with_a_message()
    {
        using var store = new InMemoryStoreConnector();
        var canvas = await PersonCanvasAsync(store);
        File.WriteAllText(P("bad.json"), "{ nope");
        File.WriteAllText(P("future.json"), "{\"name\":\"x\",\"entities\":[],\"version\":2}");

        Assert.False(await canvas.OpenViewAsync(P("bad.json")));
        Assert.StartsWith("Error: This is not a Morse view file", canvas.Status, StringComparison.Ordinal);
        Assert.False(await canvas.OpenViewAsync(P("future.json")));
        Assert.Contains("newer version", canvas.Status, StringComparison.Ordinal);
        Assert.False(await canvas.OpenViewAsync(P("missing.json")));
    }

    [Fact]
    public void Recent_files_keep_ten_newest_first_and_drop_files_that_are_gone()
    {
        var recents = new RecentFiles(P("recent.json"));
        for (var i = 0; i < 12; i++)
        {
            File.WriteAllText(P($"v{i}.json"), "{}");
            recents.Add(P($"v{i}.json"));
        }

        Assert.Equal(10, recents.Items.Count);
        Assert.Equal(P("v11.json"), recents.Items[0]);
        File.Delete(P("v11.json"));
        Assert.Equal(P("v10.json"), recents.Items[0]);
        Assert.Equal(P("v10.json"), new RecentFiles(P("recent.json")).Items[0]);
        recents.Add(P("v5.json"));
        Assert.Equal(P("v5.json"), recents.Items[0]);
        Assert.Single(recents.Items, i => i == P("v5.json"));
    }

    [Fact]
    public async Task A_damaged_file_connection_fails_the_test_instead_of_throwing()
    {
        await File.WriteAllTextAsync(P("broken.nq"), "this is not n-quads");
        var factory = new ConnectionFactory(new InMemoryCredentialStore());

        var result = await factory.TestAsync(ConnectionProfile.ForFile("Broken", P("broken.nq"), Ns));

        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Message);
    }

    [Fact]
    public async Task Running_a_query_on_a_damaged_file_connection_reports_an_error_in_the_tab()
    {
        await File.WriteAllTextAsync(P("broken2.nq"), "this is not n-quads");
        var factory = new ConnectionFactory(new InMemoryCredentialStore());
        var profile = ConnectionProfile.ForFile("Broken", P("broken2.nq"), Ns);
        var model = new WorkbenchViewModel(p => new QueryWorkbench(factory.Open(p).Connector), profile);

        await model.RunAsync();

        Assert.StartsWith("Error: could not open Broken", model.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_connection_works_without_a_server_and_keeps_its_data_between_sessions()
    {
        var profile = ConnectionProfile.ForFile("Scratch", P("scratch.nq"), Ns);
        Assert.True(profile.IsFile);
        var factory = new ConnectionFactory(new InMemoryCredentialStore());
        Assert.True((await factory.TestAsync(profile)).Succeeded);

        using (var session = factory.Open(profile))
        {
            var canvas = await PersonCanvasAsync(session.Connector);
            await canvas.AddEntityAsync(Form(canvas, "Ann"));
        }

        Assert.True(File.Exists(P("scratch.nq")));
        using var again = factory.Open(profile);
        var reopened = new EntityCanvasViewModel(again.Connector, Ns);
        await reopened.RefreshAsync();
        Assert.Equal(["Person"], reopened.Palette.Select(t => t.Name));
        var eql = new EqlConsole(again.Connector, Ns);
        var outcomes = await eql.RunAsync("SELECT name FROM Person;");
        Assert.Equal(["Ann"], outcomes.Single().Rows.Single());
    }

    [Fact]
    public void The_shell_accepts_a_file_path_as_the_endpoint_and_shows_it_back_as_a_path()
    {
        var shell = new ShellViewModel(new InMemoryCredentialStore(), new ConnectionFactory(new InMemoryCredentialStore()), new WorkspaceStore(P("workspace.json")));
        shell.New();
        shell.Name = "Local";
        shell.QueryEndpoint = P("data.nq");

        Assert.True(shell.Save(), shell.Status);

        shell.New();
        shell.Selected = shell.Profiles.Single(p => p.Name == "Local");
        Assert.Equal(P("data.nq"), shell.QueryEndpoint);
        shell.UpdateEndpoint = "http://x/update";
        shell.QueryEndpoint = P("data.nq");
        Assert.False(shell.Save());
    }

    private const string LegacyXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <MorseView xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
          <ViewId>0</ViewId>
          <ViewName>Old people</ViewName>
          <Elements>
            <ViewElement><ElementId>0</ElementId><XCoOrd>52</XCoOrd><YCoOrd>27</YCoOrd><Size>96</Size><EntityNamespace>http://example.org/old#</EntityNamespace><EntityUid>UID1</EntityUid><ViewId>0</ViewId></ViewElement>
            <ViewElement><ElementId>0</ElementId><XCoOrd>250.5</XCoOrd><YCoOrd>227</YCoOrd><Size>100</Size><EntityNamespace>http://example.org/old#</EntityNamespace><EntityUid>UID2</EntityUid><ViewId>0</ViewId></ViewElement>
          </Elements>
        </MorseView>
        """;

    [Fact]
    public void A_view_saved_by_the_first_Morse_is_read_with_the_centre_of_each_box()
    {
        File.WriteAllText(P("old.xml"), LegacyXml);

        Assert.True(ViewFile.IsLegacy(P("old.xml")));
        var view = ViewFile.Load(P("old.xml"));

        Assert.Equal("Old people", view.Name);
        Assert.Equal([("http://example.org/old#UID1", 100.0, 50.0), ("http://example.org/old#UID2", 300.5, 250.0)], view.Entities.Select(e => (e.Id, e.X, e.Y)));
    }

    [Fact]
    public void XML_that_is_not_a_Morse_view_is_refused_and_doctypes_are_not_read()
    {
        File.WriteAllText(P("other.xml"), "<html><body/></html>");
        Assert.Throws<FormatException>(() => ViewFile.Load(P("other.xml")));
        File.WriteAllText(P("broken.xml"), "<MorseView><Elements>");
        Assert.Throws<FormatException>(() => ViewFile.Load(P("broken.xml")));
        File.WriteAllText(P("dtd.xml"), "<!DOCTYPE MorseView [<!ENTITY x \"y\">]><MorseView/>");
        Assert.Throws<FormatException>(() => ViewFile.Load(P("dtd.xml")));
    }

    [Fact]
    public async Task Opening_a_legacy_view_places_the_entities_that_exist_and_says_how_many_do_not()
    {
        using var store = new InMemoryStoreConnector();
        var canvas = await PersonCanvasAsync(store);
        await canvas.AddEntityAsync(Form(canvas, "Ann"), 100, 50);
        var ann = canvas.Nodes.Single();
        File.WriteAllText(P("old.xml"), LegacyXml.Replace("NSUID1", "x").Replace("<EntityNamespace>http://example.org/old#</EntityNamespace><EntityUid>UID1<", "<EntityNamespace>" + ann.Namespace + "</EntityNamespace><EntityUid>" + ann.Uid + "<"));
        canvas.Clear();

        Assert.True(await canvas.OpenViewAsync(P("old.xml")), canvas.Status);

        Assert.Equal(["Ann"], canvas.Nodes.Select(n => n.Label));
        Assert.Equal(100, canvas.Nodes[0].X, 1);
        Assert.Contains("1 no longer exist", canvas.Status, StringComparison.Ordinal);
        Assert.Contains("first Morse", canvas.Status, StringComparison.Ordinal);
        Assert.Null(canvas.CurrentViewPath);
    }
}
