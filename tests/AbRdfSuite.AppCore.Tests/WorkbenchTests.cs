using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class WorkbenchTests
{
    [Theory]
    [InlineData("SELECT * WHERE { ?s ?p ?o }", false)]
    [InlineData("ASK { ?s ?p ?o }", false)]
    [InlineData("PREFIX ex: <http://example.org/>\nINSERT DATA { ex:a ex:b ex:c }", true)]
    [InlineData("# comment\nbase <http://example.org/>\ndelete where { ?s ?p ?o }", true)]
    [InlineData("PREFIX a: <urn:a:>\nSELECT * { ?s ?p ?o }", false)]
    [InlineData("PREFIX a: <urn:a:> INSERT DATA { <urn:s> a:p 1 }", true)]
    [InlineData("PREFIX a: <urn:a:> PREFIX b: <urn:b:> BASE <urn:c> SELECT * { ?s ?p ?o }", false)]
    [InlineData("", false)]
    public void Updates_are_told_from_queries(string text, bool expected) =>
        Assert.Equal(expected, QueryWorkbench.IsUpdate(text));

    [Fact]
    public async Task A_select_becomes_a_table_in_variable_order()
    {
        var store = new FakeStore { Result = new QueryResult(["b", "a"], [new Dictionary<string, string?> { ["a"] = "1", ["b"] = null }]) };
        var result = await new QueryWorkbench(store).RunAsync("SELECT ?b ?a {}");
        Assert.Equal(WorkbenchResultKind.Table, result.Kind);
        Assert.Equal(["b", "a"], result.Columns);
        Assert.Equal(["", "1"], result.Rows.Single());
        Assert.Equal("1 row(s).", result.Message);
    }

    [Fact]
    public async Task An_ask_and_an_update_are_reported()
    {
        var store = new FakeStore { Result = new QueryResult([], [], true) };
        var workbench = new QueryWorkbench(store);
        Assert.Equal("true", (await workbench.RunAsync("ASK {}")).Message);
        Assert.Equal(WorkbenchResultKind.Update, (await workbench.RunAsync("CLEAR ALL")).Kind);
        Assert.Equal("CLEAR ALL", store.LastUpdate);
    }

    [Fact]
    public async Task Store_errors_and_empty_text_come_back_as_results()
    {
        var failing = await new QueryWorkbench(new FakeStore { Failure = new StoreException("boom") }).RunAsync("SELECT * {}");
        Assert.Equal(WorkbenchResultKind.Error, failing.Kind);
        Assert.Equal("boom", failing.Message);
        Assert.Equal(WorkbenchResultKind.Error, (await new QueryWorkbench(new FakeStore()).RunAsync("  ")).Kind);
    }

    [Fact]
    public async Task The_view_model_runs_the_text_keeps_history_and_reports_status()
    {
        var store = new FakeStore { Result = new QueryResult(["x"], [new Dictionary<string, string?> { ["x"] = "v" }]) };
        var changed = new List<string?>();
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(store), ConnectionProfile.LocalFuseki) { QueryText = "SELECT ?x {}" };
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await model.RunAsync();
        await model.RunAsync();

        Assert.Equal(WorkbenchResultKind.Table, model.Result!.Kind);
        Assert.StartsWith("1 row(s).", model.Status, StringComparison.Ordinal);
        Assert.Equal(["SELECT ?x {}"], model.History);
        Assert.False(model.IsRunning);
        Assert.Contains(nameof(WorkbenchViewModel.Result), changed);
    }

    [Fact]
    public async Task The_view_model_shows_errors_and_does_not_record_them()
    {
        var model = new WorkbenchViewModel(_ => new QueryWorkbench(new FakeStore { Failure = new StoreException("down") }), ConnectionProfile.LocalFuseki);
        await model.RunAsync();
        Assert.Equal("Error: down", model.Status);
        Assert.Empty(model.History);
    }

    [Fact]
    public async Task An_aggregate_failure_is_returned_as_an_error_and_not_thrown()
    {
        var store = new FakeStore { Failure = new AggregateException(new InvalidDataException("Name or service not known")) };
        var result = await new QueryWorkbench(store).RunAsync("SELECT * {}");
        Assert.Equal(WorkbenchResultKind.Error, result.Kind);
        Assert.Contains("Name or service not known", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_timeout_is_not_reported_as_a_cancel()
    {
        // An HTTP timeout surfaces as a TaskCanceledException while the caller's token is untouched.
        var store = new FakeStore { Failure = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout") };

        var result = await new QueryWorkbench(store).RunAsync("SELECT * WHERE { ?s ?p ?o }");

        Assert.Equal(WorkbenchResultKind.Error, result.Kind);
        Assert.Equal("The store did not answer in time.", result.Message);
    }

    [Fact]
    public async Task A_cancel_by_the_caller_is_still_reported_as_a_cancel()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var store = new FakeStore { Failure = new OperationCanceledException(source.Token) };

        var result = await new QueryWorkbench(store).RunAsync("SELECT * WHERE { ?s ?p ?o }", source.Token);

        Assert.Equal("Cancelled.", result.Message);
    }

    private sealed class FakeStore : IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public QueryResult Result { get; set; } = QueryResult.Empty;

        public Exception? Failure { get; set; }

        public string? LastUpdate { get; private set; }

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            Failure is null ? Task.FromResult(Result) : Task.FromException<QueryResult>(Failure);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
        {
            LastUpdate = sparqlUpdate;
            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }
}
