using System.Text.Json;

namespace AbRdfSuite.AppCore;

/// <summary>The choices a person makes in the settings dialog.</summary>
/// <param name="DefaultNamespace">The Ariadne namespace used when a connection has none.</param>
/// <param name="Theme">System, Light or Dark.</param>
/// <param name="FontSize">The size of text in the window, in points.</param>
/// <param name="HistorySize">How many recent views and statements are kept.</param>
/// <param name="ChangesFolder">The folder that holds the change sets proposed by an AI client (the folder given to <c>abrdf-mcp --changes</c>); empty for the per-user default.</param>
/// <param name="AssistantCommand">The command that runs a language model for the EQL assistant (prompt on standard input, reply on standard output), or empty.</param>
/// <param name="AssistantEndpoint">The base address of a server with a chat-completions API (for example <c>http://localhost:11434/v1</c>), or empty.</param>
/// <param name="AssistantModel">The model name to ask that server for.</param>
public sealed record AppSettings(string DefaultNamespace, string Theme, double FontSize, int HistorySize, string ChangesFolder = "", string AssistantCommand = "", string AssistantEndpoint = "", string AssistantModel = "")
{
    /// <summary>The theme names, in the order the dialog lists them.</summary>
    public static IReadOnlyList<string> Themes { get; } = ["System", "Light", "Dark"];

    /// <summary>Gets the settings used until a person changes them.</summary>
    public static AppSettings Default { get; } = new(string.Empty, "System", 14, 100);

    /// <summary>Gets the settings with out-of-range values brought back into range.</summary>
    /// <returns>Settings that are safe to use.</returns>
    public AppSettings Normalized() => new(
        (DefaultNamespace ?? string.Empty).Trim(),
        Themes.Contains(Theme, StringComparer.Ordinal) ? Theme : "System",
        Math.Clamp(double.IsFinite(FontSize) ? FontSize : 14, 9, 32),
        Math.Clamp(HistorySize, 0, 1000),
        (ChangesFolder ?? string.Empty).Trim(),
        (AssistantCommand ?? string.Empty).Trim(),
        (AssistantEndpoint ?? string.Empty).Trim(),
        (AssistantModel ?? string.Empty).Trim());

    /// <summary>Gets the per-user default folder for proposed change sets.</summary>
    /// <returns>A path under the user's application data folder.</returns>
    public static string DefaultChangesFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "changes");

    /// <summary>Gets the folder to read change sets from: the chosen one, or the default.</summary>
    /// <returns>A folder path.</returns>
    public string EffectiveChangesFolder() => string.IsNullOrWhiteSpace(ChangesFolder) ? DefaultChangesFolder() : ChangesFolder;
}

/// <summary>Reads and writes <see cref="AppSettings"/> as a JSON file.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="SettingsStore"/> class.</summary>
    /// <param name="path">The file to use; its folder is created on the first save.</param>
    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the per-user default location of the settings file.</summary>
    /// <returns>A path under the user's application data folder.</returns>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "settings.json");

    /// <summary>Loads the settings, or the defaults when the file is missing or unreadable.</summary>
    /// <returns>The settings; never <see langword="null"/>.</returns>
    public AppSettings Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options)?.Normalized() ?? AppSettings.Default
                : AppSettings.Default;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return AppSettings.Default;
        }
    }

    /// <summary>Writes the settings.</summary>
    /// <param name="settings">The settings to keep.</param>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings.Normalized(), Options));
        File.Move(temporary, path, overwrite: true);
    }
}
