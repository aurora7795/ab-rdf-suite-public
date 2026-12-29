using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace AbRdfSuite.AppCore;

/// <summary>How serious a line of the activity log is.</summary>
public enum LogLevel
{
    /// <summary>Something happened.</summary>
    Info,

    /// <summary>Something failed.</summary>
    Error,
}

/// <summary>One line of the activity log.</summary>
/// <param name="Time">When it happened.</param>
/// <param name="Level">How serious it is.</param>
/// <param name="Source">Which part of the client said it, such as <c>Canvas</c>.</param>
/// <param name="Message">What was said.</param>
public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Source, string Message)
{
    /// <summary>Gets the entry as one line of text, for display and copying.</summary>
    public string Line => string.Create(CultureInfo.InvariantCulture, $"{Time.LocalDateTime:HH:mm:ss} {(Level == LogLevel.Error ? "ERROR" : "info ")} [{Source}] {Message}");

    /// <inheritdoc/>
    public override string ToString() => Line;
}

/// <summary>
/// What the client has done and what went wrong, oldest first, for the log and errors panes. Each part of the client keeps a
/// one-line status; <see cref="Watch"/> copies every change of it here so that nothing is lost when the next one replaces it.
/// </summary>
public sealed class ActivityLog : ObservableObject
{
    private const int Capacity = 1000;

    private bool errorsOnly;

    /// <summary>Gets the lines shown now: all of them, or only the errors when <see cref="ErrorsOnly"/> is set.</summary>
    public ObservableCollection<LogEntry> Visible { get; } = [];

    /// <summary>Gets every line kept, oldest first.</summary>
    public IReadOnlyList<LogEntry> Entries => entries;

    /// <summary>Gets how many errors are in the log.</summary>
    public int ErrorCount => entries.Count(e => e.Level == LogLevel.Error);

    /// <summary>Gets or sets a value indicating whether only errors are shown.</summary>
    public bool ErrorsOnly
    {
        get => errorsOnly;
        set
        {
            if (SetProperty(ref errorsOnly, value))
            {
                Refill();
            }
        }
    }

    private readonly List<LogEntry> entries = [];

    /// <summary>Adds a line.</summary>
    /// <param name="level">How serious it is.</param>
    /// <param name="source">Which part of the client says it.</param>
    /// <param name="message">What to say.</param>
    public void Add(LogLevel level, string source, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var entry = new LogEntry(DateTimeOffset.Now, level, source, message.Trim());
        entries.Add(entry);
        if (entries.Count > Capacity)
        {
            var dropped = entries[0];
            entries.RemoveAt(0);
            Visible.Remove(dropped);
        }

        if (!errorsOnly || level == LogLevel.Error)
        {
            Visible.Add(entry);
        }

        if (level == LogLevel.Error)
        {
            OnPropertyChanged(nameof(ErrorCount));
        }
    }

    /// <summary>Adds a line, guessing the level: a message that starts with Error or Failed, or says it failed, is an error.</summary>
    /// <param name="source">Which part of the client says it.</param>
    /// <param name="message">What to say.</param>
    public void Add(string source, string message) => Add(LooksLikeError(message) ? LogLevel.Error : LogLevel.Info, source, message);

    /// <summary>Records every change of a one-line status of a part of the client.</summary>
    /// <param name="source">The part's name.</param>
    /// <param name="subject">The object with the status.</param>
    /// <param name="read">Reads the current status.</param>
    public void Watch(string source, INotifyPropertyChanged subject, Func<string> read)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(read);
        var last = string.Empty;
        subject.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != "Status")
            {
                return;
            }

            var text = read();
            if (text != last && !text.EndsWith('…'))
            {
                last = text;
                Add(source, text);
            }
        };
    }

    /// <summary>Empties the log.</summary>
    public void Clear()
    {
        entries.Clear();
        Visible.Clear();
        OnPropertyChanged(nameof(ErrorCount));
    }

    /// <summary>Gets the lines shown now as text, one per line, for copying.</summary>
    /// <returns>The text.</returns>
    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var entry in Visible)
        {
            text.AppendLine(entry.Line);
        }

        return text.ToString();
    }

    private static bool LooksLikeError(string message) =>
        message.StartsWith("Error", StringComparison.OrdinalIgnoreCase)
        || message.StartsWith("Failed", StringComparison.OrdinalIgnoreCase)
        || message.Contains("failed", StringComparison.OrdinalIgnoreCase)
        || message.Contains("cannot", StringComparison.OrdinalIgnoreCase);

    private void Refill()
    {
        Visible.Clear();
        foreach (var entry in entries.Where(e => !errorsOnly || e.Level == LogLevel.Error))
        {
            Visible.Add(entry);
        }
    }
}
