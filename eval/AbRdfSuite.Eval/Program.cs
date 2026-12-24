using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Eval;
using AbRdfSuite.Mcp;

const string Namespace = "http://example.org/demo#";
var arguments = ParseArguments(args);
if (arguments.ContainsKey("help"))
{
    Console.Error.WriteLine("""
        abrdf-eval: how well does a model write EQL and raw SPARQL for questions about the demo dataset?

          --writer reference|command   reference returns the reference queries (checks the harness); command asks a model (default: reference)
          --command <shell command>    reads the prompt on standard input, prints a reply; for example: ollama run <model>
          --model <label>              name recorded in the report (default: the writer)
          --track eql|sparql|both      which language to test (default: both)
          --eql-prompt assistant|mcp   the prompt that asks for EQL: the client's assistant prompt, or the MCP server's write_eql prompt (default: assistant)
          --limit <n>                  only the first n questions
          --data <file>                the demo data (default: samples/demo.nq found above the current folder)
          --out <folder>               write the report (.md and .json) and the prompts (.prompts.txt) there
          --rescore <report.json>      score the queries of an earlier report again with the current rules (no model is asked); needs --out
          --write-expected             print questions.json with the expected answers filled in from the reference EQL, and exit
        """);
    return 0;
}

var dataFile = arguments.GetValueOrDefault("data") ?? FindUp("samples/demo.nq") ?? throw new FileNotFoundException("Could not find samples/demo.nq; pass --data.");
using var store = new LocalStoreConnector(dataFile);
var server = new McpServer(store, new McpOptions { DefaultNamespace = Namespace, MaxRows = 1000, MaxResultCharacters = 500_000 });
var names = await Evaluator.NameMap(store, Namespace + "name");
var evaluator = new Evaluator(server, names);
var questions = QuestionSet.Load();
if (arguments.TryGetValue("limit", out var limitText) && int.TryParse(limitText, out var limit))
{
    questions = [.. questions.Take(limit)];
}

if (arguments.ContainsKey("write-expected"))
{
    var filled = new List<Question>();
    foreach (var question in questions)
    {
        var (rows, error) = await evaluator.RunAsync(Track.Eql, question.Eql);
        filled.Add(question with { Expected = [.. (rows ?? throw new InvalidOperationException($"{question.Id}: {error}")).OrderBy(r => string.Join('\u001f', r), StringComparer.Ordinal)] });
    }

    Console.Out.Write(QuestionSet.ToJson(filled));
    return 0;
}

if (arguments.TryGetValue("rescore", out var earlier))
{
    var old = RunReport.FromJson(await File.ReadAllTextAsync(earlier));
    var byId = questions.ToDictionary(q => q.Id, StringComparer.Ordinal);
    var again = new List<Attempt>();
    foreach (var attempt in old.Attempts)
    {
        again.Add(byId.TryGetValue(attempt.QuestionId, out var question) ? await evaluator.ScoreAsync(question, attempt.Track, attempt.Candidate) : attempt);
    }

    var rescored = old with { Attempts = again };
    Console.Out.WriteLine(rescored.ToMarkdown());
    if (arguments.TryGetValue("out", out var into) && into.Length > 0)
    {
        Directory.CreateDirectory(into);
        var name = $"{old.Date:yyyyMMdd-HHmm}-{string.Concat(old.Writer.Where(char.IsLetterOrDigit))}";
        await File.WriteAllTextAsync(Path.Combine(into, name + ".md"), rescored.ToMarkdown());
        await File.WriteAllTextAsync(Path.Combine(into, name + ".json"), rescored.ToJson());
    }

    return 0;
}

IQueryWriter writer = arguments.GetValueOrDefault("writer", "reference") switch
{
    "reference" => new ReferenceWriter(),
    "command" => new CommandWriter(arguments.GetValueOrDefault("command") ?? throw new ArgumentException("--writer command needs --command."), arguments.GetValueOrDefault("model") ?? "command"),
    var other => throw new ArgumentException($"Unknown writer '{other}'."),
};
if (arguments.TryGetValue("model", out var label) && writer is ReferenceWriter)
{
    Console.Error.WriteLine($"Note: --model '{label}' is ignored by the reference writer.");
}

var tracks = arguments.GetValueOrDefault("track", "both") switch
{
    "eql" => new[] { Track.Eql },
    "sparql" => new[] { Track.Sparql },
    "both" => new[] { Track.Eql, Track.Sparql },
    var other => throw new ArgumentException($"Unknown track '{other}'."),
};

var started = DateTimeOffset.UtcNow;
var prompts = new Prompts(server, store, Namespace, arguments.GetValueOrDefault("eql-prompt", "assistant") switch
{
    "assistant" => EqlPromptStyle.Assistant,
    "mcp" => EqlPromptStyle.Mcp,
    var other => throw new ArgumentException($"Unknown --eql-prompt '{other}'."),
});
var attempts = new List<Attempt>();
var promptLog = new List<string>();
var promptHashes = new Dictionary<string, string>();
foreach (var track in tracks)
{
    var texts = new List<string>();
    foreach (var question in questions)
    {
        var prompt = await prompts.BuildAsync(track, question.Text);
        texts.Add(prompt);
        string candidate;
        try
        {
            candidate = Reply.Query(await writer.WriteAsync(question, track, prompt));
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException)
        {
            Console.Error.WriteLine($"{track} {question.Id}: the writer failed: {e.Message}");
            candidate = string.Empty;
        }

        var attempt = await evaluator.ScoreAsync(question, track, candidate);
        attempts.Add(attempt);
        Console.Error.WriteLine($"{track,-6} {question.Id}  {attempt.Outcome}");
    }

    promptHashes[track.ToString()] = RunReport.Hash(texts);
    // The prompts of a track differ only in the question at the end, so the first is written in full and the others by their question.
    promptLog.AddRange(texts.Select((t, i) => i == 0
        ? $"=== {track}: prompt for {questions[i].Id}, in full ===\n\n{t}\n"
        : $"=== {track}: {questions[i].Id}: the same prompt with this question ===\n\n{questions[i].Text}\n"));
}

var report = new RunReport(writer.Name, arguments.GetValueOrDefault("command"), started, "samples/demo.nq", promptHashes, attempts);
Console.Out.WriteLine(report.ToMarkdown());
if (arguments.TryGetValue("out", out var folder) && folder.Length > 0)
{
    Directory.CreateDirectory(folder);
    var stem = $"{started:yyyyMMdd-HHmm}-{string.Concat(writer.Name.Where(char.IsLetterOrDigit))}";
    await File.WriteAllTextAsync(Path.Combine(folder, stem + ".md"), report.ToMarkdown());
    await File.WriteAllTextAsync(Path.Combine(folder, stem + ".json"), report.ToJson());
    await File.WriteAllTextAsync(Path.Combine(folder, stem + ".prompts.txt"), string.Join("\n", promptLog));
    Console.Error.WriteLine($"Wrote {Path.Combine(folder, stem)}.md, .json and .prompts.txt");
}

return 0;

static Dictionary<string, string> ParseArguments(string[] args)
{
    var parsed = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i].StartsWith("--", StringComparison.Ordinal))
        {
            parsed[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : string.Empty;
        }
    }

    return parsed;
}

static string? FindUp(string relativePath)
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
    {
        var candidate = Path.Combine(directory.FullName, relativePath);
        if (File.Exists(candidate))
        {
            return candidate;
        }
    }

    return null;
}
