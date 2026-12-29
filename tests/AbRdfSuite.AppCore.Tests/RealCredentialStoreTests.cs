using System.Diagnostics;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

/// <summary>
/// The credential stores against the real operating system. The system stores are opt-in (the <c>os-checks</c> workflow sets
/// <c>ABRDF_OS_CREDENTIAL_TESTS=1</c> on a runner), so a developer's own Keychain or keyring is never touched by a plain test run.
/// Only dummy values are stored, under a name no real connection uses, and removed again.
/// </summary>
public sealed class RealCredentialStoreTests
{
    private const string Awkward = "p\"w\\1 é";

    private static bool Enabled => Environment.GetEnvironmentVariable("ABRDF_OS_CREDENTIAL_TESTS") == "1";

    private static string Key() => "test:" + Guid.NewGuid().ToString("N");

    [RealStoreFact(Platform.MacOS)]
    public async Task The_macos_keychain_stores_and_reads_back_a_password_that_needs_quoting_without_showing_it_in_a_process_list()
    {
        var store = new MacKeychainCredentialStore(OsCredentialStores.DefaultRunner);
        var key = Key();
        try
        {
            using var stop = new CancellationTokenSource();
            var watcher = Task.Run(() => Watch(stop.Token));

            store.SetSecret(key, Awkward);
            await stop.CancelAsync();
            Assert.Empty(await watcher);

            // A new store object reads it again, as Morse does after a restart.
            Assert.Equal(Awkward, new MacKeychainCredentialStore(OsCredentialStores.DefaultRunner).GetSecret(key));

            // The item is filed under the service and account the manual check looks for in Keychain Access.
            var (code, _) = OsCredentialStores.Run("/usr/bin/security", ["find-generic-password", "-s", OsCredentialStores.ServiceName, "-a", key], null);
            Assert.Equal(0, code);

            store.SetSecret(key, "second");
            Assert.Equal("second", store.GetSecret(key));
        }
        finally
        {
            store.RemoveSecret(key);
        }

        Assert.Null(store.GetSecret(key));
    }

    /// <summary>Lists the process arguments over and over while a password is saved, and returns every line that holds the password or its hexadecimal form.</summary>
    private static List<string> Watch(CancellationToken stop)
    {
        var hex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(Awkward));
        var leaks = new List<string>();
        while (!stop.IsCancellationRequested)
        {
            var (_, listing) = OsCredentialStores.Run("/bin/ps", ["-ww", "-A", "-o", "args="], null);
            leaks.AddRange(listing.Split('\n').Where(l => l.Contains("add-generic", StringComparison.Ordinal) && (l.Contains(Awkward, StringComparison.Ordinal) || l.Contains(hex, StringComparison.OrdinalIgnoreCase))));
        }

        return leaks;
    }

    [RealStoreFact(Platform.Linux)]
    public void The_linux_secret_service_stores_and_reads_back_a_password_through_secret_tool()
    {
        Assert.True(LinuxSecretServiceCredentialStore.IsAvailable(OsCredentialStores.DefaultRunner), "secret-tool is not installed");
        var store = new LinuxSecretServiceCredentialStore(OsCredentialStores.DefaultRunner);
        var key = Key();
        try
        {
            store.SetSecret(key, Awkward);
            var (code, output) = OsCredentialStores.Run("secret-tool", ["lookup", "service", OsCredentialStores.ServiceName, "account", key], null);
            Assert.True(code == 0, "lookup exit code " + code);
            Assert.Equal(Awkward, output);
            Assert.Equal(Awkward, new LinuxSecretServiceCredentialStore(OsCredentialStores.DefaultRunner).GetSecret(key));
        }
        finally
        {
            store.RemoveSecret(key);
        }

        Assert.Null(store.GetSecret(key));
    }

    [RealStoreFact(Platform.Windows)]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void A_damaged_credentials_file_is_kept_beside_the_original_before_the_next_save_replaces_it()
    {
        var folder = Path.Combine(Path.GetTempPath(), "abrdf-dpapi-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "credentials.dat");
        try
        {
            Directory.CreateDirectory(folder);
            new DpapiCredentialStore(path).SetSecret("morse:Old", "old-pw");
            var good = File.ReadAllText(path);

            File.WriteAllText(path, "{ this is not json");
            var damaged = new DpapiCredentialStore(path);
            Assert.Null(damaged.GetSecret("morse:Old"));

            damaged.SetSecret("morse:New", "new-pw");

            Assert.Equal("{ this is not json", File.ReadAllText(path + ".unreadable"));
            Assert.Equal("new-pw", new DpapiCredentialStore(path).GetSecret("morse:New"));
            Assert.DoesNotContain("new-pw", File.ReadAllText(path));

            // The first, good file is what a person would restore from: it still decrypts for the same user.
            File.WriteAllText(path, good);
            Assert.Equal("old-pw", new DpapiCredentialStore(path).GetSecret("morse:Old"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [RealStoreFact(Platform.Windows)]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void An_entry_that_cannot_be_decrypted_reads_as_missing_and_the_others_survive()
    {
        var folder = Path.Combine(Path.GetTempPath(), "abrdf-dpapi-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "credentials.dat");
        try
        {
            var store = new DpapiCredentialStore(path);
            store.SetSecret("morse:Good", "good-pw");
            File.WriteAllText(path, File.ReadAllText(path).Replace("{", "{\"morse:Bad\":\"not base64!\",", StringComparison.Ordinal));
            var again = new DpapiCredentialStore(path);
            Assert.Null(again.GetSecret("morse:Bad"));
            Assert.Equal("good-pw", again.GetSecret("morse:Good"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal enum Platform
    {
        MacOS,
        Linux,
        Windows,
    }

    /// <summary>A test for one operating system: skipped elsewhere, and for the system stores skipped unless the os-checks workflow asks for them.</summary>
    internal sealed class RealStoreFactAttribute : FactAttribute
    {
        public RealStoreFactAttribute(Platform platform)
        {
            var here = platform switch
            {
                Platform.MacOS => OperatingSystem.IsMacOS(),
                Platform.Linux => OperatingSystem.IsLinux(),
                _ => OperatingSystem.IsWindows(),
            };
            if (!here)
            {
                Skip = "Runs on " + platform + " only.";
            }
            else if (platform != Platform.Windows && !Enabled)
            {
                Skip = "Set ABRDF_OS_CREDENTIAL_TESTS=1 to use the real " + (platform == Platform.MacOS ? "Keychain" : "Secret Service") + ".";
            }
        }
    }
}
