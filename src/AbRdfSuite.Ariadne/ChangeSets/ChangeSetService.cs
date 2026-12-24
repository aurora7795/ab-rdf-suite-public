using System.Globalization;
using System.Xml.Linq;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Sparql;
using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.Ariadne.ChangeSets;

/// <summary>
/// Stages edits as reviewable change sets and applies them only on approval. Staging runs the EQL against the store exactly as it would
/// run, but every update is captured instead of sent, so nothing reaches the store until <see cref="ApproveAsync"/>. What the reviewer reads is what is applied:
/// the generated SPARQL Update, with any new identifiers already chosen, is sent as one request, which Fuseki and Oxigraph apply atomically.
/// </summary>
/// <remarks>
/// Like a <see cref="Transactions.StoreTransaction"/>, staging reads committed data only, so a statement cannot depend on a type or entity another statement of the
/// same set creates: propose the type first, have it approved, then propose the data. Query parameters (<c>QUERYAS</c>) work inside one statement, not between statements.
/// The store may change between staging and approval; the update is applied as staged.
/// </remarks>
public sealed class ChangeSetService : IDisposable
{
    private readonly IStoreConnector _connector;
    private readonly IChangeSetStore _store;
    private readonly Func<string, Uri?>? _graphFor;
    private readonly Func<string>? _newUid;
    private readonly string _defaultNamespace;
    private readonly int _maxUpdates;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Initializes a new instance of the <see cref="ChangeSetService"/> class.</summary>
    /// <param name="connector">The store the changes are staged against and applied to.</param>
    /// <param name="store">Where change sets are kept.</param>
    /// <param name="graphFor">Chooses the graph for a namespace.</param>
    /// <param name="newUid">Makes identifiers for new entities.</param>
    /// <param name="defaultNamespace">The namespace for type names that are not IRIs.</param>
    /// <param name="maxUpdates">The most SPARQL Update operations one change set may hold, so a model cannot stage a bulk rewrite for a person to wade through.</param>
    /// <param name="time">The clock; the system clock when <see langword="null"/>.</param>
    public ChangeSetService(IStoreConnector connector, IChangeSetStore store, Func<string, Uri?>? graphFor = null, Func<string>? newUid = null, string defaultNamespace = "", int maxUpdates = 500, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(store);
        _connector = connector;
        _store = store;
        _graphFor = graphFor;
        _newUid = newUid;
        _defaultNamespace = defaultNamespace;
        _maxUpdates = maxUpdates;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Releases the lock that makes approvals one at a time.</summary>
    public void Dispose() => _gate.Dispose();

    /// <summary>Stages EQL statements as a pending change set. Nothing is sent to the store.</summary>
    /// <param name="eql">One or more statements that change data or types, separated by semicolons.</param>
    /// <param name="title">A short description for the reviewer.</param>
    /// <param name="proposer">Who is proposing it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The pending change set.</returns>
    /// <exception cref="EqlSyntaxException">A statement does not parse.</exception>
    /// <exception cref="AriadneChangeSetException">A statement is a query or transaction, nothing would change, or the set is too large.</exception>
    public async Task<ChangeSet> StageAsync(string eql, string title, string proposer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eql);
        var texts = EqlStatements.Split(eql);
        if (texts.Count == 0)
        {
            throw new AriadneChangeSetException("There is nothing to stage: the EQL is empty.");
        }

        var parsed = texts.Select(text => (Text: text, Kind: KindOf(EqlParser.ParseStatement(text), text))).ToList();
        var recording = new RecordingConnector(_connector);
        var session = new AriadneSession(recording, new EqlTranslator(), _graphFor, _newUid, _defaultNamespace);
        var statements = new List<ChangeSetStatement>();
        foreach (var (text, kind) in parsed)
        {
            var before = recording.Updates.Count;
            var xml = await session.ExecuteEqlAsync(text, cancellationToken).ConfigureAwait(false);
            var result = string.Join("; ", XDocument.Parse(xml).Root!.Descendants().Where(e => !e.HasElements && e.Value.Length > 0).Select(e => e.Value));
            statements.Add(new ChangeSetStatement(text, kind, result, [.. recording.Updates.Skip(before)]));
        }

        var total = statements.Sum(s => s.Updates.Count);
        if (total == 0)
        {
            throw new AriadneChangeSetException("Nothing would change: " + string.Join(" ", statements.Select(s => s.Result)).Trim());
        }

        if (total > _maxUpdates)
        {
            throw new AriadneChangeSetException(string.Create(CultureInfo.InvariantCulture, $"The change set would send {total} updates; at most {_maxUpdates} are allowed. Split it into smaller sets."));
        }

        var set = new ChangeSet(
            "cs-" + Guid.NewGuid().ToString("N")[..8],
            title,
            proposer,
            _time.GetUtcNow(),
            ChangeSetStatus.Pending,
            statements);
        await _store.SaveAsync(set, cancellationToken).ConfigureAwait(false);
        return set;
    }

