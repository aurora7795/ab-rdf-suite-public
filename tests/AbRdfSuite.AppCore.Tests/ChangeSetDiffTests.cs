using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.AppCore.Tests;

/// <summary>The graph diff of a staged change set (#46): added, changed and removed entities and links.</summary>
public sealed class ChangeSetDiffTests : IDisposable
{
    internal const string Ns = "http://example.org/demo#";

    private readonly string _folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-diff-" + Guid.NewGuid().ToString("N"));
    private readonly LocalStoreConnector _store;
    private readonly ChangeSetService _service;

    public ChangeSetDiffTests()
    {
        Directory.CreateDirectory(_folder);
        var copy = IoPath.Combine(_folder, "demo.nq");
        File.Copy(DemoPath(), copy);
        _store = new LocalStoreConnector(copy);
        _service = new ChangeSetService(_store, new InMemoryChangeSetStore(), newUid: () => "new-" + Guid.NewGuid().ToString("N")[..6], defaultNamespace: Ns);
    }

    public void Dispose()
    {
        _service.Dispose();
        _store.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    internal static string DemoPath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = IoPath.Combine(directory.FullName, "samples", "demo.nq");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("samples/demo.nq");
    }

    private async Task<string> UidAsync(string name) =>
        (await _store.QueryAsync($"SELECT ?s WHERE {{ GRAPH ?g {{ ?s <{Ns}name> \"{name}\" }} }}")).Rows.Single()["s"]!;

    [Fact]
    public async Task A_new_entity_is_added_with_its_attributes_and_type()
    {
        var set = await _service.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "Add Zed", "agent");

        var diff = await ChangeSetDiff.BuildAsync(set, _store);

        var zed = Assert.Single(diff.Entities);
        Assert.Equal(ChangeState.Added, zed.State);
        Assert.Equal("Zed", zed.Label);
        Assert.Equal("Person", zed.Type);
        Assert.Equal(["age=5", "name=Zed", "role=Tester"], zed.Attributes.Select(a => $"{a.Name}={a.After}").Order(StringComparer.Ordinal).ToArray());
        Assert.All(zed.Attributes, a => Assert.Null(a.Before));
        Assert.Empty(diff.Links);
        Assert.Equal(1, diff.Count(ChangeState.Added));
    }

    [Fact]
    public async Task An_updated_attribute_shows_the_value_now_and_the_value_after()
    {
        var set = await _service.StageAsync("UPDATE ENTITY Person SET (age 99) WHERE name = 'Mary Shaw';", "Age", "agent");

        var diff = await ChangeSetDiff.BuildAsync(set, _store);

        var mary = Assert.Single(diff.Entities);
        Assert.Equal(ChangeState.Changed, mary.State);
        Assert.Equal("Mary Shaw", mary.Label);
        var age = Assert.Single(mary.Attributes);
        Assert.Equal(("age", "33", "99"), (age.Name, age.Before, age.After));
    }

    [Fact]
    public async Task A_deleted_entity_is_removed_with_its_links_and_the_entities_they_reached_are_shown_as_context()
    {
        var set = await _service.StageAsync("DELETE ENTITY Person WHERE name = 'Alan Reed';", "Remove Alan", "agent");

        var diff = await ChangeSetDiff.BuildAsync(set, _store);

        var alan = diff.Entities.Single(e => e.State == ChangeState.Removed);
        Assert.Equal("Alan Reed", alan.Label);
        Assert.Equal("Person", alan.Type);
        Assert.Contains(alan.Attributes, a => a is { Name: "role", Before: "Analyst", After: null });
        Assert.NotEmpty(diff.Links);
        Assert.All(diff.Links, l => Assert.Equal(ChangeState.Removed, l.State));
        Assert.All(diff.Links, l => Assert.True(l.FromId == alan.Id || l.ToId == alan.Id));
        Assert.All(diff.Entities.Where(e => e.State == ChangeState.Unchanged), e => Assert.Empty(e.Attributes));
        Assert.Contains(diff.Entities, e => e.State == ChangeState.Unchanged && e.Type == "Company");
    }

    [Fact]
    public async Task An_added_link_joins_two_existing_entities_that_are_drawn_unchanged()
    {
        var katherine = await UidAsync("Katherine Lowe");
        var orbit = await UidAsync("Orbit Labs");
        var set = await _service.StageAsync($"CREATE LINK worksFor LINKFROM {katherine}, LINKTO {orbit};", "Link", "agent");

        var diff = await ChangeSetDiff.BuildAsync(set, _store);

        var link = Assert.Single(diff.Links);
        Assert.Equal(new DiffLink(katherine, orbit, "worksFor", ChangeState.Added), link);
        Assert.Equal(["Katherine Lowe", "Orbit Labs"], diff.Entities.Select(e => e.Label).Order(StringComparer.Ordinal).ToArray());
        Assert.All(diff.Entities, e => Assert.Equal(ChangeState.Unchanged, e.State));
    }

    [Fact]
    public async Task A_removed_link_is_shown_between_entities_that_stay()
    {
        var linked = (await _store.QueryAsync($"SELECT ?a ?b WHERE {{ GRAPH ?g {{ ?a <{Ns}worksFor> ?b }} }} LIMIT 1")).Rows.Single();
        var set = await _service.StageAsync($"DELETE LINK worksFor LINKFROM {linked["a"]}, LINKTO {linked["b"]};", "Unlink", "agent");

        var diff = await ChangeSetDiff.BuildAsync(set, _store);

        Assert.Equal(new DiffLink(linked["a"]!, linked["b"]!, "worksFor", ChangeState.Removed), Assert.Single(diff.Links));
        Assert.DoesNotContain(diff.Entities, e => e.State is ChangeState.Added or ChangeState.Removed or ChangeState.Changed);
    }

    [Fact]
    public async Task A_mixed_set_counts_each_state_and_type_changes_are_listed_apart()
    {
        var set = await _service.StageAsync("CREATE ENTITY Person (name 'Zed', age 5, role 'Tester'); UPDATE ENTITY Person SET (age 99) WHERE name = 'Mary Shaw'; DELETE ENTITY Person WHERE name = 'Alan Reed'; ALTER ENTITY_TYPE Person ADDATTRIBUTES (email STRING);", "Mixed", "agent");

        var diff = await ChangeSetDiff.BuildAsync(set, _store);

        Assert.Equal(1, diff.Entities.Count(e => e.State == ChangeState.Added));
        Assert.Equal(1, diff.Entities.Count(e => e.State == ChangeState.Changed));
        Assert.Equal(1, diff.Entities.Count(e => e.State == ChangeState.Removed));
        Assert.Equal(["ALTER ENTITY_TYPE Person ADDATTRIBUTES (email STRING);"], diff.SchemaChanges);
    }

    [Fact]
    public async Task Reading_the_diff_never_changes_the_store()
    {
        var before = (await _store.QueryAsync("SELECT (COUNT(*) AS ?n) WHERE { GRAPH ?g { ?s ?p ?o } }")).Rows.Single()["n"];
        var set = await _service.StageAsync("DELETE ENTITY Person WHERE name = 'Alan Reed'; CREATE ENTITY Person (name 'Zed', age 5, role 'Tester');", "t", "agent");

        await ChangeSetDiff.BuildAsync(set, _store);

        Assert.Equal(before, (await _store.QueryAsync("SELECT (COUNT(*) AS ?n) WHERE { GRAPH ?g { ?s ?p ?o } }")).Rows.Single()["n"]);
    }
}
