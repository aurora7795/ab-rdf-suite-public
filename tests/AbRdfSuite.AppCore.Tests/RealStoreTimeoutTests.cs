using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Support;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.AppCore.Tests;

/// <summary>A store that accepts connections and never answers (a paused container, a firewalled port), through the real HTTP connector and a real HTTP timeout (#218, #232).</summary>
public sealed class RealStoreTimeoutTests
{
    [Fact]
    public async Task A_query_on_a_hung_store_says_the_store_did_not_answer_in_time()
    {
        using var hung = new HungServer();
        var result = await new QueryWorkbench(StoreFailures.Connector(hung.Endpoint)).RunAsync("SELECT * WHERE { ?s ?p ?o }");

        Assert.Equal(WorkbenchResultKind.Error, result.Kind);
        Assert.Equal("The store did not answer in time.", result.Message);
    }

    [Fact]
    public async Task Pressing_cancel_on_a_hung_store_still_says_cancelled()
    {
        using var hung = new HungServer();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var result = await new QueryWorkbench(StoreFailures.Connector(hung.Endpoint, TimeSpan.FromSeconds(60))).RunAsync("SELECT * WHERE { ?s ?p ?o }", cancel.Token);

        Assert.Equal(WorkbenchResultKind.Error, result.Kind);
        Assert.Equal("Cancelled.", result.Message);
    }

    [Fact]
    public async Task A_stopped_store_is_a_connection_error_not_a_timeout()
    {
        var result = await new QueryWorkbench(StoreFailures.Connector(StoreFailures.StoppedEndpoint, TimeSpan.FromSeconds(20))).RunAsync("SELECT * WHERE { ?s ?p ?o }");

        Assert.Equal(WorkbenchResultKind.Error, result.Kind);
        Assert.NotEqual("The store did not answer in time.", result.Message);
        Assert.NotEqual("Cancelled.", result.Message);
    }

    [Fact]
    public async Task Approving_a_change_on_a_hung_store_reports_the_timeout_leaves_it_pending_and_a_second_try_applies_it()
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-hung-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var copy = IoPath.Combine(folder, "demo.nq");
            File.Copy(ChangeSetDiffTests.DemoPath(), copy);
            var changes = IoPath.Combine(folder, "changes");
            using var local = new LocalStoreConnector(copy);
            using var proposer = new ChangeSetService(local, new FileChangeSetStore(changes), defaultNamespace: ChangeSetDiffTests.Ns);
            await proposer.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");

            var store = new SwitchableStore(local);
            using var review = new ChangeReviewViewModel(store, changes, ChangeSetDiffTests.Ns, "tester");
            await review.RefreshAsync();

            using var hung = new HungServer();
            store.SwitchTo(StoreFailures.Connector(hung.Endpoint));
            await review.ApproveAsync();

            Assert.StartsWith("Not confirmed: the store did not answer in time", review.Status, StringComparison.Ordinal);
            Assert.Equal(ChangeSetStatus.Pending, Assert.Single(review.Changes).Status);

            store.SwitchTo(local);
            await review.ApproveAsync();
            var count = (await local.QueryAsync($"SELECT (COUNT(*) AS ?n) WHERE {{ GRAPH ?g {{ ?s <{ChangeSetDiffTests.Ns}name> \"Zed\" }} }}")).Rows.Single()["n"]!;
            Assert.Equal("1", count);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
