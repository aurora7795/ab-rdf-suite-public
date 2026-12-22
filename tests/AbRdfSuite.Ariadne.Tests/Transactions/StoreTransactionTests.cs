using AbRdfSuite.Ariadne.Dml;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ariadne.Transactions;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Transactions;

public sealed class StoreTransactionTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";

    private readonly InMemoryStoreConnector _store = new();

    public void Dispose() => _store.Dispose();

    private static string Insert(string name) => $"INSERT DATA {{ <{Ns}{name}> <{Ns}p> \"v\" }}";

    [Fact]
    public async Task Updates_AreHeldBackUntilCommitThenSentAsOneRequestInOrder()
    {
        var transaction = StoreTransaction.Begin(_store);

        await transaction.UpdateAsync(Insert("a"));
        await transaction.UpdateAsync(Insert("b"));

        Assert.Equal(2, transaction.PendingCount);
        Assert.Empty(_store.Updates);
        Assert.Equal(0, _store.TripleCount);

        await transaction.CommitAsync();

        Assert.Equal(2, _store.TripleCount);
        var request = Assert.Single(_store.Updates);
        Assert.True(request.IndexOf("#a>", StringComparison.Ordinal) < request.IndexOf("#b>", StringComparison.Ordinal));
        Assert.True(transaction.IsFinished);
        Assert.Equal(0, transaction.PendingCount);
    }

    [Fact]
    public async Task Rollback_SendsNothing()
    {
        var transaction = StoreTransaction.Begin(_store);
        await transaction.UpdateAsync(Insert("a"));

        transaction.Rollback();

        Assert.Empty(_store.Updates);
        Assert.Equal(0, _store.TripleCount);
        Assert.True(transaction.IsFinished);
    }

    [Fact]
    public async Task Queries_SeeCommittedDataButNotPendingUpdates()
    {
        await _store.SeedAsync(Insert("committed"));
        var transaction = StoreTransaction.Begin(_store);
        await transaction.UpdateAsync(Insert("pending"));

        var result = await transaction.QueryAsync("SELECT ?s WHERE { ?s ?p ?o }");

        Assert.Equal(Ns + "committed", Assert.Single(result.Rows)["s"]);
    }

    [Fact]
    public async Task FailedCommit_KeepsTheBufferAndTheTransactionOpen()
    {
        var transaction = StoreTransaction.Begin(_store);
        await transaction.UpdateAsync(Insert("a"));
        await transaction.UpdateAsync("INSERT DATA { not sparql");

        await Assert.ThrowsAnyAsync<Exception>(() => transaction.CommitAsync());

        Assert.False(transaction.IsFinished);
        Assert.Equal(2, transaction.PendingCount);
        Assert.Equal(0, _store.TripleCount);
        transaction.Rollback();
    }

    [Fact]
    public async Task EmptyCommit_SendsNothing()
    {
        var transaction = StoreTransaction.Begin(_store);

        await transaction.CommitAsync();

        Assert.Empty(_store.Updates);
        Assert.True(transaction.IsFinished);
    }

    [Fact]
    public async Task FinishedTransaction_RejectsFurtherUseWithTheLegacyEndFlag()
    {
        var transaction = StoreTransaction.Begin(_store);
        await transaction.CommitAsync();

        var update = await Assert.ThrowsAsync<AriadneTransactionException>(() => transaction.UpdateAsync(Insert("a")));
        await Assert.ThrowsAsync<AriadneTransactionException>(() => transaction.QueryAsync("ASK {}"));
        await Assert.ThrowsAsync<AriadneTransactionException>(() => transaction.CommitAsync());
        Assert.Throws<AriadneTransactionException>(transaction.Rollback);
        Assert.False(update.ErrorAtBeginTransaction);
    }

    [Fact]
    public void NestedTransaction_IsRejectedWithTheLegacyBeginFlag()
    {
        var outer = StoreTransaction.Begin(_store);

        var ex = Assert.Throws<AriadneTransactionException>(() => StoreTransaction.Begin(outer));

        Assert.True(ex.ErrorAtBeginTransaction);
    }

    [Fact]
    public async Task Services_RunOnATransaction_AndCommitAppliesTheirUpdatesTogether()
    {
        var setup = new DmlService(_store);
        await setup.Schema.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Place"));
        var before = _store.Updates.Count;

        var transaction = StoreTransaction.Begin(_store);
        var dml = new DmlService(transaction, newUid: () => "p1");
        await dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place", EntityLabel = "Here" });
        await dml.Attributes.SetLabelAsync(Ns, "p1", "There");
        Assert.Equal(before, _store.Updates.Count);

        await transaction.CommitAsync();

        Assert.Equal(before + 1, _store.Updates.Count);
        Assert.True(await setup.Entities.ExistsAsync(Ns, "p1"));
    }

    [Fact]
    public async Task ChecksInsideATransactionDoNotSeeItsOwnPendingSchema()
    {
        var transaction = StoreTransaction.Begin(_store);
        var dml = new DmlService(transaction);
        await dml.Schema.EntityTypes.AddAsync(new AriadneEntityType(Ns, "Place"));

        await Assert.ThrowsAsync<AriadneRecordMissingException>(() =>
            dml.Entities.AddAsync(new AriadneEntity { NamespaceParam = Ns, EntityTypeName = "Place" }));
    }
}
