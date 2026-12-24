using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbRdfSuite.Eval;

/// <summary>The results of one run, with enough to repeat it: who wrote the queries, when, on what data, and a hash of the prompts.</summary>
/// <param name="Writer">The writer's name (the model label, or <c>reference</c>).</param>
/// <param name="Command">The command that produced the answers, when there was one.</param>
/// <param name="Date">When the run started.</param>
/// <param name="Dataset">The data the questions are about.</param>
/// <param name="PromptSha256">A hash per track of every prompt given, in question order.</param>
/// <param name="Attempts">Every attempt.</param>
public sealed record RunReport(string Writer, string? Command, DateTimeOffset Date, string Dataset, IReadOnlyDictionary<string, string> PromptSha256, IReadOnlyList<Attempt> Attempts)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Hashes prompts in order.</summary>
    /// <param name="prompts">The prompts.</param>
    /// <returns>A hex SHA-256.</returns>
    public static string Hash(IEnumerable<string> prompts) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001e', prompts)))).ToLowerInvariant();

    /// <summary>Reads a report written by <see cref="ToJson"/>.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The report.</returns>
    public static RunReport FromJson(string json) =>
        JsonSerializer.Deserialize<RunReport>(json, Json) ?? throw new JsonException("The report is empty.");

    /// <summary>Gets the report as JSON.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Gets the results as a markdown table.</summary>
    /// <returns>The markdown text.</returns>
    public string ToMarkdown()
    {
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture, $"Writer: **{Writer}**  ");
        if (Command is not null)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"Command: `{Command}`  ");
        }

        builder.AppendLine(CultureInfo.InvariantCulture, $"Date: {Date:yyyy-MM-dd HH:mm} UTC  ");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Data: {Dataset}  ");
        foreach (var (track, hash) in PromptSha256)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"Prompt hash ({track}): `{hash[..16]}`  ");
        }

        builder.AppendLine();
        var categories = Attempts.Select(a => a.Category).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        builder.AppendLine(CultureInfo.InvariantCulture, $"| Track | Questions | Ran | Correct | Accuracy | {string.Join(" | ", categories)} |");
        builder.AppendLine(CultureInfo.InvariantCulture, $"| --- | ---: | ---: | ---: | ---: | {string.Join(" | ", categories.Select(_ => "---:"))} |");
        foreach (var track in Attempts.Select(a => a.Track).Distinct().Order())
        {
            var set = Attempts.Where(a => a.Track == track).ToList();
            var cells = categories.Select(c =>
            {
                var inCategory = set.Where(a => a.Category == c).ToList();
                return inCategory.Count == 0 ? "-" : $"{inCategory.Count(a => a.Outcome == Outcome.Correct)}/{inCategory.Count}";
            });
            builder.AppendLine(CultureInfo.InvariantCulture, $"| {track} | {set.Count} | {set.Count(a => a.Outcome is Outcome.Correct or Outcome.Wrong)} | {set.Count(a => a.Outcome == Outcome.Correct)} | {(set.Count == 0 ? 0 : 100.0 * set.Count(a => a.Outcome == Outcome.Correct) / set.Count):0.0}% | {string.Join(" | ", cells)} |");
        }

        return builder.ToString();
    }
}
