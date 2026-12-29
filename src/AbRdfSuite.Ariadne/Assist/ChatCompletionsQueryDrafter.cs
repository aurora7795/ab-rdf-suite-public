using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AbRdfSuite.Ariadne.Assist;

/// <summary>
/// Talks to any server that offers the widely implemented <c>/chat/completions</c> shape (Ollama, LM Studio, llama.cpp and vLLM at <c>http://localhost:…/v1</c>,
/// and hosted services). The base address and the model are the person's choice; the key, if there is one, is passed in and is only ever sent as a bearer token.
/// </summary>
public sealed class ChatCompletionsQueryDrafter : IQueryDrafter
{
    private readonly HttpClient _http;
    private readonly Uri _endpoint;
    private readonly string _model;
    private readonly string? _key;

    /// <summary>Initializes a new instance of the <see cref="ChatCompletionsQueryDrafter"/> class.</summary>
    /// <param name="http">The client to send with; the caller owns it.</param>
    /// <param name="baseAddress">The base address, for example <c>http://localhost:11434/v1</c>; <c>/chat/completions</c> is added.</param>
    /// <param name="model">The model name the server knows.</param>
    /// <param name="key">An API key, or <see langword="null"/> for a server that needs none.</param>
    public ChatCompletionsQueryDrafter(HttpClient http, Uri baseAddress, string model, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        _http = http;
        _endpoint = new Uri(baseAddress.AbsoluteUri.TrimEnd('/') + "/chat/completions");
        _model = model;
        _key = string.IsNullOrWhiteSpace(key) ? null : key;
    }

    /// <inheritdoc/>
    public string Name => _model;

    /// <inheritdoc/>
    public async Task<string> DraftAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var body = new JsonObject
        {
            ["model"] = _model,
            ["stream"] = false,
            ["temperature"] = 0,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        if (_key is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
        }

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The model server answered {(int)response.StatusCode}: {Shorten(text)}"));
            }

            var reply = (JsonNode.Parse(text)?["choices"] as JsonArray)?.FirstOrDefault()?["message"]?["content"]?.GetValue<string>();
            return reply ?? throw new InvalidOperationException("The model server's answer had no message: " + Shorten(text));
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException("The model server could not be reached: " + ex.Message, ex);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The model server's answer was not understood: " + ex.Message, ex);
        }
    }

    private static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
}
