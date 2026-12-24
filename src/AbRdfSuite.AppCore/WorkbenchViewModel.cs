using System.Collections.ObjectModel;
using System.ComponentModel;

namespace AbRdfSuite.AppCore;

/// <summary>
/// State of the SPARQL workbench window: the saved connections, the history and several editor tabs. The members
/// <see cref="Profile"/>, <see cref="QueryText"/>, <see cref="Status"/>, <see cref="IsRunning"/>, <see cref="Result"/>,
/// <see cref="RunAsync"/> and <see cref="Cancel"/> act on <see cref="ActiveTab"/>.
/// </summary>
public sealed class WorkbenchViewModel : ObservableObject
{
    private int maximumHistory = 100;
    private const string DefaultSyntax = "SparqlQuery11";

    private readonly Func<ConnectionProfile, QueryWorkbench> workbenchFactory;
    private readonly WorkspaceStore? store;
    private readonly TabsStore? tabsStore;
    private string lastSaveError = string.Empty;
    private readonly RunHistoryStore? runStore;
    private readonly ProfileList profileList;
    private int tabCounter;

    /// <summary>Gets or sets how many statements are kept in the history.</summary>
    public int HistorySize
    {
        get => maximumHistory;
        set
        {
            maximumHistory = Math.Max(0, value);
            Runs.Limit = maximumHistory;
            Runs.Trim();
        }
    }

    private EditorTabViewModel activeTab;

    /// <summary>Initializes a new instance of the <see cref="WorkbenchViewModel"/> class.</summary>
    /// <param name="workbenchFactory">Makes a workbench for a connection profile; the client supplies the HTTP wiring.</param>
    /// <param name="profile">The profile selected at start.</param>
    /// <param name="store">Where saved connections and history are kept; <see langword="null"/> keeps them in memory only.</param>
    /// <param name="tabsStore">Where the open tabs are kept; <see langword="null"/> starts with one tab and keeps none.</param>
    /// <param name="runStore">Where the runs (time, connection, outcome) are kept; <see langword="null"/> keeps them in memory only.</param>
    public WorkbenchViewModel(
        Func<ConnectionProfile, QueryWorkbench> workbenchFactory,
        ConnectionProfile profile,
        WorkspaceStore? store = null,
        TabsStore? tabsStore = null,
        RunHistoryStore? runStore = null)
    {
        ArgumentNullException.ThrowIfNull(workbenchFactory);
        ArgumentNullException.ThrowIfNull(profile);
        this.workbenchFactory = workbenchFactory;
        this.store = store;
        this.tabsStore = tabsStore;
        this.runStore = runStore;
        Runs = new RunHistory(runStore?.Load());
        var saved = store?.Load() ?? new Workspace([profile], []);
        profileList = new ProfileList(saved.Profiles);
        History = [.. saved.History];
        var start = profileList.Find(profile.Name) ?? profileList.Items[0];

        if (tabsStore?.Load() is { } session)
        {
            foreach (var tab in session.Tabs)
            {
                Tabs.Add(MakeTab(tab.Title, profileList.Find(tab.ProfileName) ?? start, tab.QueryText, tab.Syntax));
            }

            tabCounter = Math.Max(tabCounter, Tabs.Count);
            activeTab = Tabs[Math.Clamp(session.Active, 0, Tabs.Count - 1)];
        }
        else
        {
            activeTab = NewTab(start, select: false);
        }

        activeTab.PropertyChanged += ActiveTabChanged;
    }

    /// <summary>Reads an RDF file into the active tab's store.</summary>
    /// <param name="path">The file (<c>.ttl</c>, <c>.nq</c> or <c>.jsonld</c>).</param>
    /// <param name="graph">The graph IRI that receives every triple, or blank.</param>
    /// <returns>The outcome; a file that does not parse changes nothing.</returns>
    public Task<TransferOutcome> ImportRdfAsync(string path, string? graph) =>
        RdfFileTransfer.ImportAsync(workbenchFactory(Profile).Connector, path, graph);

