using System.Xml.Linq;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Eql;

/// <summary>UPDATE ENTITY and DELETE ENTITY with a Where clause (#31).</summary>
public sealed class EntityBySearchTests : IDisposable
{
    private const string Ns = "http://example.org/bysearch#";

    private readonly InMemoryStoreConnector _store = new();
    private readonly AriadneSession _session;
    private int _uid;

    public EntityBySearchTests() =>
        _session = new AriadneSession(_store, new EqlTranslator(), newUid: () => "e" + ++_uid, defaultNamespace: Ns);

    public void Dispose() => _store.Dispose();

    private async Task<string> RunAsync(string eql) =>
        string.Join("|", XDocument.Parse(await _session.ExecuteEqlAsync(eql)).Root!.Elements().Select(e => e.Value));

    /// <summary>Runs a search and returns every cell value, sorted, because a search without ORDER BY has no defined row order.</summary>
    private async Task<string> CellsAsync(string eql) =>
        string.Join("|", XDocument.Parse(await _session.ExecuteEqlAsync(eql)).Descendants("Result").Select(r => (string?)r.Attribute("value") ?? string.Empty).Order(StringComparer.Ordinal));

    private async Task SeedAsync()
    {
        await RunAsync("CREATE ENTITY_TYPE Person (name STRING, age INTEGER); CREATE ENTITY_TYPE Pet (name STRING);");
        await RunAsync("CREATE DIRECTIONAL_LINK_TYPE owns LINKFROM Person, LINKTO Pet;");
        await RunAsync("CREATE ENTITY Person (name 'Ann', age 40); CREATE ENTITY Person (name 'Bob', age 12); CREATE ENTITY Person (name 'Cy', age 77);");
        await RunAsync("CREATE ENTITY Pet (name 'Ann');");
    }

    [Fact]
    public async Task Delete_removes_only_the_matching_entities_of_that_type_and_their_links()
    {
        await SeedAsync();
        await RunAsync("CREATE LINK owns LINKFROM e1, LINKTO e4;");

        Assert.Equal("1 entity deleted", await RunAsync("DELETE ENTITY Person WHERE name = 'Ann';"));

        // CellsAsync sorts, so the order the store happens to return does not matter.
        Assert.Equal("Bob|Cy", await CellsAsync("SELECT name FROM Person;"));
        Assert.Equal("Ann", await CellsAsync("SELECT name FROM Pet;"));
    }

    [Fact]
    public async Task Delete_can_match_several_entities()
    {
        await SeedAsync();

        Assert.Equal("2 entities deleted", await RunAsync("DELETE ENTITY Person WHERE age > 30;"));
        Assert.Equal("0 entities deleted", await RunAsync("DELETE ENTITY Person WHERE age > 30;"));
        Assert.Equal("Bob", await CellsAsync("SELECT name FROM Person;"));
    }

    [Fact]
    public async Task Delete_and_update_without_a_where_clause_change_nothing()
    {
        await SeedAsync();

        Assert.Contains("needs a Where clause", await RunAsync("DELETE ENTITY Person;"), StringComparison.Ordinal);
        Assert.Contains("needs a Where clause", await RunAsync("UPDATE ENTITY Person SET (age 1);"), StringComparison.Ordinal);
        Assert.Equal(3, (await CellsAsync("SELECT name FROM Person;")).Split('|').Length);
    }

    [Fact]
    public async Task Update_sets_attributes_on_every_match()
    {
        await SeedAsync();

        Assert.Equal("2 entities updated", await RunAsync("UPDATE ENTITY Person SET (age 50) WHERE age > 30;"));

        var ages = XDocument.Parse(await _session.ExecuteEqlAsync("SELECT name, age FROM Person WHERE age = 50;")).Descendants("Result").Where(r => (string?)r.Attribute("name") == "name").Select(r => (string?)r.Attribute("value")).Order().ToList();
        Assert.Equal(["Ann", "Cy"], ages);
        Assert.Equal("1 entity updated", await RunAsync("UPDATE ENTITY Person SET (name 'Robert', age 13) WHERE name = 'Bob';"));
        Assert.Equal("Robert", await CellsAsync("SELECT name FROM Person WHERE age = 13;"));
    }

    [Fact]
    public async Task Update_with_an_unknown_attribute_says_so_and_changes_nothing()
    {
        await SeedAsync();

        Assert.StartsWith("Entities not updated", await RunAsync("UPDATE ENTITY Person SET (nosuch 1) WHERE name = 'Ann';"), StringComparison.Ordinal);
        Assert.Equal("Ann", await CellsAsync("SELECT name FROM Person WHERE age = 40;"));
    }

    [Fact]
    public async Task A_delete_without_a_where_clause_is_refused()
    {
        await SeedAsync();

        Assert.Contains("needs a Where clause", await RunAsync("DELETE ENTITY Person;"), StringComparison.Ordinal);
        Assert.Equal("Ann|Bob|Cy", await CellsAsync("SELECT name FROM Person;"));
    }
}
