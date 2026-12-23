using System.Xml.Linq;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Eql;

/// <summary>
/// Compares the two ways of running EQL (ADR 0009): the legacy one through XML (<see cref="AriadneXmlExecutor"/>) and the direct one
/// from the syntax tree (<see cref="EqlExecutor"/>). Each statement runs on its own fresh in-memory store by each path; the SPARQL
/// that reaches the store, and the answer, must be identical, statement by statement.
/// </summary>
public sealed class EqlDirectPathTests
{
    private const string Ns = "http://example.org/direct#";

    /// <summary>A script that builds a small network and exercises every kind of statement and search.</summary>
    private const string RichScript = """
        CREATE ENTITY_TYPE Person (name STRING, age INTEGER, born DATETIME, height DECIMAL, active BOOLEAN);
        CREATE ENTITY_TYPE Company (title STRING, founded INTEGER);
        CREATE ENTITY_TYPE Employee AS SUBCLASSOF Person (salary DOUBLE);
        CREATE ENTITY_TYPE http://example.org/other#Gadget (label STRING);
        CREATE DIRECTIONAL_LINK_TYPE worksFor LINKFROM Person, LINKTO Company;
        CREATE NON_DIRECTIONAL_LINK_TYPE knows LINKFROM Person, LINKTO Person;
        CREATE DIRECTIONAL_LINK_TYPE employs AS SUBPROPERTYOF worksFor LINKFROM Company, LINKTO Person;
        CREATE ENTITY Person (name 'Ann', age 40, height 1.65, active true);
        CREATE ENTITY Person (name 'Bob', age 12);
        CREATE ENTITY Person (name 'Cy;ril', age 77) QUERYAS %p;
        CREATE ENTITY Company (title 'Acme', founded 1999);
        CREATE ENTITY Company (title 'Globex', founded 2005);
        CREATE ENTITY Employee (name 'Dee', age 33, salary 1.5);
        CREATE ENTITY Person (nosuch 'x');
        CREATE LINK worksFor LINKFROM e1, LINKTO e4;
        CREATE LINK worksFor LINKFROM e2, LINKTO e5;
        CREATE LINK knows LINKFROM e1, LINKTO e2;
        CREATE LINK knows LINKFROM e1, LINKTO e2;
        CREATE LINK knows LINKFROM e3, LINKTO e9;
        CREATE LINK knows LINKFROM %a.UID, LINKTO e2;
        DELETE LINK knows LINKFROM e3, LINKTO e9;
        UPDATE LINK knows LINKFROM e1, LINKTO e2, NEW_LINKFROM e1, NEW_LINKTO e3, NEW_LINKNAME knows;
        UPDATE ENTITY Person SET (age 41) WHERE name = 'Ann';
        DELETE ENTITY Person WHERE name = 'Bob';
        SELECT name, age FROM Person;
        SELECT * FROM Person;
        SELECT * FROM Person WHERE *;
        SELECT name FROM Person WHERE age > 18;
        SELECT name FROM Person WHERE age < 40;
        SELECT name FROM Person WHERE age NOT > 40;
        SELECT name FROM Person WHERE age NOT < 40;
        SELECT name FROM Person WHERE name = 'Ann';
        SELECT name FROM Person WHERE name NOT = 'Ann';
        SELECT name FROM Person WHERE name LIKE 'A';
        SELECT name FROM Person WHERE name NOT LIKE 'A';
        SELECT name FROM Person WHERE age BETWEEN 10 AND 50;
        SELECT name FROM Person WHERE age IN (12, 40);
        SELECT name FROM Person WHERE age NOT IN (12, 40);
        SELECT name FROM Person WHERE age NOT NOT IN (12, 40);
        SELECT name FROM Person WHERE name SOUNDSLIKE 'An';
        SELECT name FROM Person WHERE name NOT SOUNDSLIKE 'An';
        SELECT name FROM Person WHERE age > 18, name LIKE 'e';
        SELECT p.name, p.age FROM Person WHERE p.age > 18;
        SELECT name, age FROM Person WHERE age > 1 QUERYAS %adults, SELECT title FROM Company WHERE founded < 2000;
        SELECT title, founded FROM Company WHERE founded BETWEEN 2000 AND 2010 QUERYAS q2;
        SELECT label FROM http://example.org/other#Gadget;
        SELECT name FROM Nothing;
        SELECT NETWORK IN http://example.org/direct# FROM Person a, Company c WHERE name = 'Ann' LINKFROM DIRECTIONAL_LINK a TO c = worksFor;
        SELECT NETWORK IN http://example.org/direct# FROM Person a, Person b WHERE * LINKFROM NON_DIRECTIONAL_LINK a TO b = knows;
        SELECT NETWORK IN http://example.org/direct FROM Person a, Company c WHERE * LINKFROM ELASTIC_LINK a TO c WITHIN 3 HOPS;
        SELECT NETWORK IN http://example.org/direct# FROM Person, Company WHERE age > 30, title = 'Acme';
        SELECT NETWORK IN http://example.org/direct# FROM Person a, Company c, Person b WHERE a.age > 30, c.title LIKE 'A' LINKFROM DIRECTIONAL_LINK a TO c = worksFor AND LINKFROM NON_DIRECTIONAL_LINK a TO b = knows;
        SELECT NETWORK IN http://example.org/direct# FROM Person a, Company c WHERE a.nosuch = 1 LINKFROM ELASTIC_LINK a TO c WITHIN 2 HOPS;
        DESCRIBE ENTITY_TYPE Person;
        DESCRIBE ENTITY_TYPE Nothing;
        DESCRIBE ATTRIBUTE name;
        DESCRIBE ATTRIBUTE nosuch;
        DESCRIBE LINK_TYPE worksFor;
        DESCRIBE LINK_TYPE nothing;
        LIST ALL_ENTITY_TYPES;
        LIST ALL_LINK_TYPES;
        ALTER ENTITY_TYPE Person ADDATTRIBUTES (nick STRING, score FLOAT), DROPATTRIBUTES (height DECIMAL);
        ALTER ENTITY_TYPE Person MODIFYATTRIBUTES (nick RENAMETO nickname, score ATTRIBUTEDATATYPECHANGE DOUBLE);
        ALTER ENTITY_TYPE Company RENAMETO Firm;
        ALTER ENTITY_TYPE Nothing RENAMETO Anything;
        ALTER LINK_TYPE knows RENAMETO friendOf, MODIFY_DIRECTIONALITY DIRECTIONAL;
        ALTER LINK_TYPE worksFor MODIFY_DIRECTIONALITY NON_DIRECTIONAL;
        ALTER LINK_TYPE friendOf ADDDOMAIN Employee, ADDRANGE Employee, DROPDOMAIN Person, DROPRANGE Person;
        ALTER LINK_TYPE friendOf ADDDOMAIN Firm, RENAMETO pal, ADDRANGE Firm;
        DELETE LINK_TYPE pal;
        DELETE LINK_TYPE pal;
        DELETE ENTITY_TYPE Employee;
        DELETE ENTITY_TYPE Employee;
        BEGIN TRANSACTION IN http://example.org/g;
        CREATE ENTITY Person (name 'Eve', age 22);
        CREATE ENTITY Person (name 'Fay', age 23);
        BEGIN TRANSACTION IN http://example.org/g;
        END TRANSACTION;
        END TRANSACTION;
        SELECT name FROM Person WHERE age < 30;
        """;