    /// <summary>Writes the active tab's store, or one graph of it, to an RDF file.</summary>
    /// <param name="path">The file to write.</param>
    /// <param name="graph">The graph IRI to read, or blank for every graph.</param>
    /// <returns>The outcome.</returns>
    public Task<TransferOutcome> ExportRdfAsync(string path, string? graph) =>
        RdfFileTransfer.ExportGraphAsync(workbenchFactory(Profile).Connector, path, graph);

    /// <summary>Gets the saved connections.</summary>
    public ObservableCollection<ConnectionProfile> Profiles => profileList.Items;

    /// <summary>Gets the runs with their time, connection and outcome, newest first. See <see cref="RunHistory.Search"/>.</summary>
    public RunHistory Runs { get; }

    /// <summary>Gets the statements run so far, newest first.</summary>
    public ObservableCollection<string> History { get; } = [];

    /// <summary>Gets the open editor tabs, left to right.</summary>
    public ObservableCollection<EditorTabViewModel> Tabs { get; } = [];

    /// <summary>Gets or sets the tab in front.</summary>
    public EditorTabViewModel ActiveTab
    {
        get => activeTab;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!Tabs.Contains(value) || value == activeTab)
            {
                return;
            }

            activeTab.PropertyChanged -= ActiveTabChanged;
            activeTab = value;
            activeTab.PropertyChanged += ActiveTabChanged;
            OnPropertyChanged(nameof(ActiveTab));
            foreach (var name in ForwardedProperties)
            {
                OnPropertyChanged(name);
            }

