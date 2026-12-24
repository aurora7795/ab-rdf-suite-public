namespace AbRdfSuite.Ariadne.Assist;

/// <summary>
/// Anything that can turn a prompt into a reply: a language model run from a command, a local server, a hosted API. The library only builds the prompt
/// (<see cref="EqlPrompt"/>) and reads the reply, so no model, vendor or key is built in (#19).
/// </summary>
public interface IQueryDrafter
{
    /// <summary>Gets a short name for the status line, for example the model.</summary>
    string Name { get; }

    /// <summary>Sends the prompt and returns the reply text.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reply text.</returns>
    /// <exception cref="InvalidOperationException">The model could not be reached or answered with an error; the message says why.</exception>
    Task<string> DraftAsync(string prompt, CancellationToken cancellationToken = default);
}
