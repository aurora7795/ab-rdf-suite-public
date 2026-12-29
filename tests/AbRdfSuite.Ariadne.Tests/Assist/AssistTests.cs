using System.Net;
using System.Text;
using AbRdfSuite.Ariadne.Assist;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Describe;
using Xunit;

namespace AbRdfSuite.Ariadne.Tests.Assist;

/// <summary>The shared prompt and the model adapters of the assistant (#19).</summary>
public sealed class AssistTests
{
    private static string Demo()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "samples", "demo.nq");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("samples/demo.nq");
    }

    [Fact]
    public async Task The_prompt_holds_the_schema_the_grammar_the_examples_and_the_question()
    {
        using var store = new LocalStoreConnector(Demo());

        var prompt = await EqlPrompt.BuildAsync(new DescribeService(store), "http://example.org/demo#", "Who is older than 40?");

        Assert.Contains("- Person(", prompt, StringComparison.Ordinal);
        Assert.Contains("worksFor:", prompt, StringComparison.Ordinal);
        Assert.Contains(EqlPrompt.Grammar, prompt, StringComparison.Ordinal);
        Assert.Contains("SELECT", prompt, StringComparison.Ordinal);
        Assert.EndsWith("Question\nWho is older than 40?", prompt.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("single fenced code block", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("```eql\nSELECT * FROM Person;\n```", "SELECT * FROM Person;")]
    [InlineData("Here you go:\n```\nLIST ALL_ENTITY_TYPES;\n```\nHope it helps. ```", "LIST ALL_ENTITY_TYPES;")]
    [InlineData("  SELECT * FROM Car;  ", "SELECT * FROM Car;")]
    [InlineData("```eql\nSELECT * FROM Car;", "```eql\nSELECT * FROM Car;")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void The_query_is_the_first_fenced_block_or_the_whole_reply(string? reply, string expected) =>
        Assert.Equal(expected, EqlPrompt.QueryFrom(reply));

    [Fact]
    public async Task A_command_gets_the_prompt_on_standard_input_and_answers_on_standard_output()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var drafter = new CommandQueryDrafter("tr a-z A-Z");

        Assert.Equal("SELECT * FROM PERSON;", await drafter.DraftAsync("select * from person;"));
    }

    [Fact]
    public async Task A_failing_command_says_why()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var drafter = new CommandQueryDrafter("echo no such model >&2; exit 3");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => drafter.DraftAsync("x"));
        Assert.Contains("code 3", error.Message, StringComparison.Ordinal);
        Assert.Contains("no such model", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_does_not_answer_in_time_is_stopped()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var drafter = new CommandQueryDrafter("sleep 20", TimeSpan.FromMilliseconds(300));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => drafter.DraftAsync("x"));
        Assert.Contains("did not answer", error.Message, StringComparison.Ordinal);
    }

    private sealed class Canned(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        public string? SeenBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen = request;
            SeenBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task A_chat_completions_server_is_asked_for_the_model_and_its_reply_is_returned()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"choices":[{"message":{"role":"assistant","content":"```eql\nSELECT * FROM Person;\n```"}}]}""");
        using var http = new HttpClient(handler);
        var drafter = new ChatCompletionsQueryDrafter(http, new Uri("http://localhost:11434/v1/"), "llama3", "secret");

        var reply = await drafter.DraftAsync("the prompt");

        Assert.Equal("SELECT * FROM Person;", EqlPrompt.QueryFrom(reply));
        Assert.Equal("http://localhost:11434/v1/chat/completions", handler.Seen!.RequestUri!.AbsoluteUri);
        Assert.Equal("Bearer secret", handler.Seen.Headers.Authorization!.ToString());
        Assert.Contains("\"model\":\"llama3\"", handler.SeenBody, StringComparison.Ordinal);
        Assert.Contains("the prompt", handler.SeenBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_needs_no_key_is_sent_none()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"choices":[{"message":{"content":"x"}}]}""");
        using var http = new HttpClient(handler);

        await new ChatCompletionsQueryDrafter(http, new Uri("http://localhost:1234/v1"), "m").DraftAsync("p");

        Assert.Null(handler.Seen!.Headers.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"error\":\"bad key\"}", "401")]
    [InlineData(HttpStatusCode.OK, "{\"choices\":[]}", "no message")]
    [InlineData(HttpStatusCode.OK, "not json", "not understood")]
    public async Task A_server_error_is_a_readable_message(HttpStatusCode status, string body, string expected)
    {
        using var http = new HttpClient(new Canned(status, body));
        var drafter = new ChatCompletionsQueryDrafter(http, new Uri("http://localhost:1/v1"), "m");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => drafter.DraftAsync("p"));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }
}