    /// <summary>Lists change sets, newest first.</summary>
    /// <param name="status">Only sets in this state, or all when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The change sets.</returns>
    public async Task<IReadOnlyList<ChangeSet>> ListAsync(ChangeSetStatus? status = null, CancellationToken cancellationToken = default) =>
        [.. (await _store.ListAsync(cancellationToken).ConfigureAwait(false)).Where(s => status is null || s.Status == status)];

    /// <summary>Gets one change set.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The change set, or <see langword="null"/> when there is none.</returns>
    public Task<ChangeSet?> GetAsync(string id, CancellationToken cancellationToken = default) => _store.GetAsync(id, cancellationToken);

    /// <summary>Applies a pending change set to the store as one SPARQL Update request.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="approver">Who approves it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The change set, <see cref="ChangeSetStatus.Approved"/>, or <see cref="ChangeSetStatus.Failed"/> with the store's reason in <see cref="ChangeSet.Note"/> when the store refused it (nothing is applied then).</returns>
    /// <exception cref="AriadneChangeSetException">There is no such change set, or it is not pending.</exception>
    public async Task<ChangeSet> ApproveAsync(string id, string approver, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var set = await PendingAsync(id, cancellationToken).ConfigureAwait(false);
            try
            {
                await _connector.UpdateAsync(SparqlUpdateBuilder.Script(set.Updates), cancellationToken).ConfigureAwait(false);
            }
            catch (StoreException e)
            {
                var failed = set with { Status = ChangeSetStatus.Failed, DecidedAt = _time.GetUtcNow(), DecidedBy = approver, Note = e.Message };
                await _store.SaveAsync(failed, cancellationToken).ConfigureAwait(false);
                return failed;
            }

            var approved = set with { Status = ChangeSetStatus.Approved, DecidedAt = _time.GetUtcNow(), DecidedBy = approver };
            await _store.SaveAsync(approved, cancellationToken).ConfigureAwait(false);
            return approved;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Rejects a pending change set. The store is not contacted.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="rejecter">Who rejects it.</param>
    /// <param name="note">An optional reason.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The rejected change set.</returns>
    /// <exception cref="AriadneChangeSetException">There is no such change set, or it is not pending.</exception>
    public async Task<ChangeSet> RejectAsync(string id, string rejecter, string? note = null, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var set = await PendingAsync(id, cancellationToken).ConfigureAwait(false);
            var rejected = set with { Status = ChangeSetStatus.Rejected, DecidedAt = _time.GetUtcNow(), DecidedBy = rejecter, Note = note };
            await _store.SaveAsync(rejected, cancellationToken).ConfigureAwait(false);
            return rejected;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static ChangeKind KindOf(EqlStatement statement, string text) => statement switch
    {
        EqlCreateEntity => ChangeKind.CreateEntity,
        EqlUpdateEntity => ChangeKind.UpdateEntity,
        EqlDeleteEntity => ChangeKind.DeleteEntity,
        EqlCreateLink => ChangeKind.CreateLink,
        EqlUpdateLink => ChangeKind.UpdateLink,
        EqlDeleteLink => ChangeKind.DeleteLink,
        EqlCreateEntityType => ChangeKind.CreateEntityType,
        EqlAlterEntityType => ChangeKind.AlterEntityType,
        EqlDeleteEntityType => ChangeKind.DeleteEntityType,
        EqlCreateLinkType => ChangeKind.CreateLinkType,
        EqlAlterLinkType => ChangeKind.AlterLinkType,
        EqlDeleteLinkType => ChangeKind.DeleteLinkType,
        EqlBeginTransaction or EqlEndTransaction => throw new AriadneChangeSetException($"A change set is its own transaction; remove BEGIN and END TRANSACTION: {text}"),
        _ => throw new AriadneChangeSetException($"Only statements that change data or types can be staged; run queries directly: {text}"),
    };

    private async Task<ChangeSet> PendingAsync(string id, CancellationToken cancellationToken)
    {
        var set = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new AriadneChangeSetException($"There is no change set '{id}'.");
        return set.Status == ChangeSetStatus.Pending
            ? set
            : throw new AriadneChangeSetException($"Change set '{id}' is {set.Status.ToString().ToLowerInvariant()}, not pending.");
    }

    /// <summary>Passes queries to the store and keeps updates instead of sending them.</summary>
    private sealed class RecordingConnector(IStoreConnector inner) : IStoreConnector
    {
        public List<string> Updates { get; } = [];

        public Uri? DefaultGraph => inner.DefaultGraph;

        public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) => inner.QueryAsync(sparqlQuery, cancellationToken);

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
        {
            Updates.Add(sparqlUpdate);
            return Task.CompletedTask;
        }
    }
}
