using System.Xml.Linq;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Xml;

/// <summary>The services behind EQL (types, entities, links, searches) and the session's transactions, through EQL scripts.</summary>
public sealed class AriadneSessionTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private int _uid;

    public void Dispose() => _store.Dispose();

    private AriadneSession Session() => new(_store, new EqlTranslator(), newUid: () => "e" + ++_uid, defaultNamespace: Ns);

    private async Task<IReadOnlyList<XElement>> RunAsync(string eql) => [.. XDocument.Parse(await Session().ExecuteEqlAsync(eql)).Root!.Elements()];

    private async Task<string> TextAsync(string eql) => string.Join("|", (await RunAsync(eql)).Select(r => r.Value));

    private async Task SeedAsync() => await RunAsync("CREATE ENTITY_TYPE Person (name STRING, age INTEGER); CREATE DIRECTIONAL_LINK_TYPE parentOf LINKFROM Person, LINKTO Person;");

    [Fact]
    public async Task Creates_entity_and_link_types_and_reports_duplicates()
    {
        Assert.Equal("Person added", await TextAsync("CREATE ENTITY_TYPE Person (name STRING);"));
        Assert.Equal("Person not added - already exists", await TextAsync("CREATE ENTITY_TYPE Person (name STRING);"));
    }

    [Fact]
    public async Task Accepts_a_type_named_by_an_iri_in_another_namespace()
    {
        Assert.Equal("Person added", await TextAsync("CREATE ENTITY_TYPE http://morsedata.com/Person (Firstname STRING);"));
        var described = await RunAsync("DESCRIBE ENTITY_TYPE http://morsedata.com/Person;");
        Assert.Contains("Firstname", described[0].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Creates_entities_and_searches_them()
    {
        await SeedAsync();
        var created = await RunAsync("CREATE ENTITY Person (name 'Ann', age 31);");
        Assert.Equal("Entity e1 added", created[0].Element("Message")!.Value);
        Assert.Equal(Ns + "e1", created[0].Element("UID")!.Value);
        await RunAsync("CREATE ENTITY Person (name 'Bob', age 20);");

        var result = (await RunAsync("SELECT name FROM Person WHERE age > 25 QUERYAS adults;"))[0];
        Assert.Equal("searchResult", (string?)result.Attribute("type"));
        Assert.Contains("adults", (string?)result.Attribute("queryAs"), StringComparison.Ordinal);
        var rows = result.Elements("TabularResult").ToList();
        Assert.Single(rows);
        Assert.Contains(rows[0].Elements("Result"), r => (string?)r.Attribute("value") == "Ann");
    }

    [Fact]
    public async Task Entity_with_unknown_type_or_attribute_reports_a_message()
    {
        await SeedAsync();
        Assert.Contains("does not exist in database", (await RunAsync("CREATE ENTITY Ghost (name 'x');"))[0].Element("Message")!.Value, StringComparison.Ordinal);
        Assert.Contains("'nope' does not exist", (await RunAsync("CREATE ENTITY Person (nope 1);"))[0].Element("Message")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Creates_and_deletes_links_and_reports_duplicates()
    {
        await SeedAsync();
        await RunAsync("CREATE ENTITY Person (name 'A'); CREATE ENTITY Person (name 'B');");
        const string Link = "CREATE LINK parentOf LINKFROM e1, LINKTO e2;";
        Assert.Equal("link parentOf added UID e1 and UID e2", await TextAsync(Link));
        Assert.StartsWith("link not added: link already exists", await TextAsync(Link), StringComparison.Ordinal);
        Assert.Equal("Link Deleted", await TextAsync("DELETE LINK parentOf LINKFROM e1, LINKTO e2;"));
        Assert.Contains("doesn't exist", await TextAsync("CREATE LINK parentOf LINKFROM e1, LINKTO e99;"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Alters_and_deletes_types_and_lists_them()
    {
        await SeedAsync();
        Assert.Equal("Person altered", await TextAsync("ALTER ENTITY_TYPE Person RENAMETO Human, ADDATTRIBUTES (email STRING), MODIFYATTRIBUTES (age RENAMETO years);"));
        Assert.Contains(Ns + "Human", (await RunAsync("LIST ALL_ENTITY_TYPES;"))[0].ToString(), StringComparison.Ordinal);
        var described = (await RunAsync("DESCRIBE ENTITY_TYPE Human;"))[0].ToString();
        Assert.Contains("email", described, StringComparison.Ordinal);
        Assert.Contains("years", described, StringComparison.Ordinal);
        Assert.Equal("Human deleted", await TextAsync("DELETE ENTITY_TYPE Human;"));
        Assert.Equal("Human does not exist", await TextAsync("DELETE ENTITY_TYPE Human;"));
    }

    [Fact]
    public async Task Alter_link_type_applies_the_directionality_change()
    {
        await SeedAsync();
        await RunAsync("ALTER LINK_TYPE parentOf MODIFY_DIRECTIONALITY NON_DIRECTIONAL;");
        Assert.Contains("NonDirectional", (await RunAsync("DESCRIBE LINK_TYPE parentOf;"))[0].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Describes_missing_items_as_messages()
    {
        Assert.Equal("nope doesn't exist", await TextAsync("DESCRIBE LINK_TYPE nope;"));
        Assert.Equal("nope does not exist", await TextAsync("DESCRIBE ATTRIBUTE nope;"));
    }

    [Fact]
    public async Task Delete_without_a_where_clause_is_refused()
    {
        Assert.Contains("needs a Where clause", await TextAsync("DELETE ENTITY Person;"), StringComparison.Ordinal);
    }

    [Fact]
    public void Splits_scripts_outside_quotes()
    {
        Assert.Equal(["a 'x;y';", "b;"], EqlStatements.Split("a 'x;y';\r\n b ; ;"));
    }

    [Fact]
    public async Task Session_buffers_a_transaction_and_commits_it_once()
    {
        await SeedAsync();
        var session = Session();
        var before = _store.Updates.Count;
        var output = await session.ExecuteEqlAsync("BEGIN TRANSACTION IN http://example.org/g; CREATE ENTITY Person (name 'A'); CREATE ENTITY Person (name 'B');");
        Assert.True(session.InTransaction);
        Assert.Equal(before, _store.Updates.Count);

        var triplesBefore = _store.TripleCount;
        var end = await session.ExecuteEqlAsync("END TRANSACTION;");
        Assert.False(session.InTransaction);
        Assert.Equal(before + 1, _store.Updates.Count);
        Assert.Equal(2, XDocument.Parse(output).Root!.Elements().Count());
        Assert.Empty(XDocument.Parse(end).Root!.Elements());
        Assert.True(_store.TripleCount > triplesBefore);
    }

    [Fact]
    public async Task Session_reports_nested_and_unmatched_transaction_commands()
    {
        var session = Session();
        Assert.Contains("No current transaction", await session.ExecuteEqlAsync("END TRANSACTION;"), StringComparison.Ordinal);
        await session.ExecuteEqlAsync("BEGIN TRANSACTION IN http://example.org/g;");
        Assert.Contains("Nested Transactions", await session.ExecuteEqlAsync("BEGIN TRANSACTION IN http://example.org/g;"), StringComparison.Ordinal);
        Assert.True(session.InTransaction);
    }

    [Fact]
    public async Task Eql_text_needs_a_compiler_but_a_parsed_statement_does_not()
    {
        var plain = new AriadneSession(_store, defaultNamespace: Ns);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plain.ExecuteEqlAsync("LIST ALL_ENTITY_TYPES;"));
        var output = await plain.ExecuteAsync(EqlParser.ParseStatement("LIST ALL_ENTITY_TYPES;"));
        Assert.StartsWith("<?xml", output, StringComparison.Ordinal);
        Assert.Contains("encoding=\"utf-8\"", output, StringComparison.Ordinal);
    }
}
