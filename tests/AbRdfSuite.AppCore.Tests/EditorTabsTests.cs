using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EditorTabsTests : IDisposable
{
    private static readonly ConnectionProfile Fuseki = new("Fuseki", new Uri("http://fuseki.example:3030/ds/sparql"));
    private static readonly ConnectionProfile Oxigraph = new("Oxigraph", new Uri("http://oxigraph.example:7879/query"));

    private readonly string directory = Path.Combine(Path.GetTempPath(), "abrdf-tabs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Two_tabs_run_against_two_different_stores_and_keep_their_own_results()
    {
        var stores = new Dictionary<string, FakeStore>
        {
            ["Fuseki"] = new("from fuseki"),
            ["Oxigraph"] = new("from oxigraph"),
        };
        var model = Model(stores, [Fuseki, Oxigraph]);
        var first = model.ActiveTab;
        var second = model.NewTab(Oxigraph);

        Assert.Same(second, model.ActiveTab);
        Assert.Equal(["Query 1", "Query 2"], model.Tabs.Select(t => t.Title));
        Assert.Equal("Fuseki", first.Profile.Name);
        Assert.Equal("Oxigraph", second.Profile.Name);

        await first.RunAsync();
        await second.RunAsync();

        Assert.Equal("from fuseki", first.Result!.Rows.Single()[0]);
        Assert.Equal("from oxigraph", second.Result!.Rows.Single()[0]);
        Assert.Equal(1, stores["Fuseki"].Queries);
        Assert.Equal(1, stores["Oxigraph"].Queries);
    }

    [Fact]
    public void The_view_model_members_follow_the_tab_in_front()
    {
        var model = Model([], [Fuseki, Oxigraph]);
        var first = model.ActiveTab;
        first.QueryText = "ASK {}";
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.NewTab(Oxigraph);

        Assert.Equal(EditorTabViewModel.DefaultText, model.QueryText);
        Assert.Equal("Oxigraph", model.Profile.Name);
        Assert.Contains(nameof(WorkbenchViewModel.ActiveTab), changed);
        Assert.Contains(nameof(WorkbenchViewModel.QueryText), changed);

        model.ActiveTab = first;
        Assert.Equal("ASK {}", model.QueryText);
    }

    [Fact]
    public void Closing_a_tab_moves_to_a_neighbour_and_the_last_tab_stays()
    {
        var model = Model([], [Fuseki]);
        var first = model.ActiveTab;
        var second = model.NewTab();
        var third = model.NewTab();

        Assert.True(model.CloseTab(third));
        Assert.Same(second, model.ActiveTab);
        Assert.True(model.CloseTab(first));
        Assert.False(model.CloseTab(second));
        Assert.Single(model.Tabs);
    }

    [Fact]
    public void Open_tabs_their_text_connection_and_front_tab_survive_a_restart()
    {
        var workspace = new WorkspaceStore(Path.Combine(directory, "workspace.json"));
        var tabs = new TabsStore(Path.Combine(directory, "tabs.json"));
        workspace.Save(new Workspace([Fuseki, Oxigraph], []));
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new FakeStore("x")), Fuseki, workspace, tabs);
        model.QueryText = "SELECT 1";
        model.NewTab(Oxigraph).QueryText = "ASK { ?s ?p ?o }";
        model.ActiveTab.Syntax = "SparqlUpdate11";
        model.SaveTabs();

        var restarted = new WorkbenchViewModel(_ => new QueryWorkbench(new FakeStore("x")), Fuseki, workspace, tabs);

        Assert.Equal(["Query 1", "Query 2"], restarted.Tabs.Select(t => t.Title));
        Assert.Equal(["SELECT 1", "ASK { ?s ?p ?o }"], restarted.Tabs.Select(t => t.QueryText));
        Assert.Equal(["Fuseki", "Oxigraph"], restarted.Tabs.Select(t => t.Profile.Name));
        Assert.Same(restarted.Tabs[1], restarted.ActiveTab);
        Assert.Equal("SparqlUpdate11", restarted.ActiveTab.Syntax);
        Assert.Equal("Query 3", restarted.NewTab().Title);
    }

    [Fact]
    public void A_tabs_file_that_cannot_be_written_is_reported_and_does_not_throw()
    {
        Directory.CreateDirectory(directory);
        var blocker = Path.Combine(directory, "blocker");
        File.WriteAllText(blocker, "a file where a folder is needed");
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new FakeStore("x")), Fuseki, tabsStore: new TabsStore(Path.Combine(blocker, "tabs.json")));

        model.SaveTabs();
        model.NewTab();

        Assert.StartsWith("Could not save", model.LastSaveError, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_history_file_that_cannot_be_written_is_reported_and_does_not_throw()
    {
        Directory.CreateDirectory(directory);
        var blocker = Path.Combine(directory, "runs-blocker");
        File.WriteAllText(blocker, "a file where a folder is needed");
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new FakeStore("x")), Fuseki, runStore: new RunHistoryStore(Path.Combine(blocker, "runs.json")));

        model.ClearHistory();

        Assert.StartsWith("Could not save", model.LastSaveError, StringComparison.Ordinal);
    }

    [Fact]
    public void A_damaged_tabs_file_starts_with_one_tab()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "tabs.json");
        File.WriteAllText(path, "{ not json");

        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new FakeStore("x")), Fuseki, tabsStore: new TabsStore(path));

        Assert.Single(model.Tabs);
    }

    [Fact]
    public void Deleting_a_connection_moves_its_tabs_and_saving_one_updates_them()
    {
        var model = Model([], [Fuseki, Oxigraph]);
        var second = model.NewTab(Oxigraph);

        var edited = Oxigraph with { QueryEndpoint = new Uri("http://localhost:7878/query") };
        model.SaveProfile(edited);
        Assert.Equal(edited, second.Profile);

        model.DeleteProfile("Oxigraph");
        Assert.Equal("Fuseki", second.Profile.Name);
    }

    private static WorkbenchViewModel Model(Dictionary<string, FakeStore> stores, ConnectionProfile[] profiles)
    {
        var model = new WorkbenchViewModel(
            profile => new QueryWorkbench(stores.GetValueOrDefault(profile.Name, new FakeStore("none"))),
            profiles[0]);
        foreach (var profile in profiles)
        {
            model.SaveProfile(profile);
        }

        model.Profile = profiles[0];
        return model;
    }

    private sealed class FakeStore(string value) : IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public int Queries { get; private set; }

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
        {
            Queries++;
            return Task.FromResult(new QueryResult(["x"], [new Dictionary<string, string?> { ["x"] = value }]));
        }

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
