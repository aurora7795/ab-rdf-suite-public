using System.Text.Json.Nodes;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Mcp;

namespace AbRdfSuite.Eval;

/// <summary>How one attempt went.</summary>
public enum Outcome
{
    /// <summary>The query ran and returned the reference answer.</summary>
    Correct,

    /// <summary>The query ran and returned something else.</summary>
    Wrong,

    /// <summary>The query was refused by the guardrails or the store (syntax error, unknown name, not read-only).</summary>
    Invalid,

    /// <summary>The model gave no query at all.</summary>
    NoAnswer,
}

/// <summary>The result for one question and track.</summary>
/// <param name="QuestionId">The question.</param>
/// <param name="Category">Its category.</param>
/// <param name="Track">The language asked for.</param>
/// <param name="Outcome">How it went.</param>
/// <param name="Candidate">The query the model wrote, after cleaning.</param>
/// <param name="Detail">Why it was invalid or wrong, in a few words.</param>
public sealed record Attempt(string QuestionId, string Category, Track Track, Outcome Outcome, string Candidate, string Detail);

/// <summary>
/// Runs a candidate query through the MCP tools, exactly as a model connected to the server would, and scores the answer
/// by execution: the set of result rows must equal the reference set. Column names and order, row order and duplicates do not count;
/// UID columns are ignored, and entity IRIs count as the entity's name.
/// </summary>
public sealed class Evaluator
{
    private readonly McpServer _server;
    private readonly IReadOnlyDictionary<string, string> _names;
    private int _id;

    /// <summary>Initializes a new instance of the <see cref="Evaluator"/> class.</summary>
    /// <param name="server">The MCP server over the demo data.</param>
    /// <param name="names">Entity IRI to name, from <see cref="NameMap"/>.</param>
    public Evaluator(McpServer server, IReadOnlyDictionary<string, string> names)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(names);
        _server = server;
        _names = names;
    }

    /// <summary>Builds the IRI-to-name map of a store.</summary>
    /// <param name="store">The demo store.</param>
    /// <param name="nameIri">The IRI of the name attribute.</param>
    /// <returns>Entity IRI to name.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> NameMap(IStoreConnector store, string nameIri)
    {
        ArgumentNullException.ThrowIfNull(store);
        var result = await store.QueryAsync($"SELECT ?s ?n WHERE {{ GRAPH ?g {{ ?s <{nameIri}> ?n }} }}").ConfigureAwait(false);
        return result.Rows.Where(r => r["s"] is not null && r["n"] is not null).ToDictionary(r => r["s"]!, r => r["n"]!, StringComparer.Ordinal);
    }

    /// <summary>Gets the reference answer as the set of row keys the scorer compares.</summary>
    /// <param name="expected">The question's expected rows.</param>
    /// <returns>The keys.</returns>
    public static HashSet<string> Keys(IEnumerable<IReadOnlyList<string>> expected) =>
        [.. expected.Select(row => Key(row))];

    /// <summary>Runs a query and returns the answer rows, or the reason it could not run.</summary>
    /// <param name="track">The language.</param>
    /// <param name="query">The query text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer rows (each row the sorted values), or an error message.</returns>
    public async Task<(IReadOnlyList<IReadOnlyList<string>>? Rows, string? Error)> RunAsync(Track track, string query, CancellationToken cancellationToken = default)
    {
        var tool = track == Track.Eql ? "run_eql" : "run_sparql";
        var argument = track == Track.Eql ? "eql" : "query";
        var request = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = ++_id,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = new JsonObject { [argument] = query } },
        };
        var result = (await _server.HandleAsync(request, cancellationToken).ConfigureAwait(false))!["result"]!.AsObject();
        var body = JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!.AsObject();
        if (result["isError"]!.GetValue<bool>())
        {
            var error = body["error"]!;
            return (null, $"{error["code"]}: {error["message"]}");
        }

        return (track == Track.Eql ? EqlRows(body) : SparqlRows(body), null);
    }

    /// <summary>Scores one candidate against a question.</summary>
    /// <param name="question">The question.</param>
    /// <param name="track">The language.</param>
    /// <param name="candidate">The query the model wrote.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The attempt.</returns>
    public async Task<Attempt> ScoreAsync(Question question, Track track, string candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return new Attempt(question.Id, question.Category, track, Outcome.NoAnswer, string.Empty, "The model gave no query.");
        }

        var (rows, error) = await RunAsync(track, candidate, cancellationToken).ConfigureAwait(false);
        if (rows is null)
        {
            return new Attempt(question.Id, question.Category, track, Outcome.Invalid, candidate, error!);
        }

        var got = new HashSet<string>(rows.Select(r => Key(r)));
        var want = Keys(question.Expected);
        return got.SetEquals(want)
            ? new Attempt(question.Id, question.Category, track, Outcome.Correct, candidate, string.Empty)
            : new Attempt(question.Id, question.Category, track, Outcome.Wrong, candidate, $"{got.Count} row(s) returned, {want.Count} expected; {got.Except(want).Count()} unexpected, {want.Except(got).Count()} missing.");
    }

    private static string Key(IEnumerable<string> values) => string.Join('\u001f', values.OrderBy(v => v, StringComparer.Ordinal));

    private List<IReadOnlyList<string>> EqlRows(JsonObject body)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var result in body["results"]!.AsArray())
        {
            switch (result!["kind"]?.GetValue<string>())
            {
                case "table":
                    foreach (var row in result["rows"]!.AsArray())
                    {
                        rows.Add([.. row!.AsObject().Where(c => !IsUid(c.Key)).Select(c => c.Value?.GetValue<string>() ?? string.Empty).OrderBy(v => v, StringComparer.Ordinal)]);
                    }

                    break;
                case "network":
                    foreach (var entry in result["results"]!.AsArray())
                    {
                        rows.Add([.. entry!["children"]!.AsArray()
                            .Where(c => c!["element"]!.GetValue<string>() == "SearchEntity")
                            .Select(c => Name(c!["UID"]!.GetValue<string>()))
                            .OrderBy(v => v, StringComparer.Ordinal)]);
                    }

                    break;
                default:
                    // LIST and DESCRIBE statements are not part of the question set; their rows are not comparable.
                    break;
            }
        }

        return rows;
    }

    private List<IReadOnlyList<string>> SparqlRows(JsonObject body)
    {
        if (body["ask"] is JsonValue ask)
        {
            return [[ask.GetValue<bool>() ? "true" : "false"]];
        }

        return [.. body["rows"]!.AsArray().Select(row => (IReadOnlyList<string>)[.. row!.AsObject().Select(c => Name(c.Value?.GetValue<string>() ?? string.Empty)).OrderBy(v => v, StringComparer.Ordinal)])];
    }

    private static bool IsUid(string column) => column == "UID" || column.EndsWith("__UID", StringComparison.Ordinal);

    private string Name(string value) => _names.TryGetValue(value, out var name) ? name : value;
}
