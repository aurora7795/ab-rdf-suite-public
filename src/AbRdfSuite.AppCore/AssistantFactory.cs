using AbRdfSuite.Ariadne.Assist;

namespace AbRdfSuite.AppCore;

/// <summary>Makes the model the settings point to: a chat-completions server when one is named, otherwise a command. No vendor or key is built in.</summary>
public static class AssistantFactory
{
    /// <summary>The environment variable that holds an API key for a hosted chat-completions server; keys are never kept in settings.</summary>
    public const string KeyVariable = "ABRDF_ASSISTANT_KEY";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>Makes the drafter the settings describe.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The drafter, or <see langword="null"/> when no model is set up.</returns>
    public static IQueryDrafter? Create(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.AssistantEndpoint.Length > 0 && settings.AssistantModel.Length > 0 && Uri.TryCreate(settings.AssistantEndpoint, UriKind.Absolute, out var endpoint)
            && endpoint.Scheme is "http" or "https")
        {
            return new ChatCompletionsQueryDrafter(Http, endpoint, settings.AssistantModel, Environment.GetEnvironmentVariable(KeyVariable));
        }

        return settings.AssistantCommand.Length > 0 ? new CommandQueryDrafter(settings.AssistantCommand) : null;
    }
}
