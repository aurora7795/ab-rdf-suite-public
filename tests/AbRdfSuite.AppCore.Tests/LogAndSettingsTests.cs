using System.ComponentModel;
using AbRdfSuite.AppCore;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class LogAndSettingsTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "abrdf-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class Part : ObservableObject
    {
        private string status = "";

        public string Status
        {
            get => status;
            set => SetProperty(ref status, value);
        }
    }

    [Fact]
    public void Every_status_a_part_shows_is_kept_with_its_source_and_errors_are_found_by_their_text()
    {
        var log = new ActivityLog();
        var part = new Part();
        log.Watch("Canvas", part, () => part.Status);
        part.Status = "Loading…";
        part.Status = "Loaded 3 entities.";
        part.Status = "Loaded 3 entities.";
        part.Status = "Failed: the store said no.";

        Assert.Equal(2, log.Entries.Count);
        Assert.Equal(1, log.ErrorCount);
        Assert.Equal(("Canvas", LogLevel.Error), (log.Entries[1].Source, log.Entries[1].Level));
        Assert.EndsWith("[Canvas] Failed: the store said no.", log.Entries[1].Line, StringComparison.Ordinal);

        log.ErrorsOnly = true;
        Assert.Equal(["Failed: the store said no."], log.Visible.Select(e => e.Message));
        Assert.Contains("ERROR", log.ToText(), StringComparison.Ordinal);
        Assert.DoesNotContain("Loaded", log.ToText(), StringComparison.Ordinal);

        log.ErrorsOnly = false;
        Assert.Equal(2, log.Visible.Count);
        log.Clear();
        Assert.Empty(log.Visible);
        Assert.Equal(0, log.ErrorCount);
    }

    [Fact]
    public void The_log_keeps_only_the_latest_thousand_lines()
    {
        var log = new ActivityLog();
        for (var i = 0; i < 1005; i++)
        {
            log.Add(LogLevel.Info, "Test", "line " + i);
        }

        Assert.Equal(1000, log.Entries.Count);
        Assert.Equal(1000, log.Visible.Count);
        Assert.Equal("line 5", log.Entries[0].Message);
    }

    [Fact]
    public void Settings_are_saved_read_back_and_kept_in_range()
    {
        var store = new SettingsStore(Path.Combine(directory, "settings.json"));
        Assert.Equal(AppSettings.Default, store.Load());

        store.Save(new AppSettings(" http://example.org/ont# ", "Dark", 100, -5));
        Assert.Equal(new AppSettings("http://example.org/ont#", "Dark", 32, 0), store.Load());

        File.WriteAllText(Path.Combine(directory, "settings.json"), "{ not json");
        Assert.Equal(AppSettings.Default, store.Load());
        Assert.Equal("System", new AppSettings("", "Purple", 14, 10).Normalized().Theme);
    }

    [Fact]
    public void Applying_settings_changes_the_default_namespace_and_history_and_keeps_them_for_next_time()
    {
        var path = Path.Combine(directory, "settings.json");
        using var shell = new ShellViewModel(new InMemoryCredentialStore(), new ConnectionFactory(new InMemoryCredentialStore()), null, new SettingsStore(path))
        {
            Recents = new RecentFiles(Path.Combine(directory, "recent.json")),
        };
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        shell.ApplySettings(new AppSettings("http://example.org/ont#", "Light", 18, 3));

        Assert.Contains(nameof(ShellViewModel.Settings), changed);
        Assert.Equal(3, shell.Recents.Limit);
        Assert.Contains(shell.Log.Entries, e => e.Message == "Settings saved.");
        using var again = new ShellViewModel(new InMemoryCredentialStore(), new ConnectionFactory(new InMemoryCredentialStore()), null, new SettingsStore(path));
        Assert.Equal(new AppSettings("http://example.org/ont#", "Light", 18, 3), again.Settings);
    }
}
