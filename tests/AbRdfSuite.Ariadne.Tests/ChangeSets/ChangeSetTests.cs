using System.Xml.Linq;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Xml;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.ChangeSets;

/// <summary>Staged change sets with approval (#45): nothing reaches the store before a person approves.</summary>
public sealed class ChangeSetTests : IDisposable
{
    private const string Ns = "http://example.org/changes#";

    private readonly InMemoryStoreConnector _store = new();
    private readonly InMemoryChangeSetStore _sets = new();
    private readonly ChangeSetService _service;
    private readonly AriadneSession _session;
    private int _uid;

    public ChangeSetTests()
    {
        _session = new AriadneSession(_store, new EqlTranslator(), newUid: () => "s" + ++_uid, defaultNamespace: Ns);
        _session.ExecuteEqlAsync("CREATE ENTITY_TYPE Person (name STRING, age INTEGER); CREATE ENTITY Person (name 'Ann', age 40); CREATE ENTITY Person (name 'Bob', age 12);").GetAwaiter().GetResult();
        _service = NewService(_store);
    }

    public void Dispose()
    {
        _service.Dispose();
        _store.Dispose();
    }

    private ChangeSetService NewService(IStoreConnector connector, int maxUpdates = 500) =>
        new(connector, _sets, newUid: () => "c" + ++_uid, defaultNamespace: Ns, maxUpdates: maxUpdates);

    private async Task<string> NamesAsync() =>
        string.Join("|", XDocument.Parse(await _session.ExecuteEqlAsync("SELECT name FROM Person;")).Descendants("Result").Select(r => (string?)r.Attribute("value")).Order(StringComparer.Ordinal));

