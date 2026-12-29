using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class WorkspaceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "abrdf-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private string FilePath => Path.Combine(directory, "sub", "workspace.json");

    [Fact]
    public void A_damaged_file_is_kept_beside_the_workspace_before_it_can_be_overwritten()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");
        var store = new WorkspaceStore(FilePath);

        _ = store.Load();
        store.Save(Workspace.Default);

        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".unreadable"));
    }

    [Fact]
    public void A_missing_or_damaged_file_gives_the_default_workspace()
    {
        var store = new WorkspaceStore(FilePath);
        Assert.Equal(ConnectionProfile.LocalFuseki.Name, store.Load().Profiles.Single().Name);

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");
        Assert.Single(store.Load().Profiles);
    }

    [Fact]
    public void A_saved_workspace_round_trips_and_leaves_no_temporary_file()
    {
        var store = new WorkspaceStore(FilePath);
        var profile = new ConnectionProfile("Oxigraph", new Uri("http://localhost:7878/query"), new Uri("http://localhost:7878/update"), new Uri("http://example.org/g"), "oxigraph-key");

        store.Save(new Workspace([profile], ["SELECT * {}"]));
        var loaded = store.Load();

        Assert.Equal(profile, loaded.Profiles.Single());
        Assert.Equal(["SELECT * {}"], loaded.History);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!));
        Assert.DoesNotContain("password", File.ReadAllText(FilePath), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_view_model_keeps_profiles_and_history_between_sessions()
    {
        var store = new WorkspaceStore(FilePath);
        var connector = new Fake();
        WorkbenchViewModel Open() => new(_ => new QueryWorkbench(connector), ConnectionProfile.LocalFuseki, store);

        var first = Open();
        first.SaveProfile(new ConnectionProfile("Other", new Uri("http://other/sparql")));
        first.QueryText = "SELECT ?x {}";
        await first.RunAsync();

        var second = Open();
        Assert.Equal(["Local Fuseki", "Other"], second.Profiles.Select(p => p.Name));
        Assert.Equal(["SELECT ?x {}"], second.History);
    }

    [Fact]
    public void Saving_replaces_by_name_and_the_last_profile_cannot_be_deleted()
    {
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new Fake()), ConnectionProfile.LocalFuseki);
        model.SaveProfile(new ConnectionProfile("A", new Uri("http://a/1")));
        model.SaveProfile(new ConnectionProfile("A", new Uri("http://a/2")));
        Assert.Equal(2, model.Profiles.Count);
        Assert.Equal("http://a/2", model.Profile.QueryEndpoint.AbsoluteUri);

        Assert.True(model.DeleteProfile("A"));
        Assert.Equal("Local Fuseki", model.Profile.Name);
        Assert.False(model.DeleteProfile("Local Fuseki"));
        Assert.False(model.DeleteProfile("missing"));
    }

    [Fact]
    public async Task History_moves_a_repeated_statement_to_the_top_and_can_be_cleared()
    {
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new Fake()), ConnectionProfile.LocalFuseki);
        foreach (var text in new[] { "SELECT 1 {}", "SELECT 2 {}", "SELECT 1 {}" })
        {
            model.QueryText = text;
            await model.RunAsync();
        }

        Assert.Equal(["SELECT 1 {}", "SELECT 2 {}"], model.History);
        model.ClearHistory();
        Assert.Empty(model.History);
    }

    [Fact]
    public async Task Cancel_stops_a_run_in_flight()
    {
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new Fake { Hang = true }), ConnectionProfile.LocalFuseki);
        var run = model.RunAsync();
        Assert.True(model.IsRunning);
        model.Cancel();
        await run;
        Assert.Equal("Error: Cancelled.", model.Status);
        Assert.False(model.IsRunning);
    }

    [Fact]
    public void Csv_and_tsv_quote_what_needs_it_and_ignore_non_tables()
    {
        var result = new WorkbenchResult(WorkbenchResultKind.Table, ["a", "b"], [["x,y", "say \"hi\""], ["", "line\nbreak"]], string.Empty, TimeSpan.Zero);
        Assert.Equal("a,b\r\n\"x,y\",\"say \"\"hi\"\"\"\r\n,\"line\nbreak\"\r\n", ResultExport.ToCsv(result));
        Assert.Equal("a\tb\r\nx,y\t\"say \"\"hi\"\"\"\r\n\t\"line\nbreak\"\r\n", ResultExport.ToTsv(result));
        Assert.Equal(string.Empty, ResultExport.ToCsv(new WorkbenchResult(WorkbenchResultKind.Update, [], [], "ok", TimeSpan.Zero)));
    }

    private sealed class Fake : IStoreConnector
    {
        public bool Hang { get; init; }

        public Uri? DefaultGraph => null;

        public async Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
        {
            if (Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return QueryResult.Empty;
        }

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
