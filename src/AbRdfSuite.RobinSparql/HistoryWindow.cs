using AbRdfSuite.AppCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AbRdfSuite.RobinSparql;

/// <summary>
/// The history window: every run with its time, connection and outcome, a search box, the statement of the selected run, and
/// buttons to open it against its connection or to delete it.
/// </summary>
internal sealed class HistoryWindow : Window
{
    private readonly WorkbenchViewModel model;
    private readonly Action<RunRecord> open;
    private readonly TextBlock status;
    private readonly Button openButton;
    private readonly Button deleteButton;

    /// <summary>Initializes a new instance of the <see cref="HistoryWindow"/> class.</summary>
    /// <param name="model">The workbench whose runs are shown.</param>
    /// <param name="open">Called to open a run in the editor; the window stays open.</param>
    public HistoryWindow(WorkbenchViewModel model, Action<RunRecord> open)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(open);
        this.model = model;
        this.open = open;
        Title = "History";
        Width = 820;
        Height = 560;
        Search = new TextBox { Name = "HistorySearchBox", PlaceholderText = "Search the statement, connection or result" };
        List = new ListBox { Name = "HistoryList", DisplayMemberBinding = new Avalonia.Data.Binding(nameof(RunRecord.Display)) };
        Preview = new TextBox { Name = "HistoryPreview", IsReadOnly = true, AcceptsReturn = true, FontFamily = "Menlo,Consolas,monospace", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        status = new TextBlock { Name = "HistoryStatus", VerticalAlignment = VerticalAlignment.Center };
        openButton = new Button { Name = "HistoryOpenButton", Content = "Open", IsDefault = true };
        deleteButton = new Button { Name = "HistoryDeleteButton", Content = "Delete" };
        var clearButton = new Button { Name = "HistoryClearButton", Content = "Clear all" };
        var closeButton = new Button { Name = "HistoryCloseButton", Content = "Close", IsCancel = true };

        Search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                Refresh();
            }
        };
        List.SelectionChanged += (_, _) => Preview.Text = (List.SelectedItem as RunRecord)?.Text ?? string.Empty;
        List.DoubleTapped += (_, _) => OpenSelected();
        openButton.Click += (_, _) => OpenSelected();
        deleteButton.Click += (_, _) => DeleteSelected();
        clearButton.Click += (_, _) =>
        {
            model.ClearHistory();
            Refresh();
        };
        closeButton.Click += (_, _) => Close();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { openButton, deleteButton, clearButton, closeButton } };
        var bottom = new DockPanel { Children = { buttons, status } };
        DockPanel.SetDock(buttons, Dock.Right);
        var body = new Grid { RowDefinitions = new RowDefinitions("*,6,160") };
        body.Children.Add(List);
        var splitter = new GridSplitter();
        Grid.SetRow(splitter, 1);
        body.Children.Add(splitter);
        Grid.SetRow(Preview, 2);
        body.Children.Add(Preview);
        var root = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(Search, Dock.Top);
        Search.Margin = new Thickness(0, 0, 0, 6);
        DockPanel.SetDock(bottom, Dock.Bottom);
        bottom.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(Search);
        root.Children.Add(bottom);
        root.Children.Add(body);
        Content = root;
        Refresh();
    }

    /// <summary>Gets the search box.</summary>
    internal TextBox Search { get; }

    /// <summary>Gets the list of runs.</summary>
    internal ListBox List { get; }

    /// <summary>Gets the box that shows the statement of the selected run.</summary>
    internal TextBox Preview { get; }

    private void Refresh()
    {
        var found = model.Runs.Search(Search.Text);
        List.ItemsSource = found;
        status.Text = found.Count == model.Runs.Items.Count
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{found.Count} run(s).")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{found.Count} of {model.Runs.Items.Count} run(s).");
    }

    /// <summary>Opens the selected run in the editor, as the Open button does.</summary>
    internal void OpenSelected()
    {
        if (List.SelectedItem is RunRecord run)
        {
            open(run);
        }
    }

    /// <summary>Deletes the selected run, as the Delete button does.</summary>
    internal void DeleteSelected()
    {
        if (List.SelectedItem is RunRecord run && model.DeleteRun(run))
        {
            Refresh();
        }
    }
}