    private static string XmlOf(string statement) => EqlParser.Parse(statement);

    [Fact]
    public async Task The_golden_script_sends_the_same_sparql_and_answers_the_same_by_both_paths()
    {
        var statements = GoldenEqlTests.ValidStatements().SelectMany(EqlStatements.Split).ToList();
        Assert.True(statements.Count >= 40);
        await AssertSamePathsAsync(statements);
    }

    [Fact]
    public async Task A_rich_script_sends_the_same_sparql_and_answers_the_same_by_both_paths()
    {
        var statements = EqlStatements.Split(RichScript);
        Assert.True(statements.Count > 70);
        var compared = await AssertSamePathsAsync(statements);
        Assert.True(compared.Sparql > 150, $"Only {compared.Sparql} queries and updates were compared");
        Assert.True(compared.Answered > 50, $"Only {compared.Answered} statements answered");
    }

    [Fact]
    public async Task A_session_runs_a_translator_without_a_compiler_through_xml_and_gives_the_same_output()
    {
        var statements = EqlStatements.Split(RichScript);
        using var directStore = new InMemoryStoreConnector();
        using var xmlStore = new InMemoryStoreConnector();
        var direct = new RecordingConnector(directStore);
        var viaXml = new RecordingConnector(xmlStore);
        var uidA = 0;
        var uidB = 0;
        var directSession = new AriadneSession(direct, new EqlTranslator(), newUid: () => "e" + ++uidA, defaultNamespace: Ns);
        var xmlSession = new AriadneSession(viaXml, new XmlOnlyTranslator(), newUid: () => "e" + ++uidB, defaultNamespace: Ns);

        foreach (var statement in statements)
        {
            var a = await RunAsync(directSession, statement);
            var b = await RunAsync(xmlSession, statement);
            Assert.True(b == a, $"{statement}{Environment.NewLine}XML path:    {b}{Environment.NewLine}direct path: {a}");
        }

        Assert.Equal(viaXml.Sent.Order(StringComparer.Ordinal), direct.Sent.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Describe_attribute_finds_an_attribute_by_its_bare_name_in_the_session_namespace()
    {
        foreach (var translator in new IEqlTranslator[] { new EqlTranslator(), new XmlOnlyTranslator() })
        {
            using var store = new InMemoryStoreConnector();
            var session = new AriadneSession(store, translator, defaultNamespace: Ns);
            await session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (nickname STRING);");
            var answer = await session.ExecuteEqlAsync("DESCRIBE ATTRIBUTE nickname;");
            Assert.Contains("<AttributeName>nickname</AttributeName>", answer);
            Assert.Contains(Ns, answer);
        }
    }

    [Fact]
    public async Task A_syntax_error_anywhere_in_a_script_stops_it_before_any_statement_runs()
    {
        using var store = new InMemoryStoreConnector();
        var recorder = new RecordingConnector(store);
        var session = new AriadneSession(recorder, new EqlTranslator(), defaultNamespace: Ns);
        await Assert.ThrowsAsync<EqlSyntaxException>(() => session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (name STRING); FROBNICATE;"));
        Assert.Empty(recorder.Sent);
    }

    [Fact]
    public async Task EqlExecutor_refuses_transaction_statements()
    {
        using var store = new InMemoryStoreConnector();
        var executor = new EqlExecutor(store, defaultNamespace: Ns);
        await Assert.ThrowsAsync<ArgumentException>(() => executor.ExecuteAsync(EqlParser.ParseStatement("END TRANSACTION;")));
    }

    [Fact]
    public void The_syntax_tree_keeps_what_was_written()
    {
        var search = Assert.IsType<EqlSearch>(EqlParser.ParseStatement("SELECT ns@p.name, q.age FROM Person WHERE p.age NOT IN (1, 2), name = 'x' QUERYAS %out;"));
        var query = Assert.IsType<EqlTabularQuery>(Assert.Single(search.Queries));
        Assert.Equal("out", query.QueryAs);
        Assert.Equal([new EqlSelectedColumn("name", "p", "ns"), new EqlSelectedColumn("age", "q", null)], query.Attributes);
        var filters = query.Where!.Filters;
        Assert.Equal(new EqlFilter("p", "age", EqlOperator.In, true, ["1", "2"]), filters[0], new FilterComparer());
        Assert.Equal(["'x'"], filters[1].Values);

        var alter = Assert.IsType<EqlAlterLinkType>(EqlParser.ParseStatement("ALTER LINK_TYPE knows ADDDOMAIN A, DROPRANGE B, RENAMETO c;"));
        Assert.Equal(2, alter.Changes.Count);
        Assert.Equal([new EqlDomainRangeItem(EqlDomainRangeAction.AddDomain, "A"), new EqlDomainRangeItem(EqlDomainRangeAction.DropRange, "B")], Assert.IsType<EqlAmendDomainRange>(alter.Changes[0]).Items);
    }

    private static async Task<(int Sparql, int Answered)> AssertSamePathsAsync(IReadOnlyList<string> statements)
    {
        var sparql = 0;
        var answered = 0;
        using var xmlInner = new InMemoryStoreConnector();
        using var directInner = new InMemoryStoreConnector();
        var viaXml = new RecordingConnector(new SyntaxCheckingConnector(xmlInner));
        var direct = new RecordingConnector(new SyntaxCheckingConnector(directInner));
        var xmlUid = 0;
        var directUid = 0;
        var xmlExecutor = new AriadneXmlExecutor(viaXml, newUid: () => "e" + ++xmlUid, defaultNamespace: Ns);
        var directExecutor = new EqlExecutor(direct, newUid: () => "e" + ++directUid, defaultNamespace: Ns);

        foreach (var statement in statements)
        {
            string expected;
            string actual;
            var parsed = EqlParser.ParseStatement(statement);
            try
            {
                var xml = XmlOf(statement);
                if (parsed is EqlBeginTransaction or EqlEndTransaction)
                {
                    // Transactions belong to the session; the session test covers them.
                    continue;
                }

                expected = Describe(await xmlExecutor.ExecuteAsync(xml));
            }
            catch (Exception ex) when (ex is not EqlSyntaxException)
            {
                expected = ErrorOf(ex);
            }

            try
            {
                actual = Describe(await directExecutor.ExecuteAsync(parsed));
            }
            catch (Exception ex)
            {
                actual = ErrorOf(ex);
            }

            Assert.True(expected == actual, $"{statement}{Environment.NewLine}XML path:    {expected}{Environment.NewLine}direct path: {actual}");

            // Within one statement, work on a type's attributes follows the order a store returns them in, which differs between
            // stores of the same kind, so compare what each statement sent without regard to order.
            var sentByXml = viaXml.Sent.Skip(sparql).Order(StringComparer.Ordinal).ToList();
            var sentByTree = direct.Sent.Skip(sparql).Order(StringComparer.Ordinal).ToList();
            Assert.True(sentByXml.SequenceEqual(sentByTree), $"{statement}{Environment.NewLine}{FirstDifference(sentByXml, sentByTree)}");
            Assert.Equal(viaXml.Sent.Count, direct.Sent.Count);
            sparql = viaXml.Sent.Count;
            if (!expected.StartsWith("ERROR", StringComparison.Ordinal))
            {
                answered++;
            }
        }

        return (sparql, answered);
    }

    private static string FirstDifference(List<string> xml, List<string> direct)
    {
        for (var i = 0; i < Math.Max(xml.Count, direct.Count); i++)
        {
            var a = i < xml.Count ? xml[i] : "(nothing)";
            var b = i < direct.Count ? direct[i] : "(nothing)";
            if (a != b)
            {
                return $"Message {i}{Environment.NewLine}XML path:    {a}{Environment.NewLine}direct path: {b}";
            }
        }

        return "no difference";
    }

    private static string Describe(IReadOnlyList<XElement> results) => string.Join("\n", results.Select(r => Normalize(r).ToString(SaveOptions.DisableFormatting)));

    /// <summary>Puts the rows of a search in a fixed order: a SELECT without ORDER BY may return them in any order.</summary>
    private static XElement Normalize(XElement result)
    {
        var copy = new XElement(result);
        // The entities of a non-directional match come back in either order, so sort the parts of each network too.
        foreach (var network in copy.DescendantsAndSelf("SearchResult").ToList())
        {
            var parts = network.Elements().OrderBy(c => c.ToString(SaveOptions.DisableFormatting), StringComparer.Ordinal).ToList();
            network.RemoveNodes();
            network.Add(parts);
        }

        foreach (var container in copy.DescendantsAndSelf().Where(e => e.Elements().Any(c => c.Name.LocalName is "TabularResult" or "SearchResult")).ToList())
        {
            var rows = container.Elements().Where(c => c.Name.LocalName is "TabularResult" or "SearchResult").OrderBy(c => c.ToString(SaveOptions.DisableFormatting), StringComparer.Ordinal).ToList();
            foreach (var row in rows)
            {
                row.Remove();
            }

            container.Add(rows);
        }

        return copy;
    }

    private static string ErrorOf(Exception ex) => $"ERROR {ex.GetType().Name}: {ex.Message}";

    private static async Task<string> RunAsync(AriadneSession session, string statement)
    {
        try
        {
            return string.Join("\n", XDocument.Parse(await session.ExecuteEqlAsync(statement)).Root!.Elements().Select(r => Normalize(r).ToString(SaveOptions.DisableFormatting)));
        }
        catch (Exception ex)
        {
            return ErrorOf(ex);
        }
    }

    private sealed class XmlOnlyTranslator : IEqlTranslator
    {
        private readonly EqlTranslator _inner = new();

        public string ToXml(string statement) => _inner.ToXml(statement);
    }

    private sealed class FilterComparer : IEqualityComparer<EqlFilter>
    {
        public bool Equals(EqlFilter? x, EqlFilter? y) =>
            x is not null && y is not null && x.Alias == y.Alias && x.Attribute == y.Attribute && x.Operator == y.Operator && x.Negated == y.Negated && x.Values.SequenceEqual(y.Values);

        public int GetHashCode(EqlFilter obj) => obj.Attribute.GetHashCode(StringComparison.Ordinal);
    }
}
