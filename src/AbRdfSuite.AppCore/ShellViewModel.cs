using System.Collections.ObjectModel;

namespace AbRdfSuite.AppCore;

/// <summary>
/// State of the Morse shell: the connection manager (create, edit, delete, test, connect) and the open session. The
/// password is typed into <see cref="Password"/>, handed to the <see cref="ICredentialStore"/> on save and cleared; it is
/// never part of a profile or of the workspace file.
/// </summary>
public sealed class ShellViewModel : ObservableObject, IDisposable
{
    private readonly ProfileList profiles;
    private readonly WorkspaceStore? store;
    private readonly ICredentialStore credentials;
    private readonly ConnectionFactory factory;
    private readonly IReadOnlyList<string> history;
    private ConnectionProfile? selected;
    private string name = string.Empty;
    private string queryEndpoint = string.Empty;
    private string updateEndpoint = string.Empty;
    private string defaultGraph = string.Empty;
    private string ariadneNamespace = string.Empty;
    private string username = string.Empty;
    private string password = string.Empty;
    private string status = "Choose a connection or create one.";
    private bool isBusy;
    private ConnectionSession? session;
    private EqlConsoleViewModel? eql;
    private SchemaEditorViewModel? types;
    private EntityCanvasViewModel? canvas;
    private string? pendingView;
    private SearchBuilderViewModel? search;
    private ReportViewModel? reports;

    /// <summary>Initializes a new instance of the <see cref="ShellViewModel"/> class.</summary>
    /// <param name="credentials">Where passwords are kept.</param>
    /// <param name="factory">Opens and tests connections.</param>
    /// <param name="store">Where profiles are kept; <see langword="null"/> keeps them in memory only.</param>
    public ShellViewModel(ICredentialStore credentials, ConnectionFactory factory, WorkspaceStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(factory);
        this.credentials = credentials;
        this.factory = factory;
        this.store = store;
        var saved = store?.Load() ?? Workspace.Default;
        profiles = new ProfileList(saved.Profiles);
        history = saved.History;
        Select(profiles.Items[0]);
    }

    /// <summary>Gets the saved connections.</summary>
    public ObservableCollection<ConnectionProfile> Profiles => profiles.Items;

    /// <summary>Gets or sets the connection shown in the form.</summary>
    public ConnectionProfile? Selected
    {
        get => selected;
        set
        {
            if (value is not null && value != selected)
            {
                Select(value);
            }
        }
    }

    /// <summary>Gets or sets the connection name.</summary>
    public string Name
    {
        get => name;
        set => SetProperty(ref name, value);
    }

    /// <summary>Gets or sets the query endpoint URL.</summary>
    public string QueryEndpoint
    {
        get => queryEndpoint;
        set => SetProperty(ref queryEndpoint, value);
    }

    /// <summary>Gets or sets the update endpoint URL; blank means the query endpoint.</summary>
    public string UpdateEndpoint
    {
        get => updateEndpoint;
        set => SetProperty(ref updateEndpoint, value);
    }

    /// <summary>Gets or sets the optional default graph IRI.</summary>
    public string DefaultGraph
    {
        get => defaultGraph;
        set => SetProperty(ref defaultGraph, value);
    }

    /// <summary>Gets or sets the namespace Ariadne uses for bare type names.</summary>
    public string AriadneNamespace
    {
        get => ariadneNamespace;
        set => SetProperty(ref ariadneNamespace, value);
    }

    /// <summary>Gets or sets the user name for HTTP Basic authentication.</summary>
    public string Username
    {
        get => username;
        set => SetProperty(ref username, value);
    }

    /// <summary>Gets or sets the password being typed. It is cleared after saving and is never persisted by this class.</summary>
    public string Password
    {
        get => password;
        set => SetProperty(ref password, value);
    }