            SaveTabs();
        }
    }

    /// <summary>Gets or sets the connection used for the next run of the active tab.</summary>
    public ConnectionProfile Profile
    {
        get => activeTab.Profile;
        set => activeTab.Profile = value;
    }

    /// <summary>Gets or sets the text of the active tab.</summary>
    public string QueryText
    {
        get => activeTab.QueryText;
        set => activeTab.QueryText = value;
    }

    /// <summary>Gets the status line of the active tab.</summary>
    public string Status => activeTab.Status;

    /// <summary>Gets a value indicating whether the active tab has a request in flight.</summary>
    public bool IsRunning => activeTab.IsRunning;

    /// <summary>Gets the last result of the active tab, if any.</summary>
    public WorkbenchResult? Result => activeTab.Result;

    private static string[] ForwardedProperties => [nameof(Profile), nameof(QueryText), nameof(Status), nameof(IsRunning), nameof(Result)];

    /// <summary>Opens a new tab on a connection and brings it to the front.</summary>
    /// <param name="profile">The connection; the one of the active tab when <see langword="null"/>.</param>
    /// <returns>The new tab.</returns>
    public EditorTabViewModel NewTab(ConnectionProfile? profile = null) => NewTab(profile ?? Profile, select: true);

    /// <summary>Closes a tab. The last tab cannot be closed.</summary>
    /// <param name="tab">The tab to close.</param>
    /// <returns><see langword="true"/> when the tab was closed.</returns>
    public bool CloseTab(EditorTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        var index = Tabs.IndexOf(tab);
        if (index < 0 || Tabs.Count == 1)
        {
            return false;
        }

        tab.Cancel();
        if (tab == activeTab)
        {
            ActiveTab = Tabs[index == 0 ? 1 : index - 1];
        }

        Tabs.Remove(tab);
        SaveTabs();
        return true;
    }

    /// <summary>Runs the text of the active tab. Ignored while that tab has a run in flight.</summary>
    /// <returns>A task that completes when the result is available.</returns>
    public async Task RunAsync()
    {
        var tab = activeTab;
        await tab.RunAsync().ConfigureAwait(true);
        SaveTabs();
    }

    /// <summary>Saves a connection under a name, replacing a saved one with the same name, and selects it in the active tab.</summary>
    /// <param name="saved">The connection to keep.</param>
    public void SaveProfile(ConnectionProfile saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        profileList.Save(saved);

        foreach (var tab in Tabs.Where(t => t.Profile.Name == saved.Name))
        {
            tab.Profile = saved;
        }

        Profile = saved;
        Persist();
        SaveTabs();
    }

    /// <summary>Removes a saved connection. The last one cannot be removed. Tabs on it move to the first connection.</summary>
    /// <param name="name">The connection name.</param>
    /// <returns><see langword="true"/> when a connection was removed.</returns>
    public bool DeleteProfile(string name)
    {
        if (!profileList.Delete(name))
        {
            return false;
        }

        foreach (var tab in Tabs.Where(t => t.Profile.Name == name))
        {
            tab.Profile = Profiles[0];
        }

        Persist();
        SaveTabs();
        return true;
    }

    /// <summary>Forgets all history.</summary>
    public void ClearHistory()
    {
        History.Clear();
        Runs.Clear();
        Persist();
        SaveRuns();
    }

    /// <summary>Removes one run from the history window, and its text from the statement list when no other run used it.</summary>
    /// <param name="run">The run.</param>
    /// <returns><see langword="true"/> when the run was in the history.</returns>
    public bool DeleteRun(RunRecord run)
    {
        if (!Runs.Remove(run))
        {
            return false;
        }

        if (!Runs.Items.Any(r => r.Text == run.Text) && History.Remove(run.Text))
        {
            Persist();
        }

        SaveRuns();
        return true;
    }

    /// <summary>Makes the connection of a run the active tab's connection, when it still exists.</summary>
    /// <param name="run">The run.</param>
    /// <returns><see langword="true"/> when the connection was found.</returns>
    public bool UseConnectionOf(RunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var found = profileList.Find(run.Connection);
        if (found is null)
        {
            return false;
        }

        Profile = found;
        return true;
    }

    /// <summary>Cancels the request in flight in the active tab, if any.</summary>
    public void Cancel() => activeTab.Cancel();

    /// <summary>Writes the open tabs, their text and the tab in front, when a tabs store was given.</summary>
    public void SaveTabs() =>
        KeepOnDisk(() => tabsStore?.Save(new TabsSession([.. Tabs.Select(t => new EditorTabState(t.Title, t.Profile.Name, t.QueryText, t.Syntax))], Tabs.IndexOf(activeTab))));

    /// <summary>Gets why the last save of the tabs or connections failed, or an empty string when it worked. A failed save never fails the action that caused it.</summary>
    public string LastSaveError
    {
        get => lastSaveError;
        private set => SetProperty(ref lastSaveError, value);
    }

    private void KeepOnDisk(Action save)
    {
        try
        {
            save();
            LastSaveError = string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastSaveError = "Could not save: " + ex.Message;
        }
    }

    private EditorTabViewModel NewTab(ConnectionProfile profile, bool select)
    {
        var tab = MakeTab("Query " + (++tabCounter).ToString(System.Globalization.CultureInfo.InvariantCulture), profile, EditorTabViewModel.DefaultText, DefaultSyntax);
        Tabs.Add(tab);
        if (select)
        {
            ActiveTab = tab;
        }

        return tab;
    }

    private EditorTabViewModel MakeTab(string title, ConnectionProfile profile, string text, string syntax) =>
        new(workbenchFactory, RecordHistory, title, profile, text, syntax, RecordRun);

    private void RecordRun(RunRecord run)
    {
        Runs.Add(run);
        SaveRuns();
    }

    private void SaveRuns() => KeepOnDisk(() => runStore?.Save(Runs.Items));

    private void RecordHistory(string text)
    {
        History.Remove(text);
        History.Insert(0, text);
        while (History.Count > maximumHistory)
        {
            History.RemoveAt(History.Count - 1);
        }

        Persist();
    }

    private void ActiveTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is { } name && ForwardedProperties.Contains(name))
        {
            OnPropertyChanged(name);
        }
    }

    private void Persist() => KeepOnDisk(() => store?.Save(new Workspace([.. Profiles], [.. History])));
}
