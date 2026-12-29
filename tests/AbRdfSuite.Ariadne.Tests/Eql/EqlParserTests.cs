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
    public void Values_keep_their_markup_and_quotes_in_the_tree()
    {
        var create = Assert.IsType<EqlCreateEntity>(EqlParser.ParseStatement("CREATE ENTITY Person (name 'a<b & c');"));
        Assert.Equal(new EqlAttributeValue("name", "'a<b & c'"), Assert.Single(create.Attributes));
    }

    [Fact]
    public void Statement_may_omit_the_semicolon_for_transactions_and_must_have_it_otherwise()
    {
        Assert.IsType<EqlEndTransaction>(EqlParser.ParseStatement("END TRANSACTION;"));
        Assert.Equal("http://example.org/g", Assert.IsType<EqlBeginTransaction>(EqlParser.ParseStatement("begin transaction in http://example.org/g;")).Url);
        Assert.Throws<EqlSyntaxException>(() => EqlParser.ParseStatement("LIST ALL_ENTITY_TYPES"));
    }

    [Fact]
    public void Errors_carry_the_token_line_and_column()
    {
        var error = Assert.Throws<EqlSyntaxException>(() => EqlParser.ParseStatement("CREATE ENTITY_TYPE Person\n  (name BLOB);"));
        Assert.Equal("BLOB", error.Token);
        Assert.Equal(2, error.Line);
        Assert.Equal(9, error.Column);
        Assert.Contains("unexpected ID", error.Message, StringComparison.Ordinal);
        var unknown = Assert.Throws<EqlSyntaxException>(() => EqlParser.ParseStatement("FROBNICATE Person;"));
        Assert.Equal((1, 1), (unknown.Line, unknown.Column));
        var bad = Assert.Throws<EqlSyntaxException>(() => EqlParser.ParseStatement("SELECT name FROM Person WHERE age ? 3;"));
        Assert.Equal("?", bad.Token);
    }

    [Fact]
    public void Decimal_literals_parse()
    {
        Assert.Equal("1.65", Assert.IsType<EqlCreateEntity>(EqlParser.ParseStatement("CREATE ENTITY P (height 1.65);")).Attributes[0].Value);
        Assert.Equal("-3", Assert.IsType<EqlCreateEntity>(EqlParser.ParseStatement("CREATE ENTITY P (n -3);")).Attributes[0].Value);
    }

    [Fact]
    public void Chained_queries_each_keep_their_own_queryas_and_filters()
    {
        var search = Assert.IsType<EqlSearch>(EqlParser.ParseStatement("SELECT a FROM P WHERE b = 1 QUERYAS x, SELECT c FROM Q WHERE d IN (1, 2);"));
        Assert.Equal(2, search.Queries.Count);
        Assert.Equal("x", search.Queries[0].QueryAs);
        Assert.Null(search.Queries[1].QueryAs);
        Assert.Equal(["1", "2"], Assert.IsType<EqlTabularQuery>(search.Queries[1]).Where!.Filters[0].Values);
    }

    [Fact]
    public void Several_network_links_belong_to_one_where()
    {
        var search = Assert.IsType<EqlSearch>(EqlParser.ParseStatement("SELECT NETWORK IN http://example.org/g FROM Person p, Company c, Person q WHERE * LINKFROM DIRECTIONAL_LINK p TO c = worksfor AND LINKFROM NON_DIRECTIONAL_LINK p TO q = knows AND LINKFROM ELASTIC_LINK p TO q WITHIN 2 HOPS;"));
        var query = Assert.IsType<EqlNetworkQuery>(Assert.Single(search.Queries));
        Assert.Equal([EqlLinkKind.Directional, EqlLinkKind.NonDirectional, EqlLinkKind.Elastic], query.Where!.Links.Select(l => l.Kind));
        Assert.Equal(3, query.EntityTypes.Count);
        Assert.Equal("2", query.Where.Links[2].MaxHops);
    }

    [Fact]
    public void Link_type_amendments_are_grouped_and_mix_with_other_commands()
    {
        var alter = Assert.IsType<EqlAlterLinkType>(EqlParser.ParseStatement("ALTER LINK_TYPE knows RENAMETO likes, ADDDOMAIN A, ADDRANGE B, MODIFY_DIRECTIONALITY NON_DIRECTIONAL;"));
        Assert.Equal([typeof(EqlRenameLinkType), typeof(EqlAmendDomainRange), typeof(EqlModifyDirectionality)], alter.Changes.Select(c => c.GetType()));
        Assert.Equal(2, Assert.IsType<EqlAmendDomainRange>(alter.Changes[1]).Items.Count);
    }

    [Fact]
    public void Not_variants_are_negated_filters()
    {
        var like = Assert.IsType<EqlTabularQuery>(Assert.IsType<EqlSearch>(EqlParser.ParseStatement("SELECT a FROM P WHERE b NOT LIKE 'x';")).Queries[0]).Where!.Filters[0];
        Assert.Equal((EqlOperator.Like, true), (like.Operator, like.Negated));
        var list = Assert.IsType<EqlTabularQuery>(Assert.IsType<EqlSearch>(EqlParser.ParseStatement("SELECT a FROM P WHERE b NOT IN (1);")).Queries[0]).Where!.Filters[0];
        Assert.Equal((EqlOperator.In, true), (list.Operator, list.Negated));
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
