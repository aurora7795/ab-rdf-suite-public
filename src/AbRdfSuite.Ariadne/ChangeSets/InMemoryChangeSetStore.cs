using System.Collections.Concurrent;

namespace AbRdfSuite.Ariadne.ChangeSets;

/// <summary>An <see cref="IChangeSetStore"/> that lives in memory, for tests and for a server that nobody reviews from outside.</summary>
public sealed class InMemoryChangeSetStore : IChangeSetStore
{
    private readonly ConcurrentDictionary<string, ChangeSet> _sets = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task SaveAsync(ChangeSet changeSet, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeSet);
        _sets[changeSet.Id] = changeSet;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<ChangeSet?> GetAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_sets.TryGetValue(id, out var set) ? set : null);

    /// <inheritdoc />
    public Task<IReadOnlyList<ChangeSet>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ChangeSet>>([.. _sets.Values.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id, StringComparer.Ordinal)]);
}
