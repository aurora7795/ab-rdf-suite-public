using AbRdfSuite.Ariadne.Assist;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.AppCore;

/// <summary>
/// The assistant of the EQL tab (#19): the person asks in English, a model drafts EQL, and the draft is shown, checked and kept apart from the editor.
/// It runs only when the person presses Run on it, and a draft that would change data needs a second, explicit confirmation. A model never runs anything by itself here.
/// </summary>
public sealed class QueryAssistant : ObservableObject
{
    private readonly DescribeService describe;
    private readonly string ns;
    private readonly EqlConsoleViewModel console;
    private readonly Func<IQueryDrafter?> drafter;
    private string question = string.Empty;
    private string draft = string.Empty;
    private string status = "Ask a question in plain words, then check the EQL that comes back before it runs.";
    private string problems = string.Empty;
    private bool changesData;
    private bool confirmedChange;
    private bool isBusy;
    private CancellationTokenSource? running;

    /// <summary>Initializes a new instance of the <see cref="QueryAssistant"/> class.</summary>
    /// <param name="connector">The store whose schema goes into the prompt.</param>
    /// <param name="defaultNamespace">The Ariadne namespace of the data.</param>
    /// <param name="console">The console that runs a confirmed draft and shows its results.</param>
    /// <param name="drafter">Gives the model to ask, read each time so a change in settings applies at once; <see langword="null"/> when none is set up.</param>
    public QueryAssistant(IStoreConnector connector, string defaultNamespace, EqlConsoleViewModel console, Func<IQueryDrafter?> drafter)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(drafter);
        describe = new DescribeService(connector);
        ns = defaultNamespace ?? string.Empty;
        this.console = console;
        this.drafter = drafter;
    }

    /// <summary>Gets or sets the question in the person's own words.</summary>
    public string Question
    {
        get => question;
        set
        {
            if (SetProperty(ref question, value))
            {
                OnPropertyChanged(nameof(CanDraft));
            }
        }
    }

    /// <summary>Gets or sets the drafted EQL; the person can edit it before running.</summary>
    public string Draft
    {
        get => draft;
        set
        {
            if (SetProperty(ref draft, value))
            {
                Inspect();
            }
        }
    }

    /// <summary>Gets the one-line status.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets what is wrong with the draft's syntax, or empty when it parses.</summary>
    public string Problems
    {
        get => problems;
        private set
        {
            if (SetProperty(ref problems, value))
            {
                OnPropertyChanged(nameof(HasProblems));
            }
        }
    }

    /// <summary>Gets a value indicating whether <see cref="Problems"/> says anything.</summary>
    public bool HasProblems => Problems.Length > 0;

    /// <summary>Gets a value indicating whether the draft would create, change or delete data or types.</summary>
    public bool ChangesData
    {
        get => changesData;
        private set
        {
            if (SetProperty(ref changesData, value))
            {
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the person has confirmed that a draft that changes data may run. It resets whenever the draft changes.</summary>
    public bool ConfirmedChange
    {
        get => confirmedChange;
        set
        {
            if (SetProperty(ref confirmedChange, value))
            {
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    /// <summary>Gets a value indicating whether a model call or a run is in flight.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanDraft));
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    /// <summary>Gets a value indicating whether a question can be sent.</summary>
    public bool CanDraft => !IsBusy && !string.IsNullOrWhiteSpace(Question);

    /// <summary>Gets a value indicating whether the draft may run now: it parses, nothing else is running, and a change has been confirmed.</summary>
    public bool CanRun => !IsBusy && Draft.Trim().Length > 0 && Problems.Length == 0 && (!ChangesData || ConfirmedChange);

    /// <summary>Asks the model for EQL and shows what comes back. Nothing is run.</summary>
    /// <returns>A task that completes when the draft is shown or the call failed.</returns>
    public async Task DraftAsync()
    {
        if (!CanDraft)
        {
            return;
        }

        if (drafter() is not { } model)
        {
            Status = "No model is set up. Choose a command or a server under Settings.";
            return;
        }

        IsBusy = true;
        Status = "Asking " + model.Name + "…";
        using var source = new CancellationTokenSource();
        running = source;
        try
        {
            var prompt = await EqlPrompt.BuildAsync(describe, ns, Question, cancellationToken: source.Token).ConfigureAwait(true);
            var reply = await model.DraftAsync(prompt, source.Token).ConfigureAwait(true);
            var eql = EqlPrompt.QueryFrom(reply);
            Draft = eql;
            Status = eql.Length == 0
                ? model.Name + " sent no EQL."
                : Problems.Length > 0
                    ? "Drafted by " + model.Name + ", but it does not parse; edit it or ask again."
                    : ChangesData
                        ? "Drafted by " + model.Name + ". It would CHANGE data: read it, tick the box, then run."
                        : "Drafted by " + model.Name + ". Read it, then run it.";
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            Status = "Cancelled.";
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "No draft: the model did not answer in time.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or AriadneGeneralException or HttpRequestException)
        {
            Status = "No draft: " + ex.Message;
        }
        finally
        {
            running = null;
            IsBusy = false;
        }
    }

    /// <summary>Runs the draft in the EQL console, so the results appear with the others. Ignored unless <see cref="CanRun"/>.</summary>
    /// <returns>A task that completes when the results are shown.</returns>
    public async Task RunAsync()
    {
        if (!CanRun)
        {
            return;
        }

        IsBusy = true;
        try
        {
            console.Script = Draft;
            await console.RunAsync().ConfigureAwait(true);
            Status = "Ran the draft. " + console.Status;
            ConfirmedChange = false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Puts the draft in the editor without running it.</summary>
    public void CopyToEditor()
    {
        if (Draft.Trim().Length > 0)
        {
            console.Script = Draft;
            Status = "Copied to the editor.";
        }
    }

    /// <summary>Cancels the model call in flight, if any.</summary>
    public void Cancel() => running?.Cancel();

    private void Inspect()
    {
        ConfirmedChange = false;
        var found = new List<string>();
        var writes = false;
        foreach (var text in EqlStatements.Split(Draft))
        {
            try
            {
                var statement = EqlParser.ParseStatement(text);
                writes |= statement is not (EqlSearch or EqlListEntityTypes or EqlListLinkTypes or EqlDescribeEntityType or EqlDescribeLinkType or EqlDescribeAttributeType);
            }
            catch (EqlSyntaxException ex)
            {
                found.Add(ex.Message);
                writes = true;
            }
        }

        Problems = string.Join("\n", found);
        ChangesData = writes;
        OnPropertyChanged(nameof(CanRun));
    }
}
