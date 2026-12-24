using AbRdfSuite.AppCore;
using AbRdfSuite.Ui;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AbRdfSuite.Morse;

/// <summary>The settings dialog: default namespace, theme, font size and history size.</summary>
internal sealed class SettingsDialog : Window
{
    private readonly TextBox ns;
    private readonly ComboBox theme;
    private readonly NumericUpDown fontSize;
    private readonly NumericUpDown history;
    private readonly TextBox changes;

    /// <summary>Initializes a new instance of the <see cref="SettingsDialog"/> class.</summary>
    /// <param name="current">The settings in force.</param>
    public SettingsDialog(AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        Title = "Settings";
        DialogSizing.Apply(this, 460, 460);
        ns = new TextBox { Name = "DefaultNamespaceBox", Text = current.DefaultNamespace, PlaceholderText = "e.g. http://example.org/ont#" };
        theme = new ComboBox { Name = "ThemeBox", ItemsSource = AppSettings.Themes, SelectedItem = current.Theme, HorizontalAlignment = HorizontalAlignment.Stretch };
        fontSize = new NumericUpDown { Name = "FontSizeBox", Minimum = 9, Maximum = 32, Increment = 1, FormatString = "0", Value = (decimal)current.FontSize };
        history = new NumericUpDown { Name = "HistorySizeBox", Minimum = 0, Maximum = 1000, Increment = 10, FormatString = "0", Value = current.HistorySize };
        changes = new TextBox { Name = "ChangesFolderBox", Text = current.ChangesFolder, PlaceholderText = AppSettings.DefaultChangesFolder() };
        var save = new Button { Name = "SaveSettingsButton", Content = "Save", IsDefault = true };
        var cancel = new Button { Name = "CancelSettingsButton", Content = "Cancel", IsCancel = true };
        save.Click += (_, _) => Close(Result());
        cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(16),
            Spacing = 8,
            Children =
            {
                Label("Default namespace (used when a connection has none)"),
                ns,
                Label("Theme"),
                theme,
                Label("Font size"),
                fontSize,
                Label("History size (recent views and saved statements)"),
                history,
                Label("Folder of proposed changes (the --changes folder of abrdf-mcp; empty for the default)"),
                changes,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { save, cancel } },
            },
        };
    }

    private static TextBlock Label(string text) => new() { Text = text, Opacity = 0.8 };

    private AppSettings Result() => new(
        ns.Text ?? string.Empty,
        theme.SelectedItem as string ?? "System",
        (double)(fontSize.Value ?? 14),
        (int)(history.Value ?? 100),
        changes.Text ?? string.Empty);
}
