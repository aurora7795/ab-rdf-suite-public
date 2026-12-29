using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Xml;

/// <summary>QUERYAS and <c>%alias.column</c> in a script (issue 30).</summary>
public sealed class QueryParameterTests
{
    private const string Ns = "http://example.org/direct#";
    private const string Setup = """
        CREATE ENTITY_TYPE Person (name STRING, age INTEGER);
        CREATE ENTITY_TYPE Copy (name STRING);
        CREATE DIRECTIONAL_LINK_TYPE knows LINKFROM Person, LINKTO Person;
        """;

    private sealed class FailingStore(IStoreConnector inner, string failOn) : IStoreConnector
    {
        public Uri? DefaultGraph => inner.DefaultGraph;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            sparqlQuery.Contains(failOn, StringComparison.Ordinal)
                ? Task.FromException<QueryResult>(new StoreException("lost"))
                : inner.QueryAsync(sparqlQuery, cancellationToken);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) => inner.UpdateAsync(sparqlUpdate, cancellationToken);
    }

    private static AriadneSession NewSession(InMemoryStoreConnector store)
    {
        var uid = 0;
        return new AriadneSession(store, new EqlTranslator(), newUid: () => "e" + ++uid, defaultNamespace: Ns);
    }

    private static async Task<string> RunAsync(AriadneSession session, string script) => await session.ExecuteEqlAsync(script);

    private static int Count(string xml, string text) => xml.Split(text).Length - 1;

    [Fact]
    public async Task A_type_with_attributes_can_be_created_inside_a_transaction()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);

        await RunAsync(session, "BEGIN TRANSACTION IN http://example.org/ont#");
        await RunAsync(session, "CREATE ENTITY_TYPE Temp (x STRING);");
        await RunAsync(session, "END TRANSACTION");

        var described = await RunAsync(session, "DESCRIBE ENTITY_TYPE Temp;");
        Assert.Contains("name=\"x\"", described, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_statement_in_a_transaction_leaves_nothing_behind()
    {
        using var store = new InMemoryStoreConnector();
        // The attribute lookup fails after the type itself has already been buffered.
        var session = new AriadneSession(new FailingStore(store, "#broken>"), new EqlTranslator(), defaultNamespace: Ns);

        await RunAsync(session, "BEGIN TRANSACTION IN http://example.org/ont#");
        await Assert.ThrowsAnyAsync<StoreException>(() => RunAsync(session, "CREATE ENTITY_TYPE Bad (broken STRING);"));
        await RunAsync(session, "END TRANSACTION");

        Assert.DoesNotContain("Bad", await RunAsync(session, "LIST ALL_ENTITY_TYPES;"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SELECT name FROM Persn;", "Entity type 'Persn' does not exist. Known types: Person.")]
    [InlineData("select name from person;", "did you mean 'Person'?")]
    public async Task An_unknown_type_in_a_search_is_named(string script, string expected)
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, "CREATE ENTITY_TYPE Person (name STRING);");

        var failure = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(session, script));
        Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_statement_runs_once_per_row_of_the_search_it_names()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, Setup);
        await RunAsync(session, "CREATE ENTITY Person (name 'Ann', age 40); CREATE ENTITY Person (name 'Bob', age 12); CREATE ENTITY Person (name 'Cy', age 77);");

        await RunAsync(session, "BEGIN TRANSACTION IN http://example.org/g; SELECT name FROM Person WHERE age > 18 QUERYAS %adults; CREATE ENTITY Copy (name %adults.name); END TRANSACTION;");

        var copies = await RunAsync(session, "SELECT name FROM Copy;");
        Assert.Equal(2, Count(copies, "<TabularResult>"));
        Assert.Contains("Ann", copies, StringComparison.Ordinal);
        Assert.Contains("Cy", copies, StringComparison.Ordinal);
        Assert.DoesNotContain("Bob", copies, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_created_entity_gives_its_uid_to_later_statements()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, Setup);
        await RunAsync(session, "CREATE ENTITY Person (name 'Ann', age 40);");

        var output = await RunAsync(session, $"CREATE ENTITY Person (name 'Bob', age 12) QUERYAS %b; CREATE LINK knows LINKFROM {Ns}e1, LINKTO %b.UID;");

        Assert.Contains("added", output, StringComparison.Ordinal);
        Assert.DoesNotContain("not added", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_search_with_no_rows_skips_the_statement_and_says_so()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, Setup);

        var output = await RunAsync(session, "SELECT name FROM Person QUERYAS %nobody; CREATE ENTITY Copy (name %nobody.name);");

        Assert.Contains("Skipped: no rows for parameter 'nobody'", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Entity", await RunAsync(session, "SELECT name FROM Copy;"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Too_many_rows_stop_the_statement_with_an_error()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        session.MaxParameterRows = 2;
        await RunAsync(session, Setup);
        await RunAsync(session, "CREATE ENTITY Person (name 'A', age 1); CREATE ENTITY Person (name 'B', age 2); CREATE ENTITY Person (name 'C', age 3);");

        var ex = await Assert.ThrowsAsync<AriadneGeneralException>(() => RunAsync(session, "SELECT name FROM Person QUERYAS %p; CREATE ENTITY Copy (name %p.name);"));

        Assert.Contains("limit is 2", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("TabularResult", await RunAsync(session, "SELECT name FROM Copy;"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_alias_ends_with_its_transaction_and_an_unknown_alias_is_left_as_written()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, Setup);
        await RunAsync(session, "CREATE ENTITY Person (name 'Ann', age 40);");

        await RunAsync(session, "BEGIN TRANSACTION IN http://example.org/g; SELECT name FROM Person QUERYAS %p; END TRANSACTION;");
        var after = await RunAsync(session, "CREATE ENTITY Copy (name %p.name);");

        Assert.Contains("added", after, StringComparison.Ordinal);
        Assert.Contains("%p.name", await RunAsync(session, "SELECT name FROM Copy;"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_aliases_are_joined_row_by_row_and_a_single_row_serves_every_row()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, Setup);
        await RunAsync(session, "CREATE ENTITY Person (name 'Ann', age 40); CREATE ENTITY Person (name 'Bob', age 12);");
        await RunAsync(session, "CREATE ENTITY Person (name 'Zed', age 99);");

        var output = await RunAsync(session, "SELECT * FROM Person WHERE age < 50 QUERYAS %young; SELECT * FROM Person WHERE age > 90 QUERYAS %old; CREATE LINK knows LINKFROM %young.UID, LINKTO %old.UID;");

        Assert.True(Count(output, "added UID") == 2, output);
    }

    [Fact]
    public async Task Aliases_with_different_row_counts_are_not_joined()
    {
        using var store = new InMemoryStoreConnector();
        var session = NewSession(store);
        await RunAsync(session, Setup);
        await RunAsync(session, "CREATE ENTITY Person (name 'A', age 1); CREATE ENTITY Person (name 'B', age 2); CREATE ENTITY Person (name 'C', age 30); CREATE ENTITY Person (name 'D', age 40);");

        var output = await RunAsync(session, "SELECT * FROM Person WHERE age < 10 QUERYAS %x; SELECT name FROM Person WHERE age > 10 QUERYAS %y; SELECT * FROM Person WHERE age > 0 QUERYAS %z; CREATE LINK knows LINKFROM %x.UID, LINKTO %z.UID;");

        Assert.True(output.Contains("cannot be joined row by row", StringComparison.Ordinal), output);
    }
}
