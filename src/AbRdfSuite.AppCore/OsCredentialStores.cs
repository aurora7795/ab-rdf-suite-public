using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>Runs a program and returns what it printed; the credential stores use it so tests can replace the real tools.</summary>
/// <param name="fileName">The program.</param>
/// <param name="arguments">The arguments, one per entry (never joined into a shell command line).</param>
/// <param name="standardInput">Text written to the program's input, or <see langword="null"/>.</param>
/// <returns>The exit code and the standard output.</returns>
public delegate (int ExitCode, string Output) ToolRunner(string fileName, IReadOnlyList<string> arguments, string? standardInput);

/// <summary>Picks the credential store the operating system offers, and runs the real tools.</summary>
public static class OsCredentialStores
{
    /// <summary>The service name every secret is filed under.</summary>
    public const string ServiceName = "AbRdfSuite";

    /// <summary>Runs a program for real. A program that is missing gives exit code -1.</summary>
    public static readonly ToolRunner DefaultRunner = (file, args, input) => Run(file, args, input);

    /// <summary>Creates the store for the current system: Keychain on macOS, Secret Service on Linux, DPAPI on Windows.</summary>
    /// <param name="runner">What runs the tools; <see langword="null"/> for the real one.</param>
    /// <returns>The store, or <see langword="null"/> when the system offers none (for example Linux without <c>secret-tool</c>).</returns>
    public static ICredentialStore? Create(ToolRunner? runner = null)
    {
        runner ??= DefaultRunner;
        if (OperatingSystem.IsWindows())
        {
            return new DpapiCredentialStore(DpapiCredentialStore.DefaultPath());
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacKeychainCredentialStore(runner);
        }

        return OperatingSystem.IsLinux() && LinuxSecretServiceCredentialStore.IsAvailable(runner) ? new LinuxSecretServiceCredentialStore(runner) : null;
    }

    /// <summary>The store the clients use: the environment first, then the system store when there is one, then memory for the session.</summary>
    /// <returns>The chain.</returns>
    public static ICredentialStore CreateDefaultChain()
    {
        var stores = new List<ICredentialStore> { new EnvironmentCredentialStore() };
        if (Create() is { } os)
        {
            stores.Add(os);
        }

        stores.Add(new InMemoryCredentialStore());
        return new ChainedCredentialStore([.. stores]);
    }

    /// <summary>How long a credential tool may run before it is killed and reported as failed.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Runs a program, draining its output while the input is written, and kills it when it runs past the timeout.</summary>
    /// <param name="fileName">The program.</param>
    /// <param name="arguments">The arguments, one per entry.</param>
    /// <param name="standardInput">Text written to the program's input, or <see langword="null"/>.</param>
    /// <param name="timeout">How long to wait; <see langword="null"/> for <see cref="DefaultTimeout"/>.</param>
    /// <returns>The exit code and the standard output; -1 when the program is missing, cannot start or was killed for running too long.</returns>
    public static (int ExitCode, string Output) Run(string fileName, IReadOnlyList<string> arguments, string? standardInput, TimeSpan? timeout = null)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardInput = standardInput is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return (-1, string.Empty);
            }

            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (standardInput is not null)
            {
                try
                {
                    process.StandardInput.Write(standardInput);
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                    // The tool closed its input early; its exit code says what happened.
                }
            }

            if (!process.WaitForExit(timeout ?? DefaultTimeout))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                return (-1, string.Empty);
            }

            process.WaitForExit();
            error.GetAwaiter().GetResult();
            return (process.ExitCode, output.GetAwaiter().GetResult());
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (-1, string.Empty);
        }
    }
}

/// <summary>Keeps secrets in the macOS Keychain through the <c>security</c> tool.</summary>
/// <param name="runner">Runs the tool.</param>
public sealed class MacKeychainCredentialStore(ToolRunner runner) : ICredentialStore
{
    private const string Tool = "/usr/bin/security";

    /// <summary>Marks a stored value that holds the UTF-8 bytes of the password as hexadecimal text.</summary>
    internal const string HexMarker = "utf8hex:";

    /// <inheritdoc/>
    public bool CanStore => true;

