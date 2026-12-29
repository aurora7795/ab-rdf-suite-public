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
    private readonly LayoutStore? layoutStore;
    private DocumentTab? activeDocument;
    private EntityCanvasViewModel? activeCanvas;
    private string ns = string.Empty;
    private string? pendingView;
    private readonly SettingsStore? settingsStore;
    private AppSettings settings;

    /// <summary>Initializes a new instance of the <see cref="ShellViewModel"/> class.</summary>
    /// <param name="credentials">Where passwords are kept.</param>
    /// <param name="factory">Opens and tests connections.</param>
    /// <param name="store">Where profiles are kept; <see langword="null"/> keeps them in memory only.</param>
    /// <param name="settingsStore">Where settings are kept; <see langword="null"/> keeps them in memory only.</param>
    /// <param name="layoutStore">Where the open tabs of each connection are kept; <see langword="null"/> keeps none.</param>
    public ShellViewModel(ICredentialStore credentials, ConnectionFactory factory, WorkspaceStore? store = null, SettingsStore? settingsStore = null, LayoutStore? layoutStore = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(factory);
        this.credentials = credentials;
        this.factory = factory;
        this.store = store;
        this.settingsStore = settingsStore;
        this.layoutStore = layoutStore;
        Documents.CollectionChanged += (_, _) =>
        {
            foreach (var tab in Documents)
            {
                tab.CanClose = Documents.Count(d => d.Kind == tab.Kind) > 1;
            }

            OnPropertyChanged(nameof(Canvas));
            OnPropertyChanged(nameof(Search));
            OnPropertyChanged(nameof(Reports));
            OnPropertyChanged(nameof(Eql));
            OnPropertyChanged(nameof(Types));
        };
        settings = settingsStore?.Load() ?? AppSettings.Default;
        Recents.Limit = Math.Max(1, settings.HistorySize);
        Log.Watch("Shell", this, () => Status);
        var saved = store?.Load() ?? Workspace.Default;
        profiles = new ProfileList(saved.Profiles);
        history = saved.History;
        Select(profiles.Items[0]);
    }

    /// <summary>Gets what the client has done and what went wrong, for the log and errors panes.</summary>
    public ActivityLog Log { get; } = new();

    /// <summary>Gets the settings in force.</summary>
    public AppSettings Settings
    {
        get => settings;
        private set => SetProperty(ref settings, value);
    }

    /// <summary>Applies new settings and keeps them for the next run.</summary>
    /// <param name="next">The settings; out-of-range values are brought back into range.</param>
    public void ApplySettings(AppSettings next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Settings = next.Normalized();
        Recents.Limit = Math.Max(1, Settings.HistorySize);
        try
        {
            settingsStore?.Save(Settings);
            Log.Add(LogLevel.Info, "Settings", "Settings saved.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Add(LogLevel.Error, "Settings", "The settings could not be saved: " + ex.Message);
        }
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
                OnPropertyChanged(nameof(ConnectionName));
                OnPropertyChanged(nameof(ConnectionDetail));
            }
        }
    }

    /// <summary>Reads an RDF file into the open connection's store and shows the outcome in <see cref="Status"/>.</summary>
    /// <param name="path">The file (<c>.ttl</c>, <c>.nq</c> or <c>.jsonld</c>).</param>
    /// <param name="graph">The graph IRI that receives every triple, or blank.</param>
    /// <returns>A task that completes when the import has finished.</returns>
    public async Task ImportFileAsync(string path, string? graph)
    {
        if (Session is not { } open)
        {
            Status = "Connect first.";
            return;
        }

        Status = "Importing…";
        var outcome = await RdfFileTransfer.ImportAsync(open.Connector, path, graph).ConfigureAwait(true);
        Status = outcome.Succeeded ? outcome.Message : "Error: " + outcome.Message;
    }

    /// <summary>Gets the name of the open connection, or an empty string.</summary>
    public string ConnectionName => Session?.Profile.Name ?? string.Empty;

    /// <summary>Gets a short form of the open connection's endpoint (host and path, or the file name), or an empty string.</summary>
    public string ConnectionDetail => Session is null ? string.Empty : DisplayEndpoint(Session.Profile.QueryEndpoint.IsFile ? Session.Profile.QueryEndpoint.LocalPath : Session.Profile.QueryEndpoint.ToString());

    /// <summary>Shortens an endpoint or file path for display: <c>host:port/path</c> for a URL, the file name for a path.</summary>
    /// <param name="endpoint">The endpoint or path.</param>
    /// <returns>The short form.</returns>
    public static string DisplayEndpoint(string? endpoint)
    {
        var text = (endpoint ?? string.Empty).Trim();
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            return uri.Authority + uri.AbsolutePath.TrimEnd('/');
        }

        return text.Length == 0 ? text : Path.GetFileName(text.TrimEnd('/', '\\')) is { Length: > 0 } name ? name : text;
    }

    /// <summary>Brings the first tab of a kind to the front, or opens one when there is none.</summary>
    /// <param name="kind">What kind of tab to show.</param>
    /// <returns>The tab, or <see langword="null"/> when no connection is open.</returns>
    public DocumentTab? ShowDocument(DocumentKind kind)
    {
        if (Session is null)
        {
            return null;
        }

        if (Documents.FirstOrDefault(d => d.Kind == kind) is { } existing)
        {
            ActiveDocument = existing;
            return existing;
        }

        return OpenDocument(kind);
    }

    /// <summary>Gets the open tabs, in order.</summary>
    public ObservableCollection<DocumentTab> Documents { get; } = [];

    /// <summary>Gets or sets the tab in front.</summary>
    public DocumentTab? ActiveDocument
    {
        get => activeDocument;
        set
        {
            if (SetProperty(ref activeDocument, value))
            {
                if (value?.Content is EntityCanvasViewModel shown)
                {
                    activeCanvas = shown;
                }

                SaveLayout();
            }
        }
    }

    /// <summary>Gets the first Canvas tab's state while connected with a namespace, otherwise <see langword="null"/>.</summary>
    public EntityCanvasViewModel? Canvas => First<EntityCanvasViewModel>(DocumentKind.Canvas);

    /// <summary>Gets the first Search tab's state while connected with a namespace, otherwise <see langword="null"/>.</summary>
    public SearchBuilderViewModel? Search => First<SearchBuilderViewModel>(DocumentKind.Search);

    /// <summary>Gets the first Reports tab's state while connected with a namespace, otherwise <see langword="null"/>.</summary>
    public ReportViewModel? Reports => First<ReportViewModel>(DocumentKind.Reports);

    /// <summary>Gets the first Types tab's state while connected, otherwise <see langword="null"/>.</summary>
    public SchemaEditorViewModel? Types => First<SchemaEditorViewModel>(DocumentKind.Types);

    /// <summary>Gets the first EQL tab's state while connected, otherwise <see langword="null"/>.</summary>
    public EqlConsoleViewModel? Eql => First<EqlConsoleViewModel>(DocumentKind.Eql);

    /// <summary>Gets or sets where entity type pictures are kept. Replaced in tests.</summary>
    public TypeImageStore ImageStore { get; set; } = TypeImageStore.Default();

    /// <summary>Gets or sets the list of recently used view files. Replaced in tests.</summary>
    public RecentFiles Recents { get; set; } = RecentFiles.Default();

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
            ns = string.IsNullOrWhiteSpace(profile.AriadneNamespace) ? Settings.DefaultNamespace : profile.AriadneNamespace;
            Documents.Clear();
            activeCanvas = null;
            var layout = layoutStore?.Load(profile.Name);
            if (layout is { Documents.Count: > 0 })
            {
                foreach (var saved in layout.Documents)
                {
                    await RestoreAsync(saved).ConfigureAwait(true);
                }

                ActiveDocument = Documents.Count == 0 ? null : Documents[Math.Clamp(layout.Active, 0, Documents.Count - 1)];
            }
            else
            {
                foreach (var kind in new[] { DocumentKind.Overview, DocumentKind.Canvas, DocumentKind.Search, DocumentKind.Reports, DocumentKind.Eql, DocumentKind.Types })
                {
                    Documents.Add(Create(kind, canvasFor: null));
                }

                ActiveDocument = Documents[0];
            }

            if (Canvas is not null && pendingView is not null && profile.IsFile && string.Equals(Path.GetDirectoryName(pendingView), Path.GetDirectoryName(profile.FilePath), StringComparison.Ordinal))
            {
                var view = pendingView;
                pendingView = null;
                await Canvas.OpenViewAsync(view).ConfigureAwait(true);
            }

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
        SaveLayout();
        Documents.Clear();
        Floating.Clear();
        activeDocument = null;
        OnPropertyChanged(nameof(ActiveDocument));
        activeCanvas = null;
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

    /// <summary>Opens a new tab of a kind, in front.</summary>
    /// <param name="kind">What kind of tab to open.</param>
    /// <returns>The tab, or <see langword="null"/> when no connection is open.</returns>
    public DocumentTab? OpenDocument(DocumentKind kind)
    {
        if (Session is null)
        {
            return null;
        }

        var tab = Create(kind, canvasFor: null);
        Documents.Add(tab);
        ActiveDocument = tab;
        return tab;
    }

    /// <summary>Closes a tab, unless it is the last one of its kind.</summary>
    /// <param name="tab">The tab to close.</param>
    public void CloseDocument(DocumentTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (tab.CanClose)
        {
            RemoveDocument(tab);
        }
    }

    private void RemoveDocument(DocumentTab tab)
    {
        var index = Documents.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        Documents.RemoveAt(index);
        if (tab.Content is EntityCanvasViewModel closed && ReferenceEquals(activeCanvas, closed))
        {
            activeCanvas = null;
        }

        if (ReferenceEquals(ActiveDocument, tab))
        {
            ActiveDocument = Documents.Count == 0 ? null : Documents[Math.Min(index, Documents.Count - 1)];
        }
        else
        {
            SaveLayout();
        }
    }

    /// <summary>Gets the tabs that have been taken out into windows of their own.</summary>
    public ObservableCollection<DocumentTab> Floating { get; } = [];

    /// <summary>Takes a tab out of the strip so that it can live in its own window; its content stays alive.</summary>
    /// <param name="tab">The tab to take out.</param>
    /// <returns><see langword="true"/> when the tab was in the strip.</returns>
    public bool Detach(DocumentTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (!Documents.Contains(tab))
        {
            return false;
        }

        RemoveDocument(tab);
        Floating.Add(tab);
        return true;
    }

    /// <summary>Puts a tab from its own window back at the end of the strip, in front.</summary>
    /// <param name="tab">The tab to put back.</param>
    public void Redock(DocumentTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (Floating.Remove(tab) && Session is not null)
        {
            Documents.Add(tab);
            ActiveDocument = tab;
        }
    }

    /// <summary>Moves a tab one place earlier or later.</summary>
    /// <param name="tab">The tab to move.</param>
    /// <param name="offset">-1 to move it left, 1 to move it right.</param>
    public void MoveDocument(DocumentTab tab, int offset)
    {
        ArgumentNullException.ThrowIfNull(tab);
        var from = Documents.IndexOf(tab);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= Documents.Count)
        {
            return;
        }

        Documents.Move(from, to);
        SaveLayout();
    }

    /// <summary>Puts a tab at the place another tab holds, as when it is dragged there.</summary>
    /// <param name="tab">The tab to move.</param>
    /// <param name="target">The tab whose place it takes.</param>
    public void MoveDocumentTo(DocumentTab tab, DocumentTab target)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(target);
        var from = Documents.IndexOf(tab);
        var to = Documents.IndexOf(target);
        if (from < 0 || to < 0 || from == to)
        {
            return;
        }

        Documents.Move(from, to);
        SaveLayout();
    }

    private T? First<T>(DocumentKind kind)
        where T : class => Documents.FirstOrDefault(d => d.Kind == kind)?.Content as T;

    private EntityCanvasViewModel? TargetCanvas() =>
        activeCanvas ?? Documents.Select(d => d.Content).OfType<EntityCanvasViewModel>().FirstOrDefault();

    private string TitleFor(DocumentKind kind)
    {
        var name = kind == DocumentKind.Eql ? "EQL" : kind.ToString();
        var taken = Documents.Select(d => d.Title).ToHashSet(StringComparer.Ordinal);
        if (!taken.Contains(name))
        {
            return name;
        }

        for (var i = 2; ; i++)
        {
            var candidate = name + " " + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private DocumentTab Create(DocumentKind kind, EntityCanvasViewModel? canvasFor)
    {
        var connector = Session!.Connector;
        var hasNamespace = !string.IsNullOrWhiteSpace(ns);
        var title = TitleFor(kind);
        object? content = kind switch
        {
            DocumentKind.Overview => this,
            DocumentKind.Canvas when hasNamespace => new EntityCanvasViewModel(connector, ns, ImageStore, Recents),
            DocumentKind.Search when hasNamespace => new SearchBuilderViewModel(connector, ns, networks => (TargetCanvas() ?? throw new InvalidOperationException("Open a canvas to add to.")).AddNetworksAsync(networks)),
            DocumentKind.Reports when hasNamespace && (canvasFor ?? TargetCanvas()) is { } target => new ReportViewModel(connector, target),
            DocumentKind.Eql => NewEqlConsole(connector),
            DocumentKind.Types when hasNamespace => new SchemaEditorViewModel(new SchemaEditor(connector, ns)),
            DocumentKind.Changes when hasNamespace => new ChangeReviewViewModel(connector, Settings.EffectiveChangesFolder(), ns),
            _ => null,
        };
        if (content is not null && !ReferenceEquals(content, this))
        {
            WatchContent(title, content);
        }

        if (content is EntityCanvasViewModel canvas)
        {
            activeCanvas ??= canvas;
        }

        return new DocumentTab(kind, title, content);
    }

    private EqlConsoleViewModel NewEqlConsole(Ariadne.Connectors.IStoreConnector connector)
    {
        var console = new EqlConsoleViewModel(new EqlConsole(connector, ns));
        console.Assistant = new QueryAssistant(connector, ns, console, () => AssistantFactory.Create(Settings));
        Log.Watch("Assistant", console.Assistant, () => console.Assistant.Status);
        return console;
    }

    private void WatchContent(string source, object content)
    {
        switch (content)
        {
            case EntityCanvasViewModel c:
                Log.Watch(source, c, () => c.Status);
                break;
            case SearchBuilderViewModel s:
                Log.Watch(source, s, () => s.Status);
                break;
            case ReportViewModel r:
                Log.Watch(source, r, () => r.Status);
                break;
            case SchemaEditorViewModel t:
                Log.Watch(source, t, () => t.Status);
                break;
            case EqlConsoleViewModel e:
                Log.Watch(source, e, () => e.Status);
                break;
            case ChangeReviewViewModel c:
                Log.Watch(source, c, () => c.Status);
                break;
        }
    }

    private async Task RestoreAsync(SavedDocument saved)
    {
        EntityCanvasViewModel? canvasFor = null;
        if (saved.Kind == DocumentKind.Reports)
        {
            canvasFor = Documents.Select(d => d.Content).OfType<EntityCanvasViewModel>().ElementAtOrDefault(saved.CanvasIndex);
        }

        var tab = Create(saved.Kind, canvasFor);
        if (!string.IsNullOrWhiteSpace(saved.Title) && Documents.All(d => d.Title != saved.Title))
        {
            tab.Title = saved.Title;
        }

        Documents.Add(tab);
        switch (tab.Content)
        {
            case EntityCanvasViewModel canvas when saved.ViewPath is { } path && File.Exists(path):
                await canvas.OpenViewAsync(path).ConfigureAwait(true);
                break;
            case SearchBuilderViewModel search when saved.Pattern is { } pattern:
                search.LoadPattern(pattern);
                break;
        }
    }

    /// <summary>Keeps the open tabs of the connection for the next run.</summary>
    public void SaveLayout()
    {
        if (layoutStore is null || Session is null || Documents.Count == 0)
        {
            return;
        }

        var canvases = Documents.Select(d => d.Content).OfType<EntityCanvasViewModel>().ToList();
        var saved = Documents.Select(d => new SavedDocument(
            d.Kind,
            d.Title,
            (d.Content as EntityCanvasViewModel)?.CurrentViewPath,
            (d.Content as SearchBuilderViewModel)?.ToPattern(),
            d.Content is ReportViewModel r ? Math.Max(0, canvases.FindIndex(c => ReferenceEquals(c, r.Canvas))) : 0)).ToList();
        KeepOnDisk("The layout", () => layoutStore.Save(Session.Profile.Name, new SavedLayout(saved, Math.Max(0, activeDocument is null ? 0 : Documents.IndexOf(activeDocument)))));
    }

    private void Persist() => KeepOnDisk("The connections", () => store?.Save(new Workspace([.. profiles.Items], [.. history])));

    /// <summary>Runs a save of session state. A failed write is logged and never fails the action that caused it.</summary>
    private void KeepOnDisk(string what, Action save)
    {
        try
        {
            save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Add(LogLevel.Error, "Storage", what + " could not be saved: " + ex.Message);
        }
    }
}
