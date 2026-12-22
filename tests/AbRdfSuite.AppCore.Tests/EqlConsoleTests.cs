using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class EqlConsoleTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector store = new();

    public void Dispose() => store.Dispose();

    private EqlConsole Open() => new(store, Ns);

    [Fact]
    public void Statements_are_split_with_their_positions_and_quotes_are_respected()
    {
        var parts = EqlConsole.SplitWithPositions("LIST ALL_ENTITY_TYPES;\n  CREATE ENTITY P (name 'a;b');\n\n\nDESCRIBE LINK_TYPE x;  ");
        Assert.Equal(["LIST ALL_ENTITY_TYPES;", "CREATE ENTITY P (name 'a;b');", "DESCRIBE LINK_TYPE x;"], parts.Select(p => p.Text));
        Assert.Equal([(1, 1), (2, 3), (5, 1)], parts.Select(p => (p.Line, p.Column)));
    }

    [Fact]
    public async Task A_script_runs_statement_by_statement_with_tables_messages_and_the_sparql_sent()
    {
        var console = Open();

        var outcomes = await console.RunAsync("""
            CREATE ENTITY_TYPE Person (name STRING, age INTEGER);
            CREATE ENTITY Person (name 'Ann', age 40);
            CREATE ENTITY Person (name 'Bob', age 12);
            SELECT name, age FROM Person WHERE age > 18;
            DESCRIBE ENTITY_TYPE Person;
            """);

        Assert.Equal(5, outcomes.Count);
        Assert.Equal(EqlOutcomeKind.Message, outcomes[0].Kind);
        Assert.Equal("Person added", outcomes[0].Message);
        Assert.StartsWith("Entity ", outcomes[1].Message, StringComparison.Ordinal);
        var table = outcomes[3];
        Assert.Equal(EqlOutcomeKind.Table, table.Kind);
        Assert.Equal(["name", "age"], table.Columns);
        Assert.Equal(["Ann", "40"], table.Rows.Single());
        Assert.Contains(table.Sparql, s => s.Contains("SELECT", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(outcomes[0].Sparql, s => s.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(EqlOutcomeKind.Description, outcomes[4].Kind);
        Assert.Contains("Person", outcomes[4].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_syntax_error_stops_the_script_and_is_positioned_in_the_whole_script()
    {
        var console = Open();

        var outcomes = await console.RunAsync("LIST ALL_ENTITY_TYPES;\n\nCREATE ENTITY_TYPE Person\n  (name BLOB);\nLIST ALL_LINK_TYPES;");

        Assert.Equal(2, outcomes.Count);
        var error = outcomes[1];
        Assert.Equal(EqlOutcomeKind.Error, error.Kind);
        Assert.Equal(4, error.Diagnostic!.Line);
        Assert.Equal(9, error.Diagnostic.Column);
    }

    [Fact]
    public async Task A_failed_statement_such_as_a_missing_type_is_an_error_outcome()
    {
        var outcomes = await Open().RunAsync("DESCRIBE ENTITY_TYPE Nothing;");
        Assert.Equal(EqlOutcomeKind.Error, outcomes.Single().Kind);
        Assert.Contains("does not exist", outcomes.Single().Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_reports_every_bad_statement_without_running_anything()
    {
        var console = Open();
        var problems = console.Check("LIST ALL_ENTITY_TYPES;\nFROBNICATE x;\nSELECT a FROM P WHERE b ? 1;");
        Assert.Equal([2, 3], problems.Select(p => p.Line));
        Assert.Equal(0, store.TripleCount);
    }

    [Fact]
    public async Task A_transaction_can_span_runs_and_nothing_is_written_until_it_ends()
    {
        var console = Open();
        await console.RunAsync("CREATE ENTITY_TYPE Thing (label STRING);");
        var before = store.Updates.Count;

        await console.RunAsync("BEGIN TRANSACTION IN http://example.org/g; CREATE ENTITY Thing (label 'A');");
        Assert.True(console.InTransaction);
        Assert.Equal(before, store.Updates.Count);

        await console.RunAsync("END TRANSACTION;");
        Assert.False(console.InTransaction);
        Assert.Equal(before + 1, store.Updates.Count);
        var rows = (await console.RunAsync("SELECT label FROM Thing;")).Single();
        Assert.Equal(["A"], rows.Rows.Single());
    }

    [Fact]
    public async Task The_view_model_shows_results_sparql_and_problems_and_can_select_a_statement()
    {
        var model = new EqlConsoleViewModel(Open())
        {
            Script = "CREATE ENTITY_TYPE Person (name STRING);\nCREATE ENTITY Person (name 'Ann');\nSELECT name FROM Person;",
        };

        await model.RunAsync();

        Assert.Equal(3, model.Outcomes.Count);
        Assert.Equal("3 statement(s) run.", model.Status);
        Assert.Equal(model.Outcomes[2], model.Selected);
        Assert.Contains("SELECT", model.GeneratedSparql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("INSERT", model.GeneratedSparql, StringComparison.OrdinalIgnoreCase);
        model.Selected = model.Outcomes[0];
        Assert.Contains("INSERT", model.GeneratedSparql, StringComparison.OrdinalIgnoreCase);

        model.Script = "SELECT FROM;";
        await model.RunAsync();
        Assert.Single(model.Problems);
        Assert.StartsWith("Stopped at an error", model.Status, StringComparison.Ordinal);
        Assert.False(model.IsRunning);
    }
}