    [Fact]
    public async Task Staging_changes_nothing_in_the_store()
    {
        var updatesBefore = _store.Updates.Count;
        var triplesBefore = _store.TripleCount;

        var set = await _service.StageAsync("CREATE ENTITY Person (name 'Cy', age 77); DELETE ENTITY Person WHERE name = 'Bob';", "Add Cy, remove Bob", "agent-1");

        Assert.Equal(updatesBefore, _store.Updates.Count);
        Assert.Equal(triplesBefore, _store.TripleCount);
        Assert.Equal("Ann|Bob", await NamesAsync());
        Assert.Equal(ChangeSetStatus.Pending, set.Status);
        Assert.Matches("^cs-[0-9a-f]{8}$", set.Id);
        Assert.Equal("agent-1", set.Proposer);
        Assert.Equal(2, set.Statements.Count);
        Assert.Equal([ChangeKind.CreateEntity, ChangeKind.DeleteEntity], set.Statements.Select(s => s.Kind).ToArray());
        Assert.All(set.Statements, s => Assert.NotEmpty(s.Updates));
        Assert.Contains("1 entity deleted", set.Statements[1].Result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_staged_set_can_be_listed_and_read_back()
    {
        var first = await _service.StageAsync("CREATE ENTITY Person (name 'Cy', age 1);", "one", "agent");
        var second = await _service.StageAsync("CREATE ENTITY Person (name 'Di', age 2);", "two", "agent");
        await _service.RejectAsync(first.Id, "martin");

        Assert.Equal(2, (await _service.ListAsync()).Count);
        Assert.Equal(second.Id, (await _service.ListAsync(ChangeSetStatus.Pending)).Single().Id);
        Assert.Equal(first.Id, (await _service.ListAsync(ChangeSetStatus.Rejected)).Single().Id);
        Assert.Equal("two", (await _service.GetAsync(second.Id))!.Title);
        Assert.Null(await _service.GetAsync("cs-00000000"));
    }

    [Fact]
    public async Task Approving_applies_exactly_what_was_staged_as_one_request()
    {
        var set = await _service.StageAsync("CREATE ENTITY Person (name 'Cy', age 77); DELETE ENTITY Person WHERE name = 'Bob';", "t", "agent");
        var updatesBefore = _store.Updates.Count;

        var approved = await _service.ApproveAsync(set.Id, "martin");

        Assert.Equal(ChangeSetStatus.Approved, approved.Status);
        Assert.Equal("martin", approved.DecidedBy);
        Assert.NotNull(approved.DecidedAt);
        Assert.Equal(updatesBefore + 1, _store.Updates.Count);
        Assert.Equal("Ann|Cy", await NamesAsync());
        Assert.Equal(ChangeSetStatus.Approved, (await _service.GetAsync(set.Id))!.Status);
    }

    [Fact]
    public async Task The_identifier_the_reviewer_saw_is_the_one_that_is_created()
    {
        var set = await _service.StageAsync("CREATE ENTITY Person (name 'Cy', age 77);", "t", "agent");
        var uid = set.Statements[0].Updates[0].Split('<', '>').First(part => part.StartsWith(Ns + "c", StringComparison.Ordinal));

        await _service.ApproveAsync(set.Id, "martin");

        var found = XDocument.Parse(await _session.ExecuteEqlAsync("SELECT * FROM Person WHERE name = 'Cy';")).Descendants("Result").Select(r => (string?)r.Attribute("value"));
        Assert.Contains(uid, found); // The value is the full IRI.
    }

    [Fact]
    public async Task Rejecting_leaves_the_store_untouched_and_cannot_be_undone_by_approving()
    {
        var set = await _service.StageAsync("DELETE ENTITY Person WHERE name = 'Ann';", "t", "agent");
        var updatesBefore = _store.Updates.Count;

        var rejected = await _service.RejectAsync(set.Id, "martin", "not now");

        Assert.Equal(ChangeSetStatus.Rejected, rejected.Status);
        Assert.Equal("not now", rejected.Note);
        Assert.Equal(updatesBefore, _store.Updates.Count);
        Assert.Equal("Ann|Bob", await NamesAsync());
        await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.ApproveAsync(set.Id, "martin"));
        Assert.Equal("Ann|Bob", await NamesAsync());
    }

    [Fact]
    public async Task A_set_cannot_be_approved_twice_or_decided_after_approval()
    {
        var set = await _service.StageAsync("CREATE ENTITY Person (name 'Cy', age 1);", "t", "agent");
        await _service.ApproveAsync(set.Id, "martin");

        var again = await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.ApproveAsync(set.Id, "martin"));
        await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.RejectAsync(set.Id, "martin"));
        await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.ApproveAsync("cs-ffffffff", "martin"));
        Assert.Contains("approved, not pending", again.Message, StringComparison.Ordinal);
        Assert.Equal("Ann|Bob|Cy", await NamesAsync());
    }

    [Theory]
    [InlineData("SELECT name FROM Person;")]
    [InlineData("LIST ALL_ENTITY_TYPES;")]
    [InlineData("DESCRIBE ENTITY_TYPE Person;")]
    [InlineData("BEGIN TRANSACTION IN http://example.org/g; CREATE ENTITY Person (name 'X', age 1); END TRANSACTION;")]
    public async Task Only_statements_that_change_things_can_be_staged(string eql)
    {
        await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.StageAsync(eql, "t", "agent"));
        Assert.Empty(await _service.ListAsync());
    }

    [Fact]
    public async Task Bad_eql_and_empty_eql_are_refused_before_anything_is_staged()
    {
        await Assert.ThrowsAsync<EqlSyntaxException>(() => _service.StageAsync("CREATE ENTITY Person (name 'Cy', age 1); CREATE ENTITY ;", "t", "agent"));
        await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.StageAsync(" ", "t", "agent"));
        Assert.Empty(await _service.ListAsync());
    }

    [Fact]
    public async Task A_set_that_would_change_nothing_is_refused_with_the_reason()
    {
        var error = await Assert.ThrowsAsync<AriadneChangeSetException>(() => _service.StageAsync("DELETE ENTITY Person WHERE name = 'Nobody';", "t", "agent"));

        Assert.Contains("Nothing would change", error.Message, StringComparison.Ordinal);
        Assert.Contains("0 entities deleted", error.Message, StringComparison.Ordinal);
        Assert.Empty(await _service.ListAsync());
    }

    [Fact]
    public async Task A_set_with_too_many_updates_is_refused()
    {
        using var small = NewService(_store, maxUpdates: 2);

        var error = await Assert.ThrowsAsync<AriadneChangeSetException>(() => small.StageAsync("CREATE ENTITY Person (name 'A', age 1); CREATE ENTITY Person (name 'B', age 2); CREATE ENTITY Person (name 'C', age 3);", "t", "agent"));

        Assert.Contains("at most 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_refuses_the_update_marks_the_set_failed_and_keeps_the_reason()
    {
        var refusing = new RefusingStore(_store);
        using var service = NewService(refusing);
        var set = await service.StageAsync("CREATE ENTITY Person (name 'Cy', age 1);", "t", "agent");
        refusing.Refuse = true;

        var failed = await service.ApproveAsync(set.Id, "martin");

        Assert.Equal(ChangeSetStatus.Failed, failed.Status);
        Assert.Equal("store said no", failed.Note);
        Assert.Equal("Ann|Bob", await NamesAsync());
    }

    [Fact]
    public async Task Staging_a_type_change_records_its_kind()
    {
        var set = await _service.StageAsync("ALTER ENTITY_TYPE Person ADDATTRIBUTES (email STRING);", "t", "agent");

        Assert.Equal(ChangeKind.AlterEntityType, set.Statements.Single().Kind);
    }

    [Fact]
    public async Task The_file_store_keeps_sets_between_services_and_rejects_unsafe_ids()
    {
        var directory = Path.Combine(Path.GetTempPath(), "abrdf-changesets-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var writer = new ChangeSetService(_store, new FileChangeSetStore(directory), newUid: () => "f" + ++_uid, defaultNamespace: Ns);
            var set = await writer.StageAsync("CREATE ENTITY Person (name 'Cy', age 1);", "from a file", "agent");

            var reader = new FileChangeSetStore(directory);
            var loaded = await reader.GetAsync(set.Id);
            Assert.Equal(set.Statements[0].Updates, loaded!.Statements[0].Updates);
            Assert.Equal(ChangeSetStatus.Pending, loaded.Status);
            Assert.Equal(set.CreatedAt, loaded.CreatedAt);
            Assert.Contains("\"status\": \"Pending\"", File.ReadAllText(Path.Combine(directory, set.Id + ".json")), StringComparison.Ordinal);

            using var approver = new ChangeSetService(_store, reader, newUid: () => "x", defaultNamespace: Ns);
            await approver.ApproveAsync(set.Id, "martin");
            Assert.Equal(ChangeSetStatus.Approved, (await new FileChangeSetStore(directory).ListAsync()).Single().Status);
            Assert.Equal("Ann|Bob|Cy", await NamesAsync());

            Assert.Null(await reader.GetAsync("../../etc/passwd"));
            Assert.False(FileChangeSetStore.IsValidId("cs-../x"));
            await Assert.ThrowsAsync<ArgumentException>(() => reader.SaveAsync(set with { Id = "../escape" }));
            Assert.Empty(await new FileChangeSetStore(Path.Combine(directory, "missing")).ListAsync());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private sealed class RefusingStore(IStoreConnector inner) : IStoreConnector
    {
        public bool Refuse { get; set; }

        public Uri? DefaultGraph => inner.DefaultGraph;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) => inner.QueryAsync(sparqlQuery, cancellationToken);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) =>
            Refuse ? throw new StoreException("store said no") : inner.UpdateAsync(sparqlUpdate, cancellationToken);
    }
}
