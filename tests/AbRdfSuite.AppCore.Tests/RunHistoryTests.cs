using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class RunHistoryTests
{
    private static readonly ConnectionProfile Other = new("Oxigraph", new Uri("http://localhost:7878/query"));

    private static RunRecord Run(string text, string connection = "Local Fuseki", bool ok = true, string message = "1 row(s).", int day = 1) =>
        new(text, connection, new DateTimeOffset(2026, 12, day, 9, 30, 0, TimeSpan.Zero), 42, ok, message);

    [Fact]
    public void Search_needs_every_word_in_the_statement_the_connection_or_the_message_ignoring_case()
    {
        var history = new RunHistory([Run("SELECT ?x { ?x a <urn:Person> }"), Run("ASK {}", "Oxigraph"), Run("SELECT *", message: "boom", ok: false)]);

        Assert.Equal(3, history.Search(null).Count);
        Assert.Equal(["SELECT ?x { ?x a <urn:Person> }"], history.Search("person select").Select(r => r.Text));
        Assert.Equal(["ASK {}"], history.Search("oxigraph").Select(r => r.Text));
        Assert.Equal(["SELECT *"], history.Search("BOOM").Select(r => r.Text));
        Assert.Empty(history.Search("person oxigraph"));
    }

    [Fact]
    public void The_newest_run_is_first_and_the_limit_drops_the_oldest()
    {
        var history = new RunHistory { Limit = 2 };
        history.Add(Run("one"));
        history.Add(Run("two"));
        history.Add(Run("three"));

        Assert.Equal(["three", "two"], history.Items.Select(r => r.Text));
    }

    [Fact]
    public void Runs_are_kept_between_starts_with_time_connection_and_outcome()
    {
        var path = Path.Combine(Path.GetTempPath(), "abrdf-runs-" + Guid.NewGuid().ToString("N"), "run-history.json");
        try
        {
            var store = new RunHistoryStore(path);
            Assert.Empty(store.Load());

            var run = Run("SELECT 1", ok: false, message: "down");
            store.Save([run]);

            Assert.Equal(run, Assert.Single(store.Load()));
            File.WriteAllText(path, "not json");
            Assert.Empty(store.Load());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public async Task Every_run_is_recorded_with_its_connection_and_outcome_including_a_failure()
    {
        var fail = false;
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new Store(() => fail)), ConnectionProfile.LocalFuseki) { QueryText = "SELECT ?x {}" };

        var before = DateTimeOffset.Now;
        await model.RunAsync();
        fail = true;
        model.QueryText = "SELECT ?y {}";
        await model.RunAsync();

        Assert.Equal(["SELECT ?y {}", "SELECT ?x {}"], model.Runs.Items.Select(r => r.Text));
        var failed = model.Runs.Items[0];
        Assert.False(failed.Succeeded);
        Assert.Contains("down", failed.Message, StringComparison.Ordinal);
        var ok = model.Runs.Items[1];
        Assert.True(ok.Succeeded);
        Assert.Equal("Local Fuseki", ok.Connection);
        Assert.True(ok.RunAt >= before && ok.RunAt <= DateTimeOffset.Now);
        Assert.Equal(["SELECT ?x {}"], model.History);
    }

    [Fact]
    public async Task A_run_found_by_text_can_be_reopened_against_its_connection_and_deleted()
    {
        var path = Path.Combine(Path.GetTempPath(), "abrdf-runs-" + Guid.NewGuid().ToString("N"));
        try
        {
            var workspace = new WorkspaceStore(Path.Combine(path, "workspace.json"));
            workspace.Save(new Workspace([ConnectionProfile.LocalFuseki, Other], []));
            var runs = new RunHistoryStore(Path.Combine(path, "run-history.json"));
            runs.Save([Run("SELECT ?found { yesterday }", "Oxigraph", day: 21), Run("SELECT ?other {}")]);

            var model = new WorkbenchViewModel(_ => new QueryWorkbench(new Store(() => false)), ConnectionProfile.LocalFuseki, workspace, runStore: runs);
            var found = Assert.Single(model.Runs.Search("yesterday"));

            Assert.True(model.UseConnectionOf(found));
            Assert.Equal(Other, model.Profile);
            Assert.False(model.UseConnectionOf(Run("x", "Deleted connection")));

            Assert.True(model.DeleteRun(found));
            Assert.Equal(["SELECT ?other {}"], new WorkbenchViewModel(_ => new QueryWorkbench(new Store(() => false)), ConnectionProfile.LocalFuseki, workspace, runStore: runs).Runs.Items.Select(r => r.Text));
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private sealed class Store(Func<bool> fail) : IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            fail() ? Task.FromException<QueryResult>(new StoreException("down")) : Task.FromResult(QueryResult.Empty);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