    /// <inheritdoc/>
    /// <remarks><c>security -w</c> prints a password that is not plain printable ASCII as hexadecimal text, so such passwords are stored with <see cref="HexMarker"/> in front and decoded here. Plain ASCII passwords, including every one saved by an earlier version, are stored and read as they are.</remarks>
    public string? GetSecret(string key)
    {
        var (code, output) = runner(Tool, ["find-generic-password", "-s", OsCredentialStores.ServiceName, "-a", key, "-w"], null);
        if (code != 0)
        {
            return null;
        }

        var text = output.TrimEnd('\r', '\n');
        if (!text.StartsWith(HexMarker, StringComparison.Ordinal))
        {
            return text;
        }

        try
        {
            return Encoding.UTF8.GetString(Convert.FromHexString(text[HexMarker.Length..]));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool NeedsMarker(string secret) =>
        secret.StartsWith(HexMarker, StringComparison.Ordinal) || secret.Any(c => c is < ' ' or > '~');

    /// <inheritdoc/>
    /// <remarks>The password never goes into the arguments of a process: <c>security -i</c> reads the command from standard input, with the password as hexadecimal (<c>-X</c>) so no quoting can change it. The result is read back, because the interactive mode does not report a failed command in its exit code.</remarks>
    public void SetSecret(string key, string secret)
    {
        var stored = NeedsMarker(secret) ? HexMarker + Convert.ToHexString(Encoding.UTF8.GetBytes(secret)) : secret;
        var hex = Convert.ToHexString(Encoding.UTF8.GetBytes(stored));
        var command = "add-generic-password -U -s " + Quote(OsCredentialStores.ServiceName) + " -a " + Quote(key) + " -X " + hex + "\n";
        var (code, _) = runner(Tool, ["-i"], command);
        if (code != 0 || GetSecret(key) != secret)
        {
            throw new InvalidOperationException("The macOS Keychain did not accept the password (exit code " + code + ").");
        }
    }

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <inheritdoc/>
    public void RemoveSecret(string key) => runner(Tool, ["delete-generic-password", "-s", OsCredentialStores.ServiceName, "-a", key], null);
}

/// <summary>Keeps secrets in the Linux Secret Service (GNOME Keyring, KWallet) through the <c>secret-tool</c> program. The password goes in through standard input, never through an argument.</summary>
/// <param name="runner">Runs the tool.</param>
public sealed class LinuxSecretServiceCredentialStore(ToolRunner runner) : ICredentialStore
{
    private const string Tool = "secret-tool";

    /// <inheritdoc/>
    public bool CanStore => true;

    /// <summary>Tells whether <c>secret-tool</c> is installed.</summary>
    /// <param name="runner">Runs the tool.</param>
    /// <returns><see langword="true"/> when the program starts.</returns>
    public static bool IsAvailable(ToolRunner runner) => runner(Tool, ["--version"], null).ExitCode != -1;

    /// <inheritdoc/>
    public string? GetSecret(string key)
    {
        var (code, output) = runner(Tool, ["lookup", "service", OsCredentialStores.ServiceName, "account", key], null);
        return code == 0 && output.Length > 0 ? output : null;
    }

    /// <inheritdoc/>
    public void SetSecret(string key, string secret)
    {
        // The first secret stored in a fresh keyring session is sometimes kept empty although the tool reports success (265),
        // so the value is read back, and stored once more when it did not stay.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var (code, _) = runner(Tool, ["store", "--label=AB RDF Suite: " + key, "service", OsCredentialStores.ServiceName, "account", key], secret);
            if (code != 0)
            {
                throw new InvalidOperationException("The Secret Service did not accept the password (exit code " + code + "). Is a keyring unlocked?");
            }

            if (secret.Length == 0 || GetSecret(key) == secret)
            {
                return;
            }
        }

        throw new InvalidOperationException("The Secret Service did not keep the password. Is a keyring unlocked?");
    }

    /// <inheritdoc/>
    public void RemoveSecret(string key) => runner(Tool, ["clear", "service", OsCredentialStores.ServiceName, "account", key], null);
}

/// <summary>Keeps secrets in a file in the per-user application data folder, each one encrypted with the Windows Data Protection API for the current user. Another user, or a copy of the file on another machine, cannot read them.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class DpapiCredentialStore : ICredentialStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes(OsCredentialStores.ServiceName);
    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="DpapiCredentialStore"/> class.</summary>
    /// <param name="path">The file that holds the encrypted secrets.</param>
    public DpapiCredentialStore(string path) => this.path = path;

    /// <inheritdoc/>
    public bool CanStore => true;

    /// <summary>Gets the default file, <c>credentials.dat</c> beside the workspace file.</summary>
    /// <returns>The path.</returns>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "credentials.dat");

    /// <inheritdoc/>
    public string? GetSecret(string key)
    {
        if (!Load().TryGetValue(key, out var blob))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(blob), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public void SetSecret(string key, string secret)
    {
        var all = Load();
        all[key] = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser));
        Save(all);
    }

    /// <inheritdoc/>
    public void RemoveSecret(string key)
    {
        var all = Load();
        if (all.Remove(key))
        {
            Save(all);
        }
    }

    private Dictionary<string, string> Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Keep what is there: the next save would otherwise replace an unreadable file with one that holds only the new secret.
            try
            {
                File.Copy(path, path + ".unreadable", overwrite: true);
            }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
            {
                // Best effort.
            }

            return [];
        }
    }

    private void Save(Dictionary<string, string> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(all));
        File.Move(temporary, path, overwrite: true);
    }
}
