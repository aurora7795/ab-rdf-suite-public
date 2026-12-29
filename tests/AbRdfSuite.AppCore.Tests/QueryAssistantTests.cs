using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Assist;
using AbRdfSuite.Ariadne.Connectors;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

/// <summary>The EQL assistant (#19): a draft is shown and checked, and only runs when the person confirms.</summary>
public sealed class QueryAssistantTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "abrdf-assist-" + Guid.NewGuid().ToString("N"));
    private readonly LocalStoreConnector _store;
    private readonly EqlConsoleViewModel _console;
    private readonly Fake _model = new();
    private readonly QueryAssistant _assistant;

    public QueryAssistantTests()
    {
        // A copy, because a confirmed change really runs and must never touch the sample file.
        Directory.CreateDirectory(_folder);
        var copy = Path.Combine(_folder, "demo.nq");
        File.Copy(ChangeSetDiffTests.DemoPath(), copy);
        _store = new LocalStoreConnector(copy);
        _console = new EqlConsoleViewModel(new EqlConsole(_store, ChangeSetDiffTests.Ns));
        _assistant = new QueryAssistant(_store, ChangeSetDiffTests.Ns, _console, () => _model.Available ? _model : null);
    }

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private sealed class Fake : IQueryDrafter
    {
        public bool Available { get; set; } = true;

        public string Reply { get; set; } = string.Empty;

        public string? Prompt { get; private set; }

        public Exception? Fail { get; set; }

        public string Name => "fake";

        public Task<string> DraftAsync(string prompt, CancellationToken cancellationToken = default)
        {
            Prompt = prompt;
            return Fail is null ? Task.FromResult(Reply) : Task.FromException<string>(Fail);
        }
    }

    [Fact]
    public async Task A_question_gives_a_draft_that_is_shown_but_not_run()
    {
        _model.Reply = "```eql\nSELECT * FROM Person WHERE age > 40;\n```";
        _assistant.Question = "Who is older than 40?";

        await _assistant.DraftAsync();

        Assert.Equal("SELECT * FROM Person WHERE age > 40;", _assistant.Draft);
        Assert.Contains("Who is older than 40?", _model.Prompt, StringComparison.Ordinal);
        Assert.Contains("- Person(", _model.Prompt, StringComparison.Ordinal);
        Assert.Empty(_console.Outcomes);
        Assert.False(_assistant.ChangesData);
        Assert.True(_assistant.CanRun);
        Assert.StartsWith("Drafted by fake", _assistant.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Running_a_confirmed_read_shows_its_results_in_the_console()
    {
        _model.Reply = "SELECT * FROM Person;";
        _assistant.Question = "Everyone";
        await _assistant.DraftAsync();

        await _assistant.RunAsync();

        var table = Assert.Single(_console.Outcomes);
        Assert.Equal(EqlOutcomeKind.Table, table.Kind);
        Assert.NotEmpty(table.Rows);
        Assert.Equal("SELECT * FROM Person;", _console.Script);
    }

    [Fact]
    public async Task A_draft_that_changes_data_waits_for_a_second_confirmation_and_the_confirmation_does_not_survive_an_edit()
    {
        _model.Reply = "DELETE ENTITY Person WHERE name = 'Alan Reed';";
        _assistant.Question = "Remove Alan";
        await _assistant.DraftAsync();

        Assert.True(_assistant.ChangesData);
        Assert.False(_assistant.CanRun);
        await _assistant.RunAsync();
        Assert.Empty(_console.Outcomes);
        Assert.Contains("CHANGE", _assistant.Status, StringComparison.Ordinal);

        _assistant.ConfirmedChange = true;
        Assert.True(_assistant.CanRun);
        _assistant.Draft = "DELETE ENTITY Person WHERE name = 'Mary Shaw';";
        Assert.False(_assistant.ConfirmedChange);
        Assert.False(_assistant.CanRun);

        _assistant.ConfirmedChange = true;
        await _assistant.RunAsync();
        Assert.Equal(EqlOutcomeKind.Message, Assert.Single(_console.Outcomes).Kind);
        Assert.False(_assistant.ConfirmedChange);
    }

    [Fact]
    public async Task A_draft_that_does_not_parse_cannot_run_and_says_where()
    {
        _model.Reply = "SELECT FROM WHERE Person;";
        _assistant.Question = "Everyone";

        await _assistant.DraftAsync();

        Assert.True(_assistant.HasProblems);
        Assert.False(_assistant.CanRun);
        Assert.Contains("does not parse", _assistant.Status, StringComparison.Ordinal);
        await _assistant.RunAsync();
        Assert.Empty(_console.Outcomes);
    }

    [Fact]
    public async Task Editing_a_bad_draft_into_a_good_one_makes_it_runnable()
    {
        _model.Reply = "SELECT FROM WHERE Person;";
        _assistant.Question = "Everyone";
        await _assistant.DraftAsync();

        _assistant.Draft = "SELECT * FROM Person;";

        Assert.False(_assistant.HasProblems);
        Assert.True(_assistant.CanRun);
    }

    [Fact]
    public async Task No_model_and_a_failing_model_are_reported_without_a_draft()
    {
        _assistant.Question = "Everyone";
        _model.Available = false;
        await _assistant.DraftAsync();
        Assert.Contains("No model is set up", _assistant.Status, StringComparison.Ordinal);

        _model.Available = true;
        _model.Fail = new InvalidOperationException("The model server could not be reached.");
        await _assistant.DraftAsync();
        Assert.Equal("No draft: The model server could not be reached.", _assistant.Status);
        Assert.Equal(string.Empty, _assistant.Draft);
        Assert.False(_assistant.IsBusy);
    }

    [Fact]
    public async Task A_blank_question_is_not_sent()
    {
        _assistant.Question = "   ";

        Assert.False(_assistant.CanDraft);
        await _assistant.DraftAsync();
        Assert.Null(_model.Prompt);
    }

    [Fact]
    public void The_model_comes_from_the_settings()
    {
        Assert.Null(AssistantFactory.Create(AppSettings.Default));
        Assert.IsType<CommandQueryDrafter>(AssistantFactory.Create(AppSettings.Default with { AssistantCommand = "ollama run llama3" }));
        var served = AssistantFactory.Create(AppSettings.Default with { AssistantEndpoint = "http://localhost:11434/v1", AssistantModel = "llama3", AssistantCommand = "x" });
        Assert.IsType<ChatCompletionsQueryDrafter>(served);
        Assert.Null(AssistantFactory.Create(AppSettings.Default with { AssistantEndpoint = "file:///etc/passwd", AssistantModel = "m" }));
    }
}
