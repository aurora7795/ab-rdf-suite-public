namespace AbRdfSuite.AppCore;

/// <summary>
/// A saved connection to a SPARQL 1.1 endpoint. It holds no secret: <see cref="CredentialKey"/> names an entry in the
/// platform's secure store (see #19), which a client resolves when it connects.
/// </summary>
/// <param name="Name">The name shown in the connection list.</param>
/// <param name="QueryEndpoint">The SPARQL query endpoint.</param>
/// <param name="UpdateEndpoint">The SPARQL update endpoint; the query endpoint is used when <see langword="null"/>.</param>
/// <param name="DefaultGraph">Optional default graph.</param>
/// <param name="CredentialKey">Optional key of the password in the credential store (see <see cref="ICredentialStore"/>).</param>
/// <param name="Username">Optional user name for HTTP Basic authentication. The password is never part of a profile.</param>
/// <param name="AriadneNamespace">Optional namespace Ariadne uses for type names that are not IRIs.</param>
public sealed record ConnectionProfile(
    string Name,
    Uri QueryEndpoint,
    Uri? UpdateEndpoint = null,
    Uri? DefaultGraph = null,
    string? CredentialKey = null,
    string? Username = null,
    string? AriadneNamespace = null)
{
    /// <summary>Gets a value indicating whether the profile names a local file (an in-process store) and not an HTTP endpoint.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFile => QueryEndpoint.IsFile;

    /// <summary>Gets a short description for lists: the file name of a local file, or the host and path of an endpoint.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Summary => IsFile ? "Local file · " + ShellViewModel.DisplayEndpoint(FilePath) : ShellViewModel.DisplayEndpoint(QueryEndpoint.ToString());

    /// <summary>Gets the file of a local file profile.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string FilePath => QueryEndpoint.LocalPath;

    /// <summary>Makes a profile for an in-process store kept in one file. The file holds N-Quads and is rewritten after every update.</summary>
    /// <param name="name">The connection name.</param>
    /// <param name="path">The file; it need not exist yet.</param>
    /// <param name="ariadneNamespace">The namespace for bare type names, or <see langword="null"/>.</param>
    /// <returns>The profile.</returns>
    public static ConnectionProfile ForFile(string name, string path, string? ariadneNamespace = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new ConnectionProfile(name, new Uri(Path.GetFullPath(path)), AriadneNamespace: ariadneNamespace);
    }

    /// <summary>Gets the profile Fuseki's quick start suggests: <c>http://localhost:3030/ds</c>.</summary>
    public static ConnectionProfile LocalFuseki { get; } = new("Local Fuseki", new Uri("http://localhost:3030/ds/sparql"), new Uri("http://localhost:3030/ds/update"));
}
