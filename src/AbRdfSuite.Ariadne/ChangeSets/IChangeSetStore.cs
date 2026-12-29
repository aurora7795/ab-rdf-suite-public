namespace AbRdfSuite.Ariadne.ChangeSets;

/// <summary>Keeps change sets between calls, and between processes when the implementation is a folder of files.</summary>
public interface IChangeSetStore
{
    /// <summary>Saves a change set, replacing one with the same identifier.</summary>
    /// <param name="changeSet">The change set.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task SaveAsync(ChangeSet changeSet, CancellationToken cancellationToken = default);

    /// <summary>Gets one change set.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The change set, or <see langword="null"/> when there is none with that identifier.</returns>
    Task<ChangeSet?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Lists change sets, newest first.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Every change set.</returns>
    Task<IReadOnlyList<ChangeSet>> ListAsync(CancellationToken cancellationToken = default);
}
