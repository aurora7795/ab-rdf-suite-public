using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace AbRdfSuite.Ariadne.Assist;

/// <summary>
/// Runs a command line with the prompt on standard input and reads the reply from standard output, for example <c>ollama run llama3</c> or <c>claude -p</c>.
/// The command is the person's own and runs through their shell.
/// </summary>
public sealed class CommandQueryDrafter : IQueryDrafter
{
    private readonly string _command;
    private readonly TimeSpan _timeout;

    /// <summary>Initializes a new instance of the <see cref="CommandQueryDrafter"/> class.</summary>
    /// <param name="command">The command line, run by the shell (<c>/bin/sh -c</c>, or <c>cmd /c</c> on Windows).</param>
    /// <param name="timeout">How long to wait for a reply; five minutes when <see langword="null"/>.</param>
    public CommandQueryDrafter(string command, TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        _command = command;
        _timeout = timeout ?? TimeSpan.FromMinutes(5);
    }

    /// <inheritdoc/>
    public string Name => _command.Length <= 40 ? _command : _command[..40] + "…";

    /// <inheritdoc/>
    public async Task<string> DraftAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var info = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd" : "/bin/sh")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(OperatingSystem.IsWindows() ? "/c" : "-c");
        info.ArgumentList.Add(_command);
        using var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException("The command could not be started: " + ex.Message, ex);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            try
            {
                await process.StandardInput.WriteAsync(prompt.AsMemory(), timeout.Token).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The command ended without reading its input; its exit code and error say why.
            }

            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var reply = await output.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                var message = (await error.ConfigureAwait(false)).Trim();
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The command exited with code {process.ExitCode}{(message.Length > 0 ? ": " + message : string.Empty)}"));
            }

            return reply;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Kill(process);
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The command did not answer within {_timeout.TotalSeconds:0} seconds."));
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already gone.
        }
    }
}
