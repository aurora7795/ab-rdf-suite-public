using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Transactions;

/// <summary>
/// A buffered transaction over the SPARQL 1.1 Protocol, which has no transactions of its own.
/// Replaces the legacy <c>AriadneTransaction</c> and the <c>BEGIN TRANSACTION</c> state kept in static fields.
/// </summary>
/// <remarks>
/// <para>
/// Updates sent through the transaction are held back. <see cref="CommitAsync"/> sends them to the store as a single SPARQL Update request,
/// in order, which the Protocol applies as a unit: the stores this suite targets (Fuseki, Oxigraph) apply a request atomically, so it either
/// takes effect in full or not at all. <see cref="Rollback"/> discards the buffer without contacting the store.
/// </para>
/// <para>
/// Queries go straight to the store and see only committed data, never the transaction's own pending updates.
/// Code that checks before it writes, such as <c>DdlService</c> and <c>DmlService</c>, therefore cannot create a type and an instance of it in the same transaction:
/// commit between the two. Isolation from other writers is whatever the store provides; the transaction does not lock anything.
/// </para>
/// <para>Transactions do not nest.</para>
/// </remarks>
public sealed class StoreTransaction : IStoreConnector
{
    private readonly IStoreConnector _inner;
    private readonly List<string> _pending = [];
    private bool _finished;

    private StoreTransaction(IStoreConnector inner)
    {
        _inner = inner;
    }

    /// <inheritdoc />
    public Uri? DefaultGraph => _inner.DefaultGraph;

    /// <summary>Gets the number of updates waiting for <see cref="CommitAsync"/>.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>Gets a value indicating whether the transaction has been committed or rolled back.</summary>
    public bool IsFinished => _finished;

    /// <summary>Starts a transaction on a store.</summary>
    /// <param name="connector">The store. It must not itself be a transaction.</param>
    /// <returns>The new transaction, which is also an <see cref="IStoreConnector"/> to pass to <c>DdlService</c>, <c>DmlService</c> and the other services.</returns>
    /// <exception cref="AriadneTransactionException">The connector is a transaction already (nested transactions are not supported).</exception>
    public static StoreTransaction Begin(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        return connector is StoreTransaction
            ? throw new AriadneTransactionException(true)
            : new StoreTransaction(connector);
    }

    /// <summary>Runs a query against the committed data.</summary>
    /// <param name="sparqlQuery">The query text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The query result.</returns>
    /// <exception cref="AriadneTransactionException">The transaction is finished.</exception>
    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        EnsureActive();
        return _inner.QueryAsync(sparqlQuery, cancellationToken);
    }

    /// <summary>Adds an update to the buffer. Nothing is sent to the store until <see cref="CommitAsync"/>.</summary>
    /// <param name="sparqlUpdate">The update text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A completed task.</returns>
    /// <exception cref="AriadneTransactionException">The transaction is finished.</exception>
    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sparqlUpdate);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureActive();
        _pending.Add(sparqlUpdate);
        return Task.CompletedTask;
    }

    /// <summary>Sends every buffered update to the store as one request.</summary>
    /// <remarks>If the store rejects the request, the buffer is kept and the transaction stays open, so the caller can retry or roll back.</remarks>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the request. Nothing is sent when no update is pending.</returns>
    /// <exception cref="AriadneTransactionException">The transaction is finished.</exception>
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        EnsureActive();
        if (_pending.Count > 0)
        {
            await _inner.UpdateAsync(SparqlUpdateBuilder.Script(_pending), cancellationToken).ConfigureAwait(false);
        }

        _pending.Clear();
        _finished = true;
    }

    /// <summary>Drops the updates buffered after the first <paramref name="count"/>, so a statement that failed part way leaves nothing behind.</summary>
    internal void RollbackTo(int count)
    {
        if (!_finished && count < _pending.Count)
        {
            _pending.RemoveRange(count, _pending.Count - count);
        }
    }

    /// <summary>Discards the buffered updates. The store is not contacted.</summary>
    /// <exception cref="AriadneTransactionException">The transaction is finished.</exception>
    public void Rollback()
    {
        EnsureActive();
        _pending.Clear();
        _finished = true;
    }

    private void EnsureActive()
    {
        if (_finished)
        {
            // The legacy flag marks a failure at the start; anything after the transaction ended is a failure to end it.
            throw new AriadneTransactionException(false);
        }
    }
}
