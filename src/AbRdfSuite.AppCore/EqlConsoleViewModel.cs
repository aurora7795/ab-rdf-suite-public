using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace AbRdfSuite.AppCore;

/// <summary>State of the EQL tab: the script, the results of the last run, the generated SPARQL and the problems.</summary>
public sealed class EqlConsoleViewModel : ObservableObject
{
    private readonly EqlConsole console;
    private string script = "LIST ALL_ENTITY_TYPES;";
    private string status = "Ready.";
    private string generatedSparql = string.Empty;
    private bool isRunning;
    private EqlOutcome? selected;
    private GraphExplorer? graph;
    private CancellationTokenSource? running;

    /// <summary>Initializes a new instance of the <see cref="EqlConsoleViewModel"/> class.</summary>
    /// <param name="console">Runs the scripts.</param>
    public EqlConsoleViewModel(EqlConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);
        this.console = console;
    }

    /// <summary>Gets or sets the assistant that drafts EQL from a question, or <see langword="null"/> when the tab has none.</summary>
    public QueryAssistant? Assistant { get; set; }

    /// <summary>Gets the outcomes of the last run, one per statement.</summary>
    public ObservableCollection<EqlOutcome> Outcomes { get; } = [];

    /// <summary>Gets the problems of the last run or check.</summary>
    public ObservableCollection<EqlDiagnostic> Problems { get; } = [];

    /// <summary>Gets or sets the script text.</summary>
    public string Script
    {
        get => script;
        set => SetProperty(ref script, value);
    }

    /// <summary>Gets the one-line status.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets the SPARQL sent to the store for the selected statement, or for the whole run when none is selected.</summary>
    public string GeneratedSparql
    {
        get => generatedSparql;
        private set => SetProperty(ref generatedSparql, value);
    }

    /// <summary>Gets a value indicating whether a run is in flight.</summary>
    public bool IsRunning
    {
        get => isRunning;
        private set => SetProperty(ref isRunning, value);
    }

    /// <summary>Gets or sets the statement whose result and SPARQL are shown.</summary>
    public EqlOutcome? Selected
    {
        get => selected;
        set
        {
            if (SetProperty(ref selected, value))
            {
                GeneratedSparql = Format(value is null ? Outcomes : [value]);
                Graph = value?.Networks is { Count: > 0 } networks ? new GraphExplorer(networks) : null;
            }
        }
    }

    /// <summary>Gets the graph of the selected statement when it was a network search, otherwise <see langword="null"/>.</summary>
    public GraphExplorer? Graph
    {
        get => graph;
        private set => SetProperty(ref graph, value);
    }

    /// <summary>Checks the script's syntax and fills <see cref="Problems"/>, without touching the store.</summary>
    public void Check()
    {
        Problems.Clear();
        foreach (var problem in console.Check(Script))
        {
            Problems.Add(problem);
        }

        Status = Problems.Count == 0 ? "No syntax problems." : Problems.Count + " problem(s).";
    }

    /// <summary>Runs the script. Ignored while a run is in flight.</summary>
    /// <returns>A task that completes when the results are shown.</returns>
    public async Task RunAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        Status = "Running…";
        Outcomes.Clear();
        Problems.Clear();
        selected = null;
        Graph = null;
        OnPropertyChanged(nameof(Selected));
        using var source = new CancellationTokenSource();
        running = source;
        try
        {
            foreach (var outcome in await console.RunAsync(Script, source.Token).ConfigureAwait(true))
            {
                Outcomes.Add(outcome);
                if (outcome.Diagnostic is { } problem)
                {
                    Problems.Add(problem);
                }
            }

            GeneratedSparql = Format(Outcomes);
            Selected = Outcomes.LastOrDefault();
            Status = Problems.Count > 0
                ? "Stopped at an error: " + Problems[0].Message
                : string.Create(CultureInfo.InvariantCulture, $"{Outcomes.Count} statement(s) run.");
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            Status = "Cancelled.";
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "Stopped: the store did not answer in time.";
        }
        finally
        {
            running = null;
            IsRunning = false;
        }
    }

    /// <summary>Cancels the run in flight, if any.</summary>
    public void Cancel() => running?.Cancel();

    private static string Format(IEnumerable<EqlOutcome> outcomes)
    {
        var text = new StringBuilder();
        foreach (var outcome in outcomes)
        {
            text.Append("# ").AppendLine(outcome.Statement);
            if (outcome.Sparql.Count == 0)
            {
                text.AppendLine("# (no SPARQL was sent)");
            }

            foreach (var sparql in outcome.Sparql)
            {
                text.AppendLine(sparql.Trim()).AppendLine();
            }
        }

        return text.ToString().TrimEnd();
    }
}
