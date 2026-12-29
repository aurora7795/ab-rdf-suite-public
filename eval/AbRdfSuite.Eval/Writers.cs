using System.Diagnostics;
using System.Text.RegularExpressions;

namespace AbRdfSuite.Eval;

/// <summary>Something that answers a prompt with a query: a model, or the reference answers.</summary>
public interface IQueryWriter
{
    /// <summary>Gets a short name for reports.</summary>
    string Name { get; }

    /// <summary>Answers one question.</summary>
    /// <param name="question">The question, with its reference answer (only <see cref="ReferenceWriter"/> may read it).</param>
    /// <param name="track">The language asked for.</param>
    /// <param name="prompt">The prompt to give a model.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The raw reply.</returns>
    Task<string> WriteAsync(Question question, Track track, string prompt, CancellationToken cancellationToken = default);
}

/// <summary>Returns the reference queries. It proves the harness and the questions are sound (every question must score correct); it says nothing about any model.</summary>
public sealed class ReferenceWriter : IQueryWriter
{
    /// <inheritdoc />
    public string Name => "reference";

    /// <inheritdoc />
    public Task<string> WriteAsync(Question question, Track track, string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Task.FromResult(track == Track.Eql ? question.Eql : question.Sparql);
    }
}

/// <summary>
/// Gives the prompt to a command on standard input and takes its standard output as the reply, so any model with a command line works:
/// <c>claude -p</c>, <c>ollama run &lt;model&gt;</c>, a script that calls an API.
/// </summary>
public sealed class CommandWriter : IQueryWriter
{
    private readonly string _command;
    private readonly TimeSpan _timeout;

    /// <summary>Initializes a new instance of the <see cref="CommandWriter"/> class.</summary>
    /// <param name="command">The command line, run through the shell.</param>
    /// <param name="label">A name for reports, for example the model.</param>
    /// <param name="timeout">How long one answer may take.</param>
    public CommandWriter(string command, string label, TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        _command = command;
        Name = label;
        _timeout = timeout ?? TimeSpan.FromMinutes(5);
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public async Task<string> WriteAsync(Question question, Track track, string prompt, CancellationToken cancellationToken = default)
    {
        var shell = OperatingSystem.IsWindows() ? "cmd" : "/bin/sh";
        var start = new ProcessStartInfo(shell)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(OperatingSystem.IsWindows() ? "/c" : "-c");
        start.ArgumentList.Add(_command);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start '{_command}'.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.StandardInput.WriteAsync(prompt).ConfigureAwait(false);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The command ended without reading its input; its exit code and error say why.
        }

        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        var text = await output.ConfigureAwait(false);
        return process.ExitCode == 0
            ? text
            : throw new InvalidOperationException($"'{_command}' exited with {process.ExitCode}: {(await error.ConfigureAwait(false)).Trim()}");
    }
}

/// <summary>Pulls the query out of a model's reply.</summary>
public static partial class Reply
{
    /// <summary>Takes the first fenced code block, or the whole reply when there is none, and trims it.</summary>
    /// <param name="reply">The raw reply.</param>
    /// <returns>The query text.</returns>
    public static string Query(string reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var match = Fence().Match(reply);
        return (match.Success ? match.Groups[1].Value : reply).Trim();
    }

    [GeneratedRegex(@"```[A-Za-z]*[ \t]*\r?\n(.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Fence();
}
