using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.AppCore.Tests;

/// <summary>The Changes tab's state (#46): the list, the decisions and what they do to the store.</summary>
public sealed class ChangeReviewTests : IDisposable
{
    private readonly string _folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-review-" + Guid.NewGuid().ToString("N"));
    private readonly LocalStoreConnector _store;
    private readonly ChangeSetService _proposer;
    private readonly ChangeReviewViewModel _review;

    public ChangeReviewTests()
    {
        Directory.CreateDirectory(_folder);
        var copy = IoPath.Combine(_folder, "demo.nq");
        File.Copy(ChangeSetDiffTests.DemoPath(), copy);
        _store = new LocalStoreConnector(copy);
        var changes = IoPath.Combine(_folder, "changes");
        _proposer = new ChangeSetService(_store, new FileChangeSetStore(changes), defaultNamespace: ChangeSetDiffTests.Ns);
        _review = new ChangeReviewViewModel(_store, changes, ChangeSetDiffTests.Ns, "tester");
    }

    public void Dispose()
    {
        _review.Dispose();
        _proposer.Dispose();
        _store.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private async Task<long> CountAsync(string name) =>
        long.Parse((await _store.QueryAsync($"SELECT (COUNT(*) AS ?n) WHERE {{ GRAPH ?g {{ ?s <{ChangeSetDiffTests.Ns}name> \"{name}\" }} }}")).Rows.Single()["n"]!, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Proposals_written_by_the_server_are_listed_and_the_first_is_selected_with_its_diff()
    {
        await _proposer.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");

        await _review.RefreshAsync();
        await Task.Delay(300);

        var set = Assert.Single(_review.Changes);
        Assert.Equal(set, _review.Selected);
        Assert.True(_review.CanDecide);
        Assert.Equal("Zed", Assert.Single(_review.Diff!.Entities).Label);
    }

    [Fact]
    public async Task A_store_timeout_while_approving_is_reported_and_the_change_stays_pending()
    {
        await _proposer.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");
        using var slow = new ChangeReviewViewModel(new TimingOutStore(_store), IoPath.Combine(_folder, "changes"), ChangeSetDiffTests.Ns, "tester");
        await slow.RefreshAsync();

        await slow.ApproveAsync();

        Assert.StartsWith("Not confirmed: the store did not answer in time", slow.Status, StringComparison.Ordinal);
        Assert.Equal(ChangeSetStatus.Pending, Assert.Single(slow.Changes).Status);
        Assert.Equal(0, await CountAsync("Zed"));
    }

    private sealed class TimingOutStore(IStoreConnector inner) : IStoreConnector
    {
        public Uri? DefaultGraph => inner.DefaultGraph;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) => inner.QueryAsync(sparqlQuery, cancellationToken);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) =>
            Task.FromException(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));
    }

    [Fact]
    public async Task Approving_applies_the_change_and_it_leaves_the_pending_list()
    {
        await _proposer.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");
        await _review.RefreshAsync();

        await _review.ApproveAsync();

        Assert.Equal(1, await CountAsync("Zed"));
        Assert.Empty(_review.Changes);
        var decided = Assert.Single(await _proposer.ListAsync(ChangeSetStatus.Approved));
        Assert.Equal("tester", decided.DecidedBy);
        Assert.Contains("Applied", _review.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejecting_changes_nothing_and_keeps_the_reason()
    {
        await _proposer.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");
        await _review.RefreshAsync();
        _review.Note = "Not a real person";

        await _review.RejectAsync();

        Assert.Equal(0, await CountAsync("Zed"));
        var decided = Assert.Single(await _proposer.ListAsync(ChangeSetStatus.Rejected));
        Assert.Equal("Not a real person", decided.Note);
        Assert.Empty(_review.Changes);
    }

    [Fact]
    public async Task Decided_change_sets_are_listed_on_request_and_cannot_be_decided_again()
    {
        await _proposer.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");
        await _review.RefreshAsync();
        await _review.RejectAsync();

        _review.ShowAll = true;
        await Task.Delay(300);

        Assert.Single(_review.Changes);
        Assert.False(_review.CanDecide);
        await _review.ApproveAsync();
        Assert.Equal(0, await CountAsync("Zed"));
    }

    [Fact]
    public async Task An_empty_folder_says_nothing_is_waiting()
    {
        await _review.RefreshAsync();

        Assert.Empty(_review.Changes);
        Assert.Null(_review.Selected);
        Assert.Equal("Nothing is waiting for review.", _review.Status);
    }

    [Fact]
    public void The_changes_folder_defaults_to_the_user_folder_and_can_be_chosen()
    {
        Assert.Equal(AppSettings.DefaultChangesFolder(), AppSettings.Default.EffectiveChangesFolder());
        Assert.Equal("/tmp/c", AppSettings.Default with { ChangesFolder = " /tmp/c " } is { } s ? s.Normalized().EffectiveChangesFolder() : string.Empty);
    }
}
