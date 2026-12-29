namespace AbRdfSuite.AppCore;

/// <summary>One editor tab of the SPARQL workbench: its text, syntax, connection and last result. Tabs run independently.</summary>
public sealed class EditorTabViewModel : ObservableObject
{
    private readonly Func<ConnectionProfile, QueryWorkbench> workbenchFactory;
    private readonly Action<string> recordHistory;
    private readonly Action<RunRecord>? recordRun;
    private ConnectionProfile profile;
    private string queryText;
    private string syntax;
    private string status = "Ready.";
    private bool isRunning;
    private WorkbenchResult? result;
    private CancellationTokenSource? running;

    /// <summary>Initializes a new instance of the <see cref="EditorTabViewModel"/> class.</summary>
    /// <param name="workbenchFactory">Makes a workbench for a connection profile.</param>
    /// <param name="recordHistory">Called with the text of every run that did not fail.</param>
    /// <param name="title">The tab title, for example <c>Query 2</c>.</param>
    /// <param name="profile">The connection the tab runs against.</param>
    /// <param name="queryText">The initial text.</param>
    /// <param name="syntax">The highlighting name.</param>
    /// <param name="recordRun">Called with a record of every run, including failed and cancelled ones.</param>
    public EditorTabViewModel(
        Func<ConnectionProfile, QueryWorkbench> workbenchFactory,
        Action<string> recordHistory,
        string title,
        ConnectionProfile profile,
        string queryText,
        string syntax,
        Action<RunRecord>? recordRun = null)
    {
        ArgumentNullException.ThrowIfNull(workbenchFactory);
        ArgumentNullException.ThrowIfNull(recordHistory);
        ArgumentNullException.ThrowIfNull(profile);
        this.workbenchFactory = workbenchFactory;
        this.recordHistory = recordHistory;
        this.recordRun = recordRun;
        Title = title;
        this.profile = profile;
        this.queryText = queryText;
        this.syntax = syntax;
    }

    /// <summary>Gets the default text of a new tab.</summary>
    public static string DefaultText => "SELECT ?s ?p ?o\nWHERE { ?s ?p ?o }\nLIMIT 25";

    /// <summary>Gets the tab title.</summary>
    public string Title { get; }

    /// <summary>Gets the text on the tab header: the title and the connection name.</summary>
    public string Header => Title + " · " + Profile.Name;

    /// <summary>Gets or sets the connection used for the next run.</summary>
    public ConnectionProfile Profile
    {
        get => profile;
        set
        {
            if (SetProperty(ref profile, value))
            {
                OnPropertyChanged(nameof(Header));
            }
        }
    }

    /// <summary>Gets or sets the text in the editor.</summary>
    public string QueryText
    {
        get => queryText;
        set => SetProperty(ref queryText, value);
    }

    /// <summary>Gets or sets the highlighting name.</summary>
    public string Syntax
    {
        get => syntax;
        set => SetProperty(ref syntax, value);
    }

    /// <summary>Gets the one-line status shown under the results.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets a value indicating whether a request is in flight.</summary>
    public bool IsRunning
    {
        get => isRunning;
        private set => SetProperty(ref isRunning, value);
    }

    /// <summary>Gets the last result, if any.</summary>
    public WorkbenchResult? Result
    {
        get => result;
        private set => SetProperty(ref result, value);
    }

    /// <summary>Runs the text against the connection. Ignored while a run of this tab is in flight.</summary>
    /// <returns>A task that completes when the result is available.</returns>
    public async Task RunAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        Status = "Running…";
        using var source = new CancellationTokenSource();
        running = source;
        try
        {
            var text = QueryText;
            var connection = Profile.Name;
            var startedAt = DateTimeOffset.Now;
            QueryWorkbench workbench;
            try
            {
                workbench = workbenchFactory(Profile);
            }
            catch (Exception ex) when (ex is VDS.RDF.RdfException or IOException or UnauthorizedAccessException)
            {
                // Opening a local file connection reads the file; a damaged or locked one fails here, before any query runs.
                Status = "Error: could not open " + Profile.Name + ": " + ex.Message;
                return;
            }

            var outcome = await workbench.RunAsync(text, source.Token).ConfigureAwait(true);
            recordRun?.Invoke(new RunRecord(text, connection, startedAt, (long)outcome.Elapsed.TotalMilliseconds, outcome.Kind != WorkbenchResultKind.Error, outcome.Message));
            Result = outcome;
            Status = outcome.Kind == WorkbenchResultKind.Error
                ? "Error: " + outcome.Message
                : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{outcome.Message} ({outcome.Elapsed.TotalMilliseconds:0} ms)");
            if (outcome.Kind != WorkbenchResultKind.Error)
            {
                recordHistory(text);
            }
        }
        finally
        {
            running = null;
            IsRunning = false;
        }
    }

    /// <summary>Cancels the request in flight, if any.</summary>
    public void Cancel() => running?.Cancel();
}
