using System.Xml.Linq;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Eql;

public sealed class EqlParserTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private int _uid;

    public void Dispose() => _store.Dispose();

    [Fact]
    public void Output_is_well_formed_xml_and_escapes_markup_in_values()
    {
        var xml = EqlParser.Parse("CREATE ENTITY Person (name 'a<b & c');");
        var document = XDocument.Parse(xml);
        Assert.Equal("'a<b & c'", (string?)document.Descendants("EntityAttribute").Single().Attribute("value"));
    }

    [Fact]
    public void Statement_may_omit_the_semicolon_for_transactions_and_must_have_it_otherwise()
    {
        Assert.Contains("EndTransaction", EqlParser.Parse("END TRANSACTION;"), StringComparison.Ordinal);
        Assert.Contains("BeginTransaction", EqlParser.Parse("begin transaction in http://example.org/g;"), StringComparison.Ordinal);
        Assert.Throws<EqlSyntaxException>(() => EqlParser.Parse("LIST ALL_ENTITY_TYPES"));
    }

    [Fact]
    public void Errors_carry_the_token_line_and_column()
    {
        var error = Assert.Throws<EqlSyntaxException>(() => EqlParser.Parse("CREATE ENTITY_TYPE Person\n  (name BLOB);"));
        Assert.Equal("BLOB", error.Token);
        Assert.Equal(2, error.Line);
        Assert.Equal(9, error.Column);
        Assert.Contains("unexpected ID", error.Message, StringComparison.Ordinal);
        var unknown = Assert.Throws<EqlSyntaxException>(() => EqlParser.Parse("FROBNICATE Person;"));
        Assert.Equal((1, 1), (unknown.Line, unknown.Column));
        var bad = Assert.Throws<EqlSyntaxException>(() => EqlParser.Parse("SELECT name FROM Person WHERE age ? 3;"));
        Assert.Equal("?", bad.Token);
    }

    [Fact]
    public void Decimal_literals_parse()
    {
        Assert.Contains("value=\"1.65\"", EqlParser.Parse("CREATE ENTITY P (height 1.65);"), StringComparison.Ordinal);
        Assert.Contains("value=\"-3\"", EqlParser.Parse("CREATE ENTITY P (n -3);"), StringComparison.Ordinal);
    }

    [Fact]
    public void Chained_queries_are_each_wrapped_and_keep_their_own_queryas_and_filters()
    {
        var xml = EqlParser.Parse("SELECT a FROM P WHERE b = 1 QUERYAS x, SELECT c FROM Q WHERE d IN (1, 2);");
        var queries = XDocument.Parse(xml).Root!.Elements("SearchQuery").ToList();
        Assert.Equal(2, queries.Count);
        Assert.Equal("%x", (string?)queries[0].Attribute("queryAs"));
        Assert.Null(queries[1].Attribute("queryAs"));
        Assert.Equal(2, queries[1].Descendants("Value").Count());
    }

    [Fact]
    public void Several_network_links_share_one_links_element()
    {
        var xml = EqlParser.Parse("SELECT NETWORK IN http://example.org/g FROM Person p, Company c, Person q WHERE * LINKFROM DIRECTIONAL_LINK p TO c = worksfor AND LINKFROM NON_DIRECTIONAL_LINK p TO q = knows AND LINKFROM ELASTIC_LINK p TO q WITHIN 2 HOPS;");
        var links = XDocument.Parse(xml).Descendants("Links").Single();
        Assert.Equal(["FixedLink", "FixedLink", "ElasticLink"], links.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(3, XDocument.Parse(xml).Descendants("EntityType").Count());
    }

    [Fact]
    public void Link_type_amendments_are_grouped_and_mix_with_other_commands()
    {
        var xml = EqlParser.Parse("ALTER LINK_TYPE knows RENAMETO likes, ADDDOMAIN A, ADDRANGE B, MODIFY_DIRECTIONALITY NON_DIRECTIONAL;");
        var alter = XDocument.Parse(xml).Descendants("AlterLinkType").Single();
        Assert.Equal(["LinkTypeUrl", "RenameTo", "Amendments", "ModifyDirectionality"], alter.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(2, alter.Element("Amendments")!.Elements().Count());
    }

    [Fact]
    public void Not_variants_are_written_as_in_the_legacy_parser()
    {
        Assert.Contains("<Operator>NOT LIKE</Operator>", EqlParser.Parse("SELECT a FROM P WHERE b NOT LIKE 'x';"), StringComparison.Ordinal);
        Assert.Contains("<Not>NOT</Not> <Operator>IN</Operator>", EqlParser.Parse("SELECT a FROM P WHERE b NOT IN (1);"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Eql_runs_end_to_end_through_a_session()
    {
        var session = new AriadneSession(_store, new EqlTranslator(), newUid: () => "e" + ++_uid, defaultNamespace: Ns);
        var output = await session.ExecuteEqlAsync("""
            CREATE ENTITY_TYPE Person (name STRING, age INTEGER);
            CREATE DIRECTIONAL_LINK_TYPE parentOf LINKFROM Person, LINKTO Person;
            CREATE ENTITY Person (name 'Ann', age 40);
            CREATE ENTITY Person (name 'Bob', age 12);
            CREATE LINK parentOf LINKFROM e1, LINKTO e2;
            SELECT name, age FROM Person WHERE age > 18;
            SELECT name FROM Person WHERE name NOT = 'Ann';
            SELECT name FROM Person WHERE age NOT IN (12);
            SELECT name FROM Person WHERE age BETWEEN 10 AND 20;
            DESCRIBE LINK_TYPE parentOf;
            LIST ALL_ENTITY_TYPES;
            """);
        var results = XDocument.Parse(output).Root!.Elements().ToList();
        Assert.Equal("Person added", results[0].Value);
        Assert.Equal("parentOf added", results[1].Value);
        Assert.Equal(Ns + "e1", results[2].Element("UID")!.Value);
        Assert.Equal("link parentOf added UID e1 and UID e2", results[4].Value);

        string Names(XElement search) => string.Join(",", search.Descendants("Result").Where(r => (string?)r.Attribute("name") == "name").Select(r => (string?)r.Attribute("value")).Order(StringComparer.Ordinal));
        Assert.Equal("Ann", Names(results[5]));
        Assert.Equal("Bob", Names(results[6]));
        Assert.Equal("Ann", Names(results[7]));
        Assert.Equal("Bob", Names(results[8]));
        Assert.Contains("parentOf", results[9].ToString(), StringComparison.Ordinal);
        Assert.Contains(Ns + "Person", results[10].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Eql_transaction_is_committed_at_end()
    {
        var session = new AriadneSession(_store, new EqlTranslator(), newUid: () => "e" + ++_uid, defaultNamespace: Ns);
        await session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (name STRING);");
        var before = _store.Updates.Count;
        await session.ExecuteEqlAsync("BEGIN TRANSACTION IN http://example.org/g; CREATE ENTITY Person (name 'A'); CREATE ENTITY Person (name 'B');");
        Assert.Equal(before, _store.Updates.Count);
        await session.ExecuteEqlAsync("END TRANSACTION;");
        Assert.Equal(before + 1, _store.Updates.Count);
    }
}