    /// <summary>Gets the one-line status shown under the form.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets a value indicating whether a test or connect is in flight.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set => SetProperty(ref isBusy, value);
    }

    /// <summary>Gets the open session, or <see langword="null"/> when not connected.</summary>
    public ConnectionSession? Session
    {
        get => session;
        private set
        {
            if (SetProperty(ref session, value))
            {
                OnPropertyChanged(nameof(IsConnected));
            }
        }
    }

    /// <summary>Gets the Canvas tab's state while connected with a namespace, otherwise <see langword="null"/>.</summary>
    public EntityCanvasViewModel? Canvas
    {
        get => canvas;
        private set => SetProperty(ref canvas, value);
    }

    /// <summary>Gets the Search tab's state while connected with a namespace, otherwise <see langword="null"/>.</summary>
    public SearchBuilderViewModel? Search
    {
        get => search;
        private set => SetProperty(ref search, value);
    }

    /// <summary>Gets the Reports tab's state while connected with a namespace, otherwise <see langword="null"/>.</summary>
    public ReportViewModel? Reports
    {
        get => reports;
        private set => SetProperty(ref reports, value);
    }

    /// <summary>Gets or sets where entity type pictures are kept. Replaced in tests.</summary>
    public TypeImageStore ImageStore { get; set; } = TypeImageStore.Default();

    /// <summary>Gets or sets the list of recently used view files. Replaced in tests.</summary>
    public RecentFiles Recents { get; set; } = RecentFiles.Default();

    /// <summary>Gets the Types tab's state while connected, otherwise <see langword="null"/>.</summary>
    public SchemaEditorViewModel? Types
    {
        get => types;
        private set => SetProperty(ref types, value);
    }

    /// <summary>Gets the EQL tab's state while connected, otherwise <see langword="null"/>.</summary>
    public EqlConsoleViewModel? Eql
    {
        get => eql;
        private set => SetProperty(ref eql, value);
    }

    /// <summary>Gets a value indicating whether a connection is open.</summary>
    public bool IsConnected => Session is not null;

    /// <summary>Gets a value indicating whether the credential store can keep a password.</summary>
    public bool CanStorePassword => credentials.CanStore;

    /// <summary>Starts a blank form for a new connection.</summary>
    public void New()
    {
        selected = null;
        OnPropertyChanged(nameof(Selected));
        Fill(new ConnectionProfile("New connection", new Uri("http://localhost:3030/ds/sparql")));
        Status = "Fill in the form and press Save.";
    }

    /// <summary>Checks the form and saves it as a connection, replacing one with the same name.</summary>
    /// <returns><see langword="true"/> when saved; otherwise <see cref="Status"/> says what is wrong.</returns>
    public bool Save()
    {
        if (!TryRead(out var profile, out var problem))
        {
            Status = problem;
            return false;
        }

        var note = string.Empty;
        if (Password.Length > 0 && profile.CredentialKey is { } key)
        {
            if (credentials.CanStore)
            {
                credentials.SetSecret(key, Password);
            }
            else
            {
                note = " The password was not saved: set " + EnvironmentCredentialStore.VariableName(key) + " in the environment.";
            }

            Password = string.Empty;
        }

        profiles.Save(profile);
        selected = profile;
        OnPropertyChanged(nameof(Selected));
        Persist();
        Status = "Saved " + profile.Name + "." + note;
        return true;
    }

    /// <summary>Deletes the selected connection and its stored password. The last connection stays.</summary>
    /// <returns><see langword="true"/> when deleted.</returns>
    public bool Delete()
    {
        if (selected is not { } current)
        {
            Status = "Nothing is selected.";
            return false;
        }

        if (!profiles.Delete(current.Name))
        {
            Status = "The last connection cannot be deleted.";
            return false;
        }

        if (current.CredentialKey is { } key)
        {
            credentials.RemoveSecret(key);
        }

        Persist();
        Select(profiles.Items[0]);
        Status = "Deleted " + current.Name + ".";
        return true;
    }

    /// <summary>Fills the form for a local file store. The file need not exist yet; it is created on the first change.</summary>
    /// <param name="path">The file.</param>
    public void UseFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (string.IsNullOrWhiteSpace(Name))
        {
            Name = Path.GetFileNameWithoutExtension(path);
        }

        QueryEndpoint = path;
        UpdateEndpoint = string.Empty;
        DefaultGraph = string.Empty;
        Username = string.Empty;
        Password = string.Empty;
        Status = "Local file " + Path.GetFileName(path) + ". Press Save, then Connect. Set an Ariadne namespace to use the Canvas and Types tabs.";
    }

    /// <summary>
    /// Fills the form for the sample data: copies the demo file and view out of <paramref name="sourceFolder"/> into
    /// <paramref name="targetFolder"/> (so edits never touch the originals), points the form at the copy and lists the view as recent.
    /// An existing copy is kept, so work done in the demo is not lost.
    /// </summary>
    /// <param name="sourceFolder">The folder holding the sample files that ship with the program.</param>
    /// <param name="targetFolder">Where the working copy goes.</param>
    /// <returns><see langword="true"/> when the form was filled.</returns>
    public bool UseDemo(string sourceFolder, string targetFolder)
    {
        try
        {
            Directory.CreateDirectory(targetFolder);
            foreach (var name in new[] { DemoDataset.FileName, DemoDataset.ViewName })
            {
                var target = Path.Combine(targetFolder, name);
                if (!File.Exists(target))
                {
                    File.Copy(Path.Combine(sourceFolder, name), target);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Error: the demo files are not available: " + ex.Message;
            return false;
        }

        Name = "Demo";
        UseFile(Path.Combine(targetFolder, DemoDataset.FileName));
        AriadneNamespace = DemoDataset.Namespace;
        pendingView = Path.Combine(targetFolder, DemoDataset.ViewName);
        Recents.Add(pendingView);
        Status = "Demo data ready. Press Save, then Connect: the demo view opens on the Canvas tab.";
        return true;
    }

    /// <summary>Tests the form's endpoint without saving it.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the status shows the outcome.</returns>
    public async Task TestAsync(CancellationToken cancellationToken = default)
    {
        if (!TryRead(out var profile, out var problem))
        {
            Status = problem;
            return;
        }

        IsBusy = true;
        Status = "Testing…";
        try
        {
            var outcome = await factory.TestAsync(profile, Password, cancellationToken).ConfigureAwait(true);
            Status = (outcome.Succeeded ? "OK: " : "Failed: ") + outcome.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Saves the form and opens a session on it.</summary>
    /// <param name="cancellationToken">Cancels the connection test.</param>
    /// <returns>A task that completes when connected or when the status shows why not.</returns>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (!TryRead(out var profile, out var problem))
        {
            Status = problem;
            return;
        }

        IsBusy = true;
        Status = "Connecting…";
        try
        {
            var outcome = await factory.TestAsync(profile, Password, cancellationToken).ConfigureAwait(true);
            if (!outcome.Succeeded)
            {
                Status = "Failed: " + outcome.Message;
                return;
            }

            var savedPassword = Password.Length > 0 ? Password : null;
            if (!Save())
            {
                return;
            }

            Session?.Dispose();
            Session = factory.Open(profile, savedPassword);
            var ns = profile.AriadneNamespace ?? string.Empty;
            Eql = new EqlConsoleViewModel(new EqlConsole(Session.Connector, ns));
            Types = string.IsNullOrWhiteSpace(ns) ? null : new SchemaEditorViewModel(new SchemaEditor(Session.Connector, ns));
            Canvas = string.IsNullOrWhiteSpace(ns) ? null : new EntityCanvasViewModel(Session.Connector, ns, ImageStore, Recents);
            if (Canvas is not null && pendingView is not null && profile.IsFile && string.Equals(Path.GetDirectoryName(pendingView), Path.GetDirectoryName(profile.FilePath), StringComparison.Ordinal))
            {
                var view = pendingView;
                pendingView = null;
                await Canvas.OpenViewAsync(view).ConfigureAwait(true);
            }

            Search = Canvas is null ? null : new SearchBuilderViewModel(Session.Connector, ns, Canvas.AddNetworksAsync);
            Reports = Canvas is null ? null : new ReportViewModel(Session.Connector, Canvas);
            Status = "Connected to " + profile.Name + ".";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Closes the open session.</summary>
    public void Disconnect()
    {
        var closing = Session;
        Eql = null;
        Types = null;
        Canvas = null;
        Search = null;
        Reports = null;
        Session = null;
        closing?.Dispose();
        Status = "Disconnected.";
    }

    /// <inheritdoc/>
    public void Dispose() => Disconnect();

    private void Select(ConnectionProfile profile)
    {
        selected = profile;
        OnPropertyChanged(nameof(Selected));
        Fill(profile);
        Status = "Selected " + profile.Name + ".";
    }

    private void Fill(ConnectionProfile profile)
    {
        Name = profile.Name;
        QueryEndpoint = profile.IsFile ? profile.FilePath : profile.QueryEndpoint.AbsoluteUri;
        UpdateEndpoint = profile.UpdateEndpoint?.AbsoluteUri ?? string.Empty;
        DefaultGraph = profile.DefaultGraph?.AbsoluteUri ?? string.Empty;
        AriadneNamespace = profile.AriadneNamespace ?? string.Empty;
        Username = profile.Username ?? string.Empty;
        Password = string.Empty;
    }

    private bool TryRead(out ConnectionProfile profile, out string problem)
    {
        profile = default!;
        var trimmed = Name.Trim();
        if (trimmed.Length == 0)
        {
            problem = "Give the connection a name.";
            return false;
        }

        if (!Uri.TryCreate(QueryEndpoint.Trim(), UriKind.Absolute, out var query) || query.Scheme is not ("http" or "https" or "file"))
        {
            problem = "The query endpoint must be an http or https URL, or the path of a local file.";
            return false;
        }

        if (!TryOptionalUri(UpdateEndpoint, out var update) || update is { Scheme: not ("http" or "https") } || (query.IsFile && update is not null))
        {
            problem = "The update endpoint must be blank or an http or https URL.";
            return false;
        }

        if (!TryOptionalUri(DefaultGraph, out var graph))
        {
            problem = "The default graph must be blank or an absolute IRI.";
            return false;
        }

        var user = Username.Trim();
        var key = user.Length > 0 ? "morse:" + trimmed : null;
        var ns = AriadneNamespace.Trim();
        profile = new ConnectionProfile(trimmed, query, update, graph, key, user.Length > 0 ? user : null, ns.Length > 0 ? ns : null);
        problem = string.Empty;
        return true;
    }

    private static bool TryOptionalUri(string text, out Uri? uri)
    {
        uri = null;
        var trimmed = text.Trim();
        return trimmed.Length == 0 || Uri.TryCreate(trimmed, UriKind.Absolute, out uri);
    }

    private void Persist() => store?.Save(new Workspace([.. profiles.Items], [.. history]));
}
