using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class OsCredentialStoreTests
{
    private sealed class FakeTool
    {
        public readonly List<(string File, string[] Args, string? Input)> Calls = [];
        public (int, string) Result = (0, string.Empty);

        public (int ExitCode, string Output) Run(string file, IReadOnlyList<string> args, string? input)
        {
            Calls.Add((file, [.. args], input));
            return Result;
        }
    }

    [Fact]
    public void The_keychain_store_sends_the_password_through_input_not_arguments()
    {
        var tool = new FakeTool();
        var store = new MacKeychainCredentialStore(tool.Run);
        tool.Result = (0, "pw\n");
        store.SetSecret("morse:My \"store\"", "pw");
        var (_, args, input) = tool.Calls[0];
        Assert.Equal(["-i"], args);
        Assert.Equal("add-generic-password -U -s \"AbRdfSuite\" -a \"morse:My \\\"store\\\"\" -X 7077\n", input);
        Assert.DoesNotContain("pw", string.Join(' ', args));
        Assert.Equal("pw", store.GetSecret("morse:Local"));
        tool.Result = (44, string.Empty);
        Assert.Null(store.GetSecret("missing"));
        Assert.Throws<InvalidOperationException>(() => store.SetSecret("k", "v"));
    }

    [Fact]
    public void The_keychain_store_files_a_password_that_is_not_plain_ascii_as_marked_hex_and_reads_it_back()
    {
        var tool = new FakeTool();
        var store = new MacKeychainCredentialStore(tool.Run);
        const string Secret = "p\"w\\1 é";
        var stored = "utf8hex:" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(Secret));
        tool.Result = (0, stored + "\n");

        store.SetSecret("k", Secret);

        Assert.EndsWith(" -X " + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(stored)) + "\n", tool.Calls[0].Input, StringComparison.Ordinal);
        Assert.Equal(Secret, store.GetSecret("k"));

        // A password that happens to start with the marker is marked too, and one saved by an earlier version is read as it is.
        Assert.Equal(["utf8hex:" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes("utf8hex:41"))], new[] { Marked(tool, store, "utf8hex:41") });
        tool.Result = (0, "legacy-ascii\n");
        Assert.Equal("legacy-ascii", store.GetSecret("k"));
        tool.Result = (0, "utf8hex:zz\n");
        Assert.Null(store.GetSecret("k"));
    }

    private static string Marked(FakeTool tool, MacKeychainCredentialStore store, string secret)
    {
        tool.Result = (0, "utf8hex:" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(secret)) + "\n");
        store.SetSecret("k2", secret);
        var input = tool.Calls.Last(c => c.Input is not null).Input!;
        var hex = input[(input.LastIndexOf(" -X ", StringComparison.Ordinal) + 4)..].Trim();
        return System.Text.Encoding.UTF8.GetString(Convert.FromHexString(hex));
    }

    [Fact]
    public void The_keychain_store_fails_when_the_stored_password_cannot_be_read_back()
    {
        var tool = new FakeTool { Result = (0, "something else\n") };
        Assert.Throws<InvalidOperationException>(() => new MacKeychainCredentialStore(tool.Run).SetSecret("k", "v"));
    }

    [Fact]
    public void A_tool_that_never_exits_is_killed_and_reported_as_a_failure()
    {
        var (file, args) = OperatingSystem.IsWindows() ? ("ping", new[] { "-n", "30", "127.0.0.1" }) : ("sleep", new[] { "30" });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (code, _) = OsCredentialStores.Run(file, args, null, TimeSpan.FromMilliseconds(500));
        Assert.Equal(-1, code);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void A_tool_that_prints_a_lot_before_reading_its_input_does_not_deadlock()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (code, output) = OsCredentialStores.Run("sh", ["-c", "head -c 300000 /dev/zero | tr '\\0' x; cat >/dev/null"], new string('y', 300000), TimeSpan.FromSeconds(20));
        Assert.Equal(0, code);
        Assert.Equal(300000, output.Length);
    }

    [Fact]
    public void The_secret_service_store_sends_the_password_through_input_not_arguments()
    {
        var tool = new FakeTool();
        var store = new LinuxSecretServiceCredentialStore(tool.Run);
        tool.Result = (0, "s3cret");
        store.SetSecret("robinsparql:Fuseki", "s3cret");
        var (_, args, input) = tool.Calls[0];
        Assert.Equal("s3cret", input);
        Assert.DoesNotContain("s3cret", args);
        Assert.Contains("robinsparql:Fuseki", args);

        Assert.Equal("s3cret", store.GetSecret("robinsparql:Fuseki"));
        tool.Result = (1, string.Empty);
        Assert.Null(store.GetSecret("none"));
        store.RemoveSecret("robinsparql:Fuseki");
        Assert.Equal("clear", tool.Calls[^1].Args[0]);
    }

    [Fact]
    public void The_secret_service_store_stores_again_when_the_first_value_was_kept_empty_and_fails_when_it_never_stays()
    {
        var stores = 0;
        var empty = true;
        (int, string) Flaky(string file, IReadOnlyList<string> args, string? input)
        {
            if (args[0] == "store")
            {
                stores++;
                empty = stores == 1;
                return (0, string.Empty);
            }

            return empty ? (0, string.Empty) : (0, "kept");
        }

        new LinuxSecretServiceCredentialStore(Flaky).SetSecret("k", "kept");
        Assert.Equal(2, stores);

        var never = new FakeTool();
        Assert.Throws<InvalidOperationException>(() => new LinuxSecretServiceCredentialStore(never.Run).SetSecret("k", "v"));
        Assert.Equal(2, never.Calls.Count(c => c.Args[0] == "store"));
    }

    [Fact]
    public void A_missing_secret_tool_means_no_store()
    {
        var tool = new FakeTool { Result = (-1, string.Empty) };
        Assert.False(LinuxSecretServiceCredentialStore.IsAvailable(tool.Run));
        tool.Result = (0, "0.18");
        Assert.True(LinuxSecretServiceCredentialStore.IsAvailable(tool.Run));
    }

    [Fact]
    public void The_default_chain_always_stores_something()
    {
        var chain = OsCredentialStores.CreateDefaultChain();
        Assert.True(chain.CanStore);
    }

    [SkippableOnNonWindows]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void The_dpapi_store_keeps_secrets_encrypted_across_instances()
    {
        var path = Path.Combine(Path.GetTempPath(), "abrdf-dpapi-" + Guid.NewGuid().ToString("N"), "credentials.dat");
        try
        {
            Assert.True(OperatingSystem.IsWindows());
            new DpapiCredentialStore(path).SetSecret("morse:Local", "pw-123");
            Assert.DoesNotContain("pw-123", File.ReadAllText(path));
            var again = new DpapiCredentialStore(path);
            Assert.Equal("pw-123", again.GetSecret("morse:Local"));
            again.RemoveSecret("morse:Local");
            Assert.Null(new DpapiCredentialStore(path).GetSecret("morse:Local"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}

/// <summary>A test that runs only on Windows, where DPAPI exists.</summary>
public sealed class SkippableOnNonWindowsAttribute : FactAttribute
{
    public SkippableOnNonWindowsAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "DPAPI is available on Windows only.";
        }
    }
}
