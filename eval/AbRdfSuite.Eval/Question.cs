using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbRdfSuite.Eval;

/// <summary>Which language a model is asked to write.</summary>
public enum Track
{
    /// <summary>Entity Query Language, with the MCP schema, grammar and examples as context.</summary>
    Eql,

    /// <summary>Raw SPARQL 1.1, with the schema and a description of how the data is stored.</summary>
    Sparql,
}

/// <summary>One question about the demo dataset with a reference answer in both languages.</summary>
/// <param name="Id">A stable identifier, such as <c>q01</c>.</param>
/// <param name="Category">What the question tests: <c>filter</c>, <c>projection</c> or <c>network</c>.</param>
/// <param name="Text">The question in plain words.</param>
/// <param name="Eql">The reference EQL.</param>
/// <param name="Sparql">The reference SPARQL.</param>
/// <param name="Expected">The reference answer: a set of rows, each row the sorted values of one result.</param>
public sealed record Question(string Id, string Category, string Text, string Eql, string Sparql, IReadOnlyList<IReadOnlyList<string>> Expected);

/// <summary>The question set shipped with the harness (<c>eval/questions.json</c>).</summary>
public static class QuestionSet
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Loads the embedded questions.</summary>
    /// <returns>The questions, in file order.</returns>
    public static IReadOnlyList<Question> Load()
    {
        using var stream = typeof(QuestionSet).Assembly.GetManifestResourceStream("questions.json") ?? throw new InvalidOperationException("questions.json is not embedded.");
        return JsonSerializer.Deserialize<List<Question>>(stream, Json) ?? [];
    }

    /// <summary>Writes questions as JSON in the file's layout.</summary>
    /// <param name="questions">The questions.</param>
    /// <returns>The JSON text.</returns>
    public static string ToJson(IEnumerable<Question> questions) => JsonSerializer.Serialize(questions, Json);

    /// <summary>Reads questions from JSON text.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The questions.</returns>
    public static IReadOnlyList<Question> Parse(string json) => JsonSerializer.Deserialize<List<Question>>(json, Json) ?? [];
}
