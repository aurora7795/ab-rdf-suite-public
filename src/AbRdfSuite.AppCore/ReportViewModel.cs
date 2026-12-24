using System.Collections.ObjectModel;
using System.Globalization;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Dml;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Reports;

namespace AbRdfSuite.AppCore;

/// <summary>Which way a report follows ownership.</summary>
public enum ReportKind
{
    /// <summary>Everything the entity owns, directly or through other entities.</summary>
    Owns,

    /// <summary>Everything that owns the entity, directly or through other entities.</summary>
    OwnedBy,
}

/// <summary>A line of an ownership report.</summary>
/// <param name="Iri">The IRI that is owned or owns.</param>
/// <param name="Label">The label, or the end of the IRI when it is not an entity or has no label.</param>
/// <param name="TypeName">The entity type, or empty when the IRI is not an entity.</param>
public sealed record ReportRow(string Iri, string Label, string TypeName);

/// <summary>
/// State of the Reports tab: who owns the selected entity and what it owns. An entity owns every IRI reachable from it
/// through statements, apart from its type; the library does the walking (<see cref="ReportService"/>).
/// </summary>
public sealed class ReportViewModel : ObservableObject
{
    private const int RowLimit = 500;

    private readonly ReportService reports;
    private readonly DmlService dml;
    private readonly EntityCanvasViewModel canvas;
    private GraphExplorer? graph;
    private NetworkSearchResult? last;
    private string title = "Reports";
    private ReportKind? lastKind;
    private string status = string.Empty;
    private bool isBusy;

    /// <summary>Initializes a new instance of the <see cref="ReportViewModel"/> class.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="canvas">The canvas whose selected entity is reported on, and that can receive the result.</param>
    public ReportViewModel(IStoreConnector connector, EntityCanvasViewModel canvas)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(canvas);
        reports = new ReportService(connector);
        dml = new DmlService(connector);
        this.canvas = canvas;
        canvas.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EntityCanvasViewModel.SelectedNode))
            {
                OnSelectionChanged();
            }
        };
    }

    /// <summary>Gets a sentence saying which entity a report would be about, or how to pick one.</summary>
    public string Selection => canvas.SelectedNode is { } node
        ? "Selected on the canvas: " + node.Label + " (" + node.TypeName + ")"
        : "Nothing is selected. Click an entity on the Canvas tab, then press What it owns or Who owns it.";

    /// <summary>Gets a value indicating whether a report can be run: an entity is selected and none is running.</summary>
    public bool CanRun => canvas.SelectedNode is not null && !IsBusy;

    /// <summary>Gets a value indicating whether there is a report whose entities can be added to the canvas.</summary>
    public bool CanAdd => Graph is not null;

    /// <summary>Gets the canvas whose selection this report follows.</summary>
    public EntityCanvasViewModel Canvas => canvas;

    /// <summary>Gets the lines of the last report.</summary>
    public ObservableCollection<ReportRow> Rows { get; } = [];

    /// <summary>Gets the graph of the entities in the last report and the links between them.</summary>
    public GraphExplorer? Graph
    {
        get => graph;
        private set
        {
            if (SetProperty(ref graph, value))
            {
                OnPropertyChanged(nameof(CanAdd));
            }
        }
    }

    /// <summary>Gets the heading of the last report.</summary>
    public string Title
    {
        get => title;
        private set => SetProperty(ref title, value);
    }

    /// <summary>Gets the one-line status.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets a value indicating whether a report is running.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    /// <summary>Runs a report on the entity selected on the canvas.</summary>
    /// <param name="kind">Which way to follow ownership.</param>
    /// <returns><see langword="true"/> when the report ran.</returns>
    public async Task<bool> RunAsync(ReportKind kind)
    {
        if (canvas.SelectedNode is not { } node)
        {
            Status = "Select an entity on the canvas first.";
            return false;
        }

        if (IsBusy)
        {
            return false;
        }

        IsBusy = true;
        Status = "Running…";
        try
        {
            var iris = kind == ReportKind.Owns
                ? await reports.GetOwnedAsync(node.Namespace, node.Uid).ConfigureAwait(true)
                : await reports.GetOwnersAsync(node.Namespace, node.Uid).ConfigureAwait(true);
            var truncated = iris.Count > RowLimit;
            var rows = new List<ReportRow>();
            var entities = new List<NetworkResultEntity>();
            foreach (var iri in iris.Where(i => kind == ReportKind.Owns || i != node.Id).Take(RowLimit))
            {
                var (entityNamespace, uid) = Split(iri);
                try
                {
                    var entity = await dml.Entities.GetByIdAsync(entityNamespace, uid).ConfigureAwait(true);
                    var label = !string.IsNullOrEmpty(entity.EntityLabel) ? entity.EntityLabel : uid;
                    rows.Add(new ReportRow(iri, label, entity.EntityTypeName));
                    entities.Add(new NetworkResultEntity(iri, label));
                }
                catch (AriadneRecordMissingException)
                {
                    rows.Add(new ReportRow(iri, uid, string.Empty));
                }
            }

            if (entities.All(e => e.Iri != node.Id))
            {
                entities.Insert(0, new NetworkResultEntity(node.Id, node.Label));
            }

            var links = new List<NetworkResultLink>();
            foreach (var entity in entities)
            {
                var (entityNamespace, uid) = Split(entity.Iri);
                foreach (var link in await dml.Links.GetFromLinksAsync(entityNamespace, uid).ConfigureAwait(true))
                {
                    var to = link.ToNamespace + link.ToUid;
                    if (entities.Any(e => e.Iri == to))
                    {
                        links.Add(new NetworkResultLink(entity.Iri, to, link.LinkDescription));
                    }
                }
            }

            Rows.Clear();
            foreach (var row in rows)
            {
                Rows.Add(row);
            }

            last = new NetworkSearchResult(entities, links);
            Graph = new GraphExplorer([last]);
            lastKind = kind;
            Title = (kind == ReportKind.Owns ? "Owned by " : "Owners of ") + node.Label;
            var found = kind == ReportKind.Owns ? iris.Count : iris.Count - 1;
            Status = found == 0
                ? "Nothing found: " + node.Label + (kind == ReportKind.Owns ? " owns nothing." : " has no owners.")
                : string.Create(CultureInfo.InvariantCulture, $"{found} found{(truncated ? $", showing the first {RowLimit}" : string.Empty)}.");
            return true;
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or HttpRequestException or InvalidOperationException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "Error: the store did not answer in time.";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Puts the entities of the last report on the canvas, with the links between them.</summary>
    /// <returns><see langword="true"/> when there was a report to add.</returns>
    public async Task<bool> AddToCanvasAsync()
    {
        if (Graph is null || last is null)
        {
            Status = "Run a report first.";
            return false;
        }

        Status = await canvas.AddNetworksAsync([last!]).ConfigureAwait(true);
        return true;
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(Selection));
        OnPropertyChanged(nameof(CanRun));
        if (lastKind is { } kind && canvas.SelectedNode is not null)
        {
            _ = RunAsync(kind);
        }
    }

    private static (string Namespace, string Uid) Split(string iri)
    {
        var cut = iri.LastIndexOfAny(['/', '#']) + 1;
        return (iri[..cut], iri[cut..]);
    }
}
