using System.Xml.Linq;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Xml;

public sealed class AriadneXmlTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();
    private int _uid;

    public void Dispose() => _store.Dispose();

    private AriadneXmlExecutor Executor() => new(_store, newUid: () => "e" + ++_uid);

    private async Task<string> RunAsync(string xml)
    {
        var results = await Executor().ExecuteAsync(xml);
        return string.Join("|", results.Select(r => r.Value));
    }

    private async Task SeedAsync() => await RunAsync($"""
        <EntityDefinition>
          <CreateEntityType>
            <EntityTypeUrl>{Ns}Person</EntityTypeUrl>
            <EntityAttributes>
              <EntityAttribute name="name" dataType="string"/>
              <EntityAttribute name="age" dataType="integer"/>
            </EntityAttributes>
          </CreateEntityType>
          <CreateDirectionalLinkType>
            <LinkTypeUrl>{Ns}parentOf</LinkTypeUrl>
            <LinkFrom>{Ns}Person</LinkFrom>
            <LinkTo>{Ns}Person</LinkTo>
          </CreateDirectionalLinkType>
        </EntityDefinition>
        """);

    [Fact]
    public async Task Creates_entity_and_link_types_and_reports_duplicates()
    {
        var first = await RunAsync($"<EntityDefinition><CreateEntityType><EntityTypeUrl>{Ns}Person</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"name\" dataType=\"string\"/></EntityAttributes></CreateEntityType></EntityDefinition>");
        var again = await RunAsync($"<EntityDefinition><CreateEntityType><EntityTypeUrl>{Ns}Person</EntityTypeUrl></CreateEntityType></EntityDefinition>");
        Assert.Equal("Person added", first);
        Assert.Equal("Person not added - already exists", again);
    }

    [Fact]
    public async Task Accepts_namespace_and_name_elements_and_a_bare_host()
    {
        var result = await RunAsync("<EntityDefinition><CreateEntityType><Namespace>http://morsedata.com</Namespace><EntityName>Person</EntityName><EntityAttributes><EntityAttribute name=\"Firstname\" dataType=\"string\"/></EntityAttributes></CreateEntityType></EntityDefinition>");
        Assert.Equal("Person added", result);
        var described = await Executor().ExecuteAsync("<EntityDefinition><DescribeEntityType><EntityTypeUrl>http://morsedata.com/Person</EntityTypeUrl></DescribeEntityType></EntityDefinition>");
        Assert.Contains("Firstname", described[0].ToString());
    }

    [Fact]
    public async Task Creates_entities_with_short_attribute_names_and_searches_them()
    {
        await SeedAsync();
        var created = await Executor().ExecuteAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Person</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"name\" value=\"'Ann'\"/><EntityAttribute name=\"age\" value=\"31\"/></EntityAttributes></CreateEntity></EntityManipulation>");
        Assert.Equal("Entity e1 added", created[0].Element("Message")!.Value);
        Assert.Equal(Ns + "e1", created[0].Element("UID")!.Value);
        await RunAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Person</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"name\" value=\"Bob\"/><EntityAttribute name=\"age\" value=\"20\"/></EntityAttributes></CreateEntity></EntityManipulation>");

        var found = await Executor().ExecuteAsync($"""
            <SearchQuery queryAs="adults">
              <Select><EntityAttributes><EntityAttribute><AttributeName>{Ns}name</AttributeName></EntityAttribute></EntityAttributes></Select>
              <From><EntityTypeUrl>{Ns}Person</EntityTypeUrl></From>
              <Where><Filters><Filter><AttributeName>age</AttributeName><Operator>GREATERTHAN</Operator><AttributeValue>25</AttributeValue></Filter></Filters></Where>
            </SearchQuery>
            """);
        var result = found[0];
        Assert.Equal("searchResult", (string?)result.Attribute("type"));
        Assert.Equal("adults", (string?)result.Attribute("queryAs"));
        var rows = result.Elements("TabularResult").ToList();
        Assert.Single(rows);
        Assert.Contains(rows[0].Elements("Result"), r => (string?)r.Attribute("value") == "Ann");
    }

    [Fact]
    public async Task Entity_with_unknown_type_or_attribute_reports_a_message()
    {
        await SeedAsync();
        var noType = await Executor().ExecuteAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Ghost</EntityTypeUrl></CreateEntity></EntityManipulation>");
        Assert.Contains("does not exist in database", noType[0].Element("Message")!.Value);
        var noAttribute = await Executor().ExecuteAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Person</EntityTypeUrl><EntityAttributes><EntityAttribute name=\"nope\" value=\"1\"/></EntityAttributes></CreateEntity></EntityManipulation>");
        Assert.Contains("'nope' does not exist", noAttribute[0].Element("Message")!.Value);
    }

    [Fact]
    public async Task Creates_and_deletes_links_and_reports_duplicates()
    {
        await SeedAsync();
        await RunAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Person</EntityTypeUrl></CreateEntity></EntityManipulation>");
        await RunAsync($"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Person</EntityTypeUrl></CreateEntity></EntityManipulation>");
        var link = $"<CreateLink><LinkTypeUrl>{Ns}parentOf</LinkTypeUrl><LinkFrom>{Ns}e1</LinkFrom><LinkTo>'{Ns}e2'</LinkTo></CreateLink>";
        Assert.Equal("link parentOf added UID e1 and UID e2", await RunAsync(link));
        Assert.StartsWith("link not added: link already exists", await RunAsync(link));
        var delete = $"<DeleteLink><LinkTypeUrl>{Ns}parentOf</LinkTypeUrl><LinkFrom>{Ns}e1</LinkFrom><LinkTo>{Ns}e2</LinkTo></DeleteLink>";
        Assert.Equal("Link Deleted", await RunAsync(delete));
        var missing = $"<CreateLink><LinkTypeUrl>{Ns}parentOf</LinkTypeUrl><LinkFrom>{Ns}e1</LinkFrom><LinkTo>{Ns}e99</LinkTo></CreateLink>";
        Assert.Contains("doesn't exist", await RunAsync(missing));
    }

    [Fact]
    public async Task Alters_and_deletes_types_and_lists_them()
    {
        await SeedAsync();
        var altered = await RunAsync($"<EntityDefinition><AlterEntityType><EntityTypeUrl>{Ns}Person</EntityTypeUrl><RenameTo>Human</RenameTo><EntityAttributes><AddAttributes><EntityAttribute name=\"email\" dataType=\"string\"/></AddAttributes><ModifyAttributes><ModifyAttribute><EntityAttribute oldName=\"age\" newName=\"years\"/></ModifyAttribute></ModifyAttributes></EntityAttributes></AlterEntityType></EntityDefinition>");
        Assert.Equal("Person altered", altered);
        var list = await Executor().ExecuteAsync("<EntityDefinition><ListEntityTypes/></EntityDefinition>");
        Assert.Contains(Ns + "Human", list[0].ToString());
        var described = await Executor().ExecuteAsync($"<EntityDefinition><DescribeEntityType><EntityTypeUrl>{Ns}Human</EntityTypeUrl></DescribeEntityType></EntityDefinition>");
        Assert.Contains("email", described[0].ToString());
        Assert.Contains("years", described[0].ToString());
        Assert.Equal("Human deleted", await RunAsync($"<EntityDefinition><DeleteEntityType><EntityTypeUrl>{Ns}Human</EntityTypeUrl></DeleteEntityType></EntityDefinition>"));
        Assert.Equal("Human does not exist", await RunAsync($"<EntityDefinition><DeleteEntityType><EntityTypeUrl>{Ns}Human</EntityTypeUrl></DeleteEntityType></EntityDefinition>"));
    }

    [Fact]
    public async Task Alter_link_type_applies_the_directionality_change()
    {
        await SeedAsync();
        await RunAsync($"<EntityDefinition><AlterLinkType><LinkTypeUrl>{Ns}parentOf</LinkTypeUrl><ModifyDirectionality>NonDirectional</ModifyDirectionality></AlterLinkType></EntityDefinition>");
        var described = await Executor().ExecuteAsync($"<EntityDefinition><DescribeLinkType><LinkTypeUrl>{Ns}parentOf</LinkTypeUrl></DescribeLinkType></EntityDefinition>");
        Assert.Contains("NonDirectional", described[0].ToString());
    }

    [Fact]
    public async Task Describes_missing_items_as_messages()
    {
        var link = await Executor().ExecuteAsync($"<EntityDefinition><DescribeLinkType><LinkTypeUrl>{Ns}nope</LinkTypeUrl></DescribeLinkType></EntityDefinition>");
        Assert.Equal("nope doesn't exist", link[0].Value);
        var attribute = await Executor().ExecuteAsync($"<EntityDefinition><DescribeAttribute><AttributeTypeUrl>{Ns}nope</AttributeTypeUrl></DescribeAttribute></EntityDefinition>");
        Assert.Equal("nope does not exist", attribute[0].Value);
    }

    [Fact]
    public async Task Unknown_document_is_rejected()
    {
        await Assert.ThrowsAsync<AriadneGeneralException>(() => Executor().ExecuteAsync("<Nothing/>"));
    }

    [Fact]
    public async Task Delete_by_search_is_reported_as_not_yet_supported()
    {
        var delete = await Executor().ExecuteAsync("<EntityManipulation><DeleteEntity><Namespace>x</Namespace><EntityType>Y</EntityType></DeleteEntity></EntityManipulation>");
        Assert.Contains("not supported yet", delete[0].Value);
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
        var session = new AriadneSession(_store, newUid: () => "e" + ++_uid);
        var before = _store.Updates.Count;
        var create = $"<EntityManipulation><CreateEntity><EntityTypeUrl>{Ns}Person</EntityTypeUrl></CreateEntity></EntityManipulation>";
        var output = await session.ExecuteXmlAsync(["<Transactions><BeginTransaction/></Transactions>", create, create]);
        Assert.True(session.InTransaction);
        Assert.Equal(before, _store.Updates.Count);

        var triplesBefore = _store.TripleCount;
        var end = await session.ExecuteXmlAsync("<Transactions><EndTransaction/></Transactions>");
        Assert.False(session.InTransaction);
        Assert.Equal(before + 1, _store.Updates.Count);
        Assert.Equal(2, XDocument.Parse(output).Root!.Elements("QueryResult").Count());
        Assert.Empty(XDocument.Parse(end).Root!.Elements());
        Assert.Equal(triplesBefore + 2, _store.TripleCount);
    }

    [Fact]
    public async Task Session_reports_nested_and_unmatched_transaction_commands()
    {
        var session = new AriadneSession(_store);
        var unmatched = await session.ExecuteXmlAsync("<Transactions><EndTransaction/></Transactions>");
        Assert.Contains("No current transaction", unmatched);
        await session.ExecuteXmlAsync("<Transactions><BeginTransaction/></Transactions>");
        var nested = await session.ExecuteXmlAsync("<Transactions><BeginTransaction/></Transactions>");
        Assert.Contains("Nested Transactions", nested);
        Assert.True(session.InTransaction);
    }

    [Fact]
    public async Task Eql_needs_a_translator_and_uses_it()
    {
        var plain = new AriadneSession(_store);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plain.ExecuteEqlAsync("LIST ENTITY TYPES;"));
        var session = new AriadneSession(_store, new FixedTranslator("<EntityDefinition><ListEntityTypes/></EntityDefinition>"));
        var output = await session.ExecuteEqlAsync("LIST ENTITY TYPES;");
        Assert.StartsWith("<?xml", output, StringComparison.Ordinal);
        Assert.Contains("encoding=\"utf-8\"", output, StringComparison.Ordinal);
    }

    private sealed class FixedTranslator(string xml) : IEqlTranslator
    {
        public string ToXml(string statement) => xml;
    }
}
