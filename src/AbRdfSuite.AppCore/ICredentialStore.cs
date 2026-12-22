namespace AbRdfSuite.AppCore;

/// <summary>
/// Keeps the passwords that connection profiles refer to by key. Profiles are written to disk and passwords are not, so
/// no implementation may write a secret in plain text to the profile file.
/// </summary>
public interface ICredentialStore
{
    /// <summary>Gets a value indicating whether <see cref="SetSecret"/> can store a secret.</summary>
    bool CanStore { get; }

    /// <summary>Gets the secret for a key.</summary>
    /// <param name="key">The credential key from a profile.</param>
    /// <returns>The secret, or <see langword="null"/> when there is none.</returns>
    string? GetSecret(string key);

    /// <summary>Stores a secret.</summary>
    /// <param name="key">The credential key.</param>
    /// <param name="secret">The secret.</param>
    /// <exception cref="NotSupportedException">The store is read-only (<see cref="CanStore"/> is <see langword="false"/>).</exception>
    void SetSecret(string key, string secret);

    /// <summary>Removes a secret; nothing happens when there is none.</summary>
    /// <param name="key">The credential key.</param>
    void RemoveSecret(string key);
}

/// <summary>
/// Reads secrets from environment variables named <c>ABRDF_SECRET_</c> plus the key in upper case with every character
/// other than a letter or digit replaced by an underscore. It is read-only and works on every platform, which makes it
/// the documented fallback for servers, containers and CI.
/// </summary>
public sealed class EnvironmentCredentialStore : ICredentialStore
{
    /// <summary>The prefix of the variable names.</summary>
    public const string Prefix = "ABRDF_SECRET_";

    /// <inheritdoc/>
    public bool CanStore => false;

    /// <summary>Gets the variable name used for a key.</summary>
    /// <param name="key">The credential key.</param>
    /// <returns>The environment variable name.</returns>
    public static string VariableName(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Prefix + new string(key.ToUpperInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());
    }

    /// <inheritdoc/>
    public string? GetSecret(string key) => Environment.GetEnvironmentVariable(VariableName(key));

    /// <inheritdoc/>
    public void SetSecret(string key, string secret) =>
        throw new NotSupportedException("The environment store is read-only. Set " + VariableName(key) + " in the environment.");

    /// <inheritdoc/>
    public void RemoveSecret(string key)
    {
    }
}

/// <summary>Keeps secrets in memory for the life of the process only. Used for tests and for a "do not remember" mode.</summary>
public sealed class InMemoryCredentialStore : ICredentialStore
{
    private readonly Dictionary<string, string> secrets = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public bool CanStore => true;

    /// <inheritdoc/>
    public string? GetSecret(string key) => secrets.GetValueOrDefault(key);

    /// <inheritdoc/>
    public void SetSecret(string key, string secret) => secrets[key] = secret;

    /// <inheritdoc/>
    public void RemoveSecret(string key) => secrets.Remove(key);
}

/// <summary>Tries each store in order: reads come from the first that has the key, writes go to the first that can store.</summary>
/// <param name="stores">The stores, most preferred first.</param>
public sealed class ChainedCredentialStore(params ICredentialStore[] stores) : ICredentialStore
{
    /// <inheritdoc/>
    public bool CanStore => stores.Any(s => s.CanStore);

    /// <inheritdoc/>
    public string? GetSecret(string key) => stores.Select(s => s.GetSecret(key)).FirstOrDefault(v => v is not null);

    /// <inheritdoc/>
    public void SetSecret(string key, string secret)
    {
        var store = stores.FirstOrDefault(s => s.CanStore)
            ?? throw new NotSupportedException("No credential store can save a secret.");
        store.SetSecret(key, secret);
    }

    /// <inheritdoc/>
    public void RemoveSecret(string key)
    {
        foreach (var store in stores)
        {
            store.RemoveSecret(key);
        }
    }
}
