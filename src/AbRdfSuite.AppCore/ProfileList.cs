using System.Collections.ObjectModel;

namespace AbRdfSuite.AppCore;

/// <summary>The saved connections: create, replace by name, delete. Shared by the clients' view-models.</summary>
public sealed class ProfileList
{
    /// <summary>Initializes a new instance of the <see cref="ProfileList"/> class.</summary>
    /// <param name="profiles">The initial profiles. When empty, the list holds <see cref="ConnectionProfile.LocalFuseki"/>.</param>
    public ProfileList(IEnumerable<ConnectionProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        Items = [.. profiles];
        if (Items.Count == 0)
        {
            Items.Add(ConnectionProfile.LocalFuseki);
        }
    }

    /// <summary>Gets the profiles in display order.</summary>
    public ObservableCollection<ConnectionProfile> Items { get; }

    /// <summary>Finds a profile by name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The profile, or <see langword="null"/>.</returns>
    public ConnectionProfile? Find(string name) => Items.FirstOrDefault(p => p.Name == name);

    /// <summary>Adds a profile, or replaces the one with the same name.</summary>
    /// <param name="profile">The profile to keep.</param>
    public void Save(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var index = Items.ToList().FindIndex(p => p.Name == profile.Name);
        if (index >= 0)
        {
            Items[index] = profile;
        }
        else
        {
            Items.Add(profile);
        }
    }

    /// <summary>Removes a profile. The last one cannot be removed.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when a profile was removed.</returns>
    public bool Delete(string name)
    {
        var existing = Find(name);
        if (existing is null || Items.Count == 1)
        {
            return false;
        }

        return Items.Remove(existing);
    }
}
