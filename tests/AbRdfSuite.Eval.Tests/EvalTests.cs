using AbRdfSuite.Ariadne.Assist;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Eval;
using AbRdfSuite.Mcp;
using Xunit;

namespace AbRdfSuite.Eval.Tests;

/// <summary>The evaluation harness (#47): the questions are sound, the scorer is fair, and a run is repeatable.</summary>
public sealed class EvalTests : IAsyncLifetime, IDisposable
{
    private const string Namespace = "http://example.org/demo#";

    private readonly LocalStoreConnector _store = new(FindRepositoryFile("samples/demo.nq"));
    private McpServer _server = null!;
    private Evaluator _evaluator = null!;
    private IReadOnlyList<Question> _questions = null!;

    public async Task InitializeAsync()
    {
        _server = new McpServer(_store, new McpOptions { DefaultNamespace = Namespace, MaxRows = 1000, MaxResultCharacters = 500_000 });
        _evaluator = new Evaluator(_server, await Evaluator.NameMap(_store, Namespace + "name"));
        _questions = QuestionSet.Load();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _store.Dispose();

    private static string FindRepositoryFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(relativePath);
    }

    private Question Q(string id) => _questions.Single(q => q.Id == id);

    [Fact]
    public void The_question_set_has_at_least_fifty_distinct_questions_with_real_answers()
    {
        Assert.True(_questions.Count >= 50, $"{_questions.Count} questions");
        Assert.Equal(_questions.Count, _questions.Select(q => q.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(_questions.Count, _questions.Select(q => q.Text).Distinct(StringComparer.Ordinal).Count());
        Assert.All(_questions, q => Assert.NotEmpty(q.Expected));
        Assert.Equal(["filter", "network", "projection"], _questions.Select(q => q.Category).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Both_reference_queries_of_every_question_give_the_stored_answer()
    {
        foreach (var question in _questions)
        {
            foreach (var track in new[] { Track.Eql, Track.Sparql })
            {
                var attempt = await _evaluator.ScoreAsync(question, track, track == Track.Eql ? question.Eql : question.Sparql);
                Assert.True(attempt.Outcome == Outcome.Correct, $"{question.Id} {track}: {attempt.Outcome} {attempt.Detail}");
            }
        }
    }

    [Fact]
    public async Task A_query_that_runs_but_answers_something_else_is_wrong()
    {
        var attempt = await _evaluator.ScoreAsync(Q("q01"), Track.Eql, "SELECT name FROM Person WHERE role = 'Designer';");

        Assert.Equal(Outcome.Wrong, attempt.Outcome);
        Assert.Contains("unexpected", attempt.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Too_many_or_too_few_rows_are_wrong_whatever_the_order()
    {
        var all = await _evaluator.ScoreAsync(Q("q01"), Track.Eql, "SELECT name FROM Person;");
        var none = await _evaluator.ScoreAsync(Q("q01"), Track.Eql, "SELECT name FROM Person WHERE role = 'Nobody';");
        var reordered = await _evaluator.ScoreAsync(Q("q01"), Track.Sparql, "PREFIX d: <http://example.org/demo#> SELECT ?n WHERE { GRAPH ?g { ?x d:role \"Engineer\" . ?x d:name ?n } } ORDER BY DESC(?n)");

        Assert.Equal(Outcome.Wrong, all.Outcome);
        Assert.Equal(Outcome.Wrong, none.Outcome);
        Assert.Equal(Outcome.Correct, reordered.Outcome);
    }

    [Fact]
    public async Task Column_names_and_order_do_not_matter_and_entity_iris_count_as_names()
    {
        var swapped = await _evaluator.ScoreAsync(Q("q07"), Track.Sparql, "PREFIX d: <http://example.org/demo#> SELECT ?a ?n WHERE { GRAPH ?g { ?x a d:Person ; d:name ?n ; d:age ?a . FILTER(?a > 40) } }");
        var iris = await _evaluator.ScoreAsync(Q("q01"), Track.Sparql, "PREFIX d: <http://example.org/demo#> SELECT ?x WHERE { GRAPH ?g { ?x d:role \"Engineer\" } }");

        Assert.Equal(Outcome.Correct, swapped.Outcome);
        Assert.Equal(Outcome.Correct, iris.Outcome);
    }

    [Theory]
    [InlineData("SELECT name FROM ;")]
    [InlineData("SELECT nothing FROM Nowhere;")]
    [InlineData("DELETE ENTITY Person WHERE name = 'Ann';")]
    public async Task Queries_the_guardrails_or_the_store_refuse_are_invalid(string eql)
    {
        var attempt = await _evaluator.ScoreAsync(Q("q01"), Track.Eql, eql);

        Assert.True(attempt.Outcome is Outcome.Invalid or Outcome.Wrong, attempt.Detail);
        if (!eql.StartsWith("SELECT nothing", StringComparison.Ordinal))
        {
            Assert.Equal(Outcome.Invalid, attempt.Outcome);
        }
    }

    [Fact]
    public async Task A_sparql_update_is_invalid_and_an_empty_reply_is_no_answer()
    {
        var update = await _evaluator.ScoreAsync(Q("q01"), Track.Sparql, "DELETE WHERE { GRAPH ?g { ?s ?p ?o } }");
        var nothing = await _evaluator.ScoreAsync(Q("q01"), Track.Sparql, "  ");

        Assert.Equal(Outcome.Invalid, update.Outcome);
        Assert.Contains("read_only", update.Detail, StringComparison.Ordinal);
        Assert.Equal(Outcome.NoAnswer, nothing.Outcome);
    }

    [Theory]
    [InlineData("Here you go:\n```eql\nSELECT name FROM Person;\n```\nHope that helps", "SELECT name FROM Person;")]
    [InlineData("```\nSELECT 1\n```\n```\nSELECT 2\n```", "SELECT 1")]
    [InlineData("```sparql\r\nASK { ?s ?p ?o }\r\n```", "ASK { ?s ?p ?o }")]
    [InlineData("  SELECT name FROM Person;  ", "SELECT name FROM Person;")]
    public void The_query_is_taken_from_the_first_code_block_or_the_whole_reply(string reply, string expected) =>
        Assert.Equal(expected, Reply.Query(reply));

    [Theory]
    [InlineData("Orbit Labs|Software|2015", "Orbit Labs", true)]
    [InlineData("Software|2015", "Orbit Labs", false)]
    [InlineData("Nova Energy|Energy", "Orbit Labs", false)]
    [InlineData("Orbit Labs|Software;Nova Energy|Energy", "Orbit Labs", false)]
    [InlineData("Orbit Labs;Orbit Labs", "Orbit Labs", true)]
    [InlineData("Ann|Engineer;Bo|Engineer", "Ann;Bo", true)]
    [InlineData("Ann|Bo", "Ann;Bo", false)]
    public void Extra_values_in_a_returned_row_are_fine_but_missing_ones_and_extra_rows_are_not(string returned, string expected, bool answers)
    {
        static List<IReadOnlyList<string>> Rows(string text) => [.. text.Split(';').Select(r => (IReadOnlyList<string>)[.. r.Split('|').OrderBy(v => v, StringComparer.Ordinal)])];

        Assert.Equal(answers, Evaluator.Matches(Rows(returned), Rows(expected)));
    }

    [Fact]
    public async Task The_assistant_prompt_is_the_default_and_is_what_the_client_sends()
    {
        var prompts = new Prompts(_server, _store, Namespace);

        var eql = await prompts.BuildAsync(Track.Eql, "Who is oldest?");

        Assert.Equal(await EqlPrompt.BuildAsync(new DescribeService(_store), Namespace, "Who is oldest?"), eql);
        Assert.DoesNotContain("run_eql", eql, StringComparison.Ordinal);
        Assert.Equal(eql, await prompts.BuildAsync(Track.Eql, "Who is oldest?"));
    }

    [Fact]
    public async Task Prompts_carry_the_schema_the_question_and_the_answer_format_and_are_repeatable()
    {
        var prompts = new Prompts(_server, _store, Namespace, EqlPromptStyle.Mcp);
        var eql = await prompts.BuildAsync(Track.Eql, "Who is oldest?");
        var sparql = await prompts.BuildAsync(Track.Sparql, "Who is oldest?");

        Assert.Contains("- Person(age integer, name string, role string)", eql, StringComparison.Ordinal);
        Assert.Contains("query-list", eql, StringComparison.Ordinal);
        Assert.Contains("Who is oldest?", eql, StringComparison.Ordinal);
        Assert.Contains("one fenced code block", eql, StringComparison.Ordinal);
        Assert.Contains("- Person(age integer, name string, role string)", sparql, StringComparison.Ordinal);
        Assert.Contains("named graph <http://example.org/>", sparql, StringComparison.Ordinal);
        Assert.Contains("Who is oldest?", sparql, StringComparison.Ordinal);
        Assert.Equal(RunReport.Hash([eql, sparql]), RunReport.Hash([await prompts.BuildAsync(Track.Eql, "Who is oldest?"), await prompts.BuildAsync(Track.Sparql, "Who is oldest?")]));
        Assert.NotEqual(RunReport.Hash([eql]), RunReport.Hash([eql + " "]));
    }

    [Fact]
    public async Task A_run_report_says_who_when_what_and_how_well()
    {
        var attempts = new List<Attempt>
        {
            await _evaluator.ScoreAsync(Q("q01"), Track.Eql, Q("q01").Eql),
            await _evaluator.ScoreAsync(Q("q01"), Track.Sparql, "SELECT nonsense"),
        };
        var report = new RunReport("some-model", "ollama run some-model", new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.Zero), "samples/demo.nq", new Dictionary<string, string> { ["Eql"] = new string('a', 64) }, attempts);

        var markdown = report.ToMarkdown();
        Assert.Contains("Writer: **some-model**", markdown, StringComparison.Ordinal);
        Assert.Contains("ollama run some-model", markdown, StringComparison.Ordinal);
        Assert.Contains("2026-12-24 10:00 UTC", markdown, StringComparison.Ordinal);
        Assert.Contains("| Eql | 1 | 1 | 1 | 100.0% |", markdown, StringComparison.Ordinal);
        Assert.Contains("| Sparql | 1 | 0 | 0 | 0.0% |", markdown, StringComparison.Ordinal);
        Assert.Contains("\"writer\": \"some-model\"", report.ToJson(), StringComparison.Ordinal);
        Assert.Contains("\"outcome\": \"Invalid\"", report.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_reference_writer_returns_the_reference_queries()
    {
        var writer = new ReferenceWriter();

        Assert.Equal(Q("q01").Eql, await writer.WriteAsync(Q("q01"), Track.Eql, "ignored"));
        Assert.Equal(Q("q01").Sparql, await writer.WriteAsync(Q("q01"), Track.Sparql, "ignored"));
    }

    [Fact]
    public async Task The_command_writer_runs_a_command_and_reports_a_failure()
    {
        var ok = new CommandWriter("dotnet --version", "dotnet");
        var failing = new CommandWriter("exit 3", "failing");

        Assert.Matches(@"^\d+\.\d+", (await ok.WriteAsync(Q("q01"), Track.Eql, "prompt")).Trim());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => failing.WriteAsync(Q("q01"), Track.Eql, "prompt"));
        Assert.Contains("exited with 3", error.Message, StringComparison.Ordinal);
    }
}
