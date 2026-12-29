namespace AbRdfSuite.AppCore;

/// <summary>
/// Hands out one <see cref="QueryWorkbench"/> per connection profile, opened through a <see cref="ConnectionFactory"/> so that a
/// profile with a user name authenticates with the password from the credential store. The HTTP client behind each workbench is
/// kept and reused until <see cref="Reset"/>, which a client calls after a connection or its password changes.
/// </summary>
/// <param name="factory">Opens the connections.</param>
public sealed class WorkbenchPool(ConnectionFactory factory) : IDisposable
{
    private readonly Dictionary<ConnectionProfile, (ConnectionSession Session, QueryWorkbench Workbench)> open = [];
    private readonly object gate = new();

    /// <summary>Gets the workbench for a profile, opening the connection the first time.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The workbench.</returns>
    public QueryWorkbench Get(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        lock (gate)
        {
            if (!open.TryGetValue(profile, out var entry))
            {
                var session = factory.Open(profile);
                entry = (session, new QueryWorkbench(session.Connector));
                open[profile] = entry;
            }

            return entry.Workbench;
        }
    }

    /// <summary>Closes every open connection, so the next <see cref="Get"/> reads the profile and the stored password again.</summary>
    public void Reset()
    {
        lock (gate)
        {
            foreach (var (session, _) in open.Values)
            {
                session.Dispose();
            }

            open.Clear();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Reset();
}
