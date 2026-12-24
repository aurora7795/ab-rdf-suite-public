using System.Collections.ObjectModel;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;

namespace AbRdfSuite.AppCore;

/// <summary>
/// State of the Changes tab (#46): the change sets an AI client has proposed through <c>abrdf-mcp --changes</c>, what each would do to the data, and the
/// two decisions a person can take. Approving is the only way a proposal reaches the store; the proposing client has no such tool.
/// </summary>
public sealed class ChangeReviewViewModel : ObservableObject, IDisposable
{
    private readonly IStoreConnector connector;
    private readonly ChangeSetService service;
    private readonly string reviewer;
    private ChangeSet? selected;
    private ChangeSetDiff? diff;
    private string status = string.Empty;
    private bool isBusy;
    private bool showAll;
    private string note = string.Empty;

    /// <summary>Initializes a new instance of the <see cref="ChangeReviewViewModel"/> class.</summary>
    /// <param name="connector">The store the changes would be applied to.</param>
    /// <param name="folder">The folder the proposals are kept in; it is the same folder the MCP server writes to.</param>
    /// <param name="defaultNamespace">The Ariadne namespace of the data.</param>
    /// <param name="reviewer">The name recorded as the one who approved or rejected.</param>
    public ChangeReviewViewModel(IStoreConnector connector, string folder, string defaultNamespace, string? reviewer = null)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        this.connector = connector;
        Folder = folder;
        this.reviewer = string.IsNullOrWhiteSpace(reviewer) ? Environment.UserName : reviewer;
        service = new ChangeSetService(connector, new FileChangeSetStore(folder), defaultNamespace: defaultNamespace);
    }

    /// <summary>Gets the folder the proposals are read from.</summary>
    public string Folder { get; }

    /// <summary>Gets the change sets shown, newest first.</summary>
    public ObservableCollection<ChangeSet> Changes { get; } = [];

    /// <summary>Gets or sets a value indicating whether decided change sets are listed too.</summary>
    public bool ShowAll
    {
        get => showAll;
        set
        {
            if (SetProperty(ref showAll, value))
            {
                _ = RefreshAsync();
            }
        }
    }

    /// <summary>Gets or sets the change set being reviewed.</summary>
    public ChangeSet? Selected
    {
        get => selected;
        set
        {
            if (SetProperty(ref selected, value))
            {
                OnPropertyChanged(nameof(CanDecide));
                _ = LoadDiffAsync();
            }
        }
    }

    /// <summary>Gets what the selected change set would do, or <see langword="null"/> when none is selected or the diff could not be read.</summary>
    public ChangeSetDiff? Diff
    {
        get => diff;
        private set => SetProperty(ref diff, value);
    }

    /// <summary>Gets or sets the reason given when rejecting; it is kept with the change set.</summary>
    public string Note
    {
        get => note;
        set => SetProperty(ref note, value);
    }

    /// <summary>Gets the last message, for the status line and the activity log.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets a value indicating whether a read or a decision is running.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanDecide));
            }
        }
    }

    /// <summary>Gets a value indicating whether the selected change set is waiting for a decision and nothing else is running.</summary>
    public bool CanDecide => !IsBusy && Selected?.Status == ChangeSetStatus.Pending;

    /// <summary>Reads the folder again, keeping the selection when the change set is still listed.</summary>
    /// <returns>A task that completes when the list is current.</returns>
    public async Task RefreshAsync()
    {
        try
        {
            var all = await service.ListAsync(ShowAll ? null : ChangeSetStatus.Pending).ConfigureAwait(true);
            var keep = Selected?.Id;
            Changes.Clear();
            foreach (var set in all.OrderByDescending(s => s.CreatedAt))
            {
                Changes.Add(set);
            }

            Selected = Changes.FirstOrDefault(s => s.Id == keep) ?? Changes.FirstOrDefault();
            Status = Changes.Count == 0
                ? (ShowAll ? "No change sets in " + Folder + "." : "Nothing is waiting for review.")
                : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Changes.Count} change set(s) {(ShowAll ? "listed" : "waiting for review")}.");
        }
        catch (Exception ex) when (ex is AriadneChangeSetException or IOException or UnauthorizedAccessException)
        {
            Status = "The change sets could not be read: " + ex.Message;
        }
    }

    /// <summary>Applies the selected change set to the store.</summary>
    /// <returns>A task that completes when the decision is recorded.</returns>
    public Task ApproveAsync() => DecideAsync(async set =>
    {
        var result = await service.ApproveAsync(set.Id, reviewer).ConfigureAwait(true);
        return result.Status == ChangeSetStatus.Approved
            ? "Applied " + result.Id + ": " + result.Title + "."
            : "The store refused " + result.Id + "; nothing was applied. " + result.Note;
    });

    /// <summary>Records that the selected change set is not applied.</summary>
    /// <returns>A task that completes when the decision is recorded.</returns>
    public Task RejectAsync() => DecideAsync(async set =>
    {
        var result = await service.RejectAsync(set.Id, reviewer, string.IsNullOrWhiteSpace(Note) ? null : Note.Trim()).ConfigureAwait(true);
        Note = string.Empty;
        return "Rejected " + result.Id + ": " + result.Title + ".";
    });

    /// <inheritdoc/>
    public void Dispose() => service.Dispose();

    private async Task DecideAsync(Func<ChangeSet, Task<string>> decide)
    {
        if (Selected is not { Status: ChangeSetStatus.Pending } set || IsBusy)
        {
            return;
        }

        IsBusy = true;
        string message;
        try
        {
            message = await decide(set).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is AriadneChangeSetException or AriadneGeneralException or StoreException or IOException or UnauthorizedAccessException)
        {
            message = "Not applied: " + ex.Message;
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation; the store may still have applied the update.
            message = "Not confirmed: the store did not answer in time. Check the store before approving again; the change set is still marked pending.";
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync().ConfigureAwait(true);
        Status = message;
    }

    private async Task LoadDiffAsync()
    {
        var set = Selected;
        Diff = null;
        if (set is null)
        {
            return;
        }

        try
        {
            var built = await ChangeSetDiff.BuildAsync(set, connector).ConfigureAwait(true);
            if (ReferenceEquals(Selected, set))
            {
                Diff = built;
            }
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or ArgumentException or InvalidOperationException or VDS.RDF.RdfException or System.Xml.XmlException)
        {
            Status = "The effect of " + set.Id + " could not be worked out: " + ex.Message;
        }
        catch (OperationCanceledException)
        {
            Status = "The effect of " + set.Id + " could not be worked out: the store did not answer in time.";
        }
    }
}
