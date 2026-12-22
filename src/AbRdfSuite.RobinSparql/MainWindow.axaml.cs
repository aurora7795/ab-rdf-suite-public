using System.Net.Http;
using System.Xml;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input.Platform;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace AbRdfSuite.RobinSparql;

/// <summary>The workbench window. It only moves data between controls and <see cref="WorkbenchViewModel"/>.</summary>
public sealed partial class MainWindow : Window
{
    private static readonly HttpClient Http = new();

    private readonly WorkbenchViewModel model;
    private readonly Dictionary<EditorTabViewModel, TextDocument> documents = [];
    private bool showingTab;

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    public MainWindow()
        : this(
            profile => new QueryWorkbench(new SparqlHttpConnector(Http, profile.QueryEndpoint, profile.UpdateEndpoint, profile.DefaultGraph)),
            new WorkspaceStore(WorkspaceStore.DefaultPath()),
            new TabsStore(TabsStore.DefaultPath()),
            new SettingsStore(SettingsStore.DefaultPath()))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class with its own way to reach a store; tests use this.</summary>
    /// <param name="workbenchFactory">Makes a workbench for a connection profile.</param>
    /// <param name="store">Where connections and history are kept; <see langword="null"/> keeps them in memory.</param>
    /// <param name="tabsStore">Where the open tabs are kept; <see langword="null"/> keeps none.</param>
    /// <param name="settingsStore">Where the settings shared with Morse are kept; <see langword="null"/> uses the defaults.</param>
    internal MainWindow(Func<ConnectionProfile, QueryWorkbench> workbenchFactory, WorkspaceStore? store = null, TabsStore? tabsStore = null, SettingsStore? settingsStore = null)
    {
        InitializeComponent();
        var settings = settingsStore?.Load() ?? AppSettings.Default;
        FontSize = settings.FontSize;
        if (settings.Theme != "System" && Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = settings.Theme == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        }

        model = new WorkbenchViewModel(workbenchFactory, ConnectionProfile.LocalFuseki, store, tabsStore) { HistorySize = settings.HistorySize };

        RegisterHighlightings();
        SyntaxBox.ItemsSource = SyntaxNames;
        SyntaxBox.SelectedItem = DefaultSyntax;
        ProfileBox.ItemsSource = model.Profiles;
        ProfileBox.DisplayMemberBinding = new Binding(nameof(ConnectionProfile.Name));
        ConnectionList.ItemsSource = model.Profiles;
        ConnectionList.DisplayMemberBinding = new Binding(nameof(ConnectionProfile.Name));
        ConnectionList.SelectedItem = model.Profile;
        HistoryBox.ItemsSource = model.History;
        TabHeaders.ItemsSource = model.Tabs;
        TabHeaders.ItemTemplate = new FuncDataTemplate<EditorTabViewModel>((tab, _) => MakeTabHeader(tab));
        ShowTab();

        model.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(WorkbenchViewModel.ActiveTab):
                    ShowTab();
                    break;
                case nameof(WorkbenchViewModel.Status):
                    StatusText.Text = model.Status;
                    break;
                case nameof(WorkbenchViewModel.IsRunning):
                    RunButton.IsEnabled = !model.IsRunning;
                    CancelButton.IsEnabled = model.IsRunning;
                    break;
                case nameof(WorkbenchViewModel.Result):
                    ShowResult(model.Result);
                    break;
                default:
                    break;
            }
        };

        SyntaxBox.SelectionChanged += (_, _) =>
        {
            if (SyntaxBox.SelectedItem is string name)
            {
                if (!showingTab)
                {
                    model.ActiveTab.Syntax = name;
                }

                Editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition(name);
                ApplyHighlightingTheme();
            }
        };
        ActualThemeVariantChanged += (_, _) => ApplyHighlightingTheme();

        ProfileBox.SelectionChanged += (_, _) =>
        {
            if (!showingTab && ProfileBox.SelectedItem is ConnectionProfile selected && selected != model.Profile)
            {
                model.Profile = selected;
                ShowProfile(selected);
            }
        };
        TabHeaders.SelectionChanged += (_, _) =>
        {
            if (TabHeaders.SelectedItem is EditorTabViewModel tab)
            {
                model.ActiveTab = tab;
            }
        };
        NewEditorButton.Click += (_, _) => model.NewTab(ConnectionList.SelectedItem as ConnectionProfile);
        ConnectionList.DoubleTapped += (_, _) =>
        {
            if (ConnectionList.SelectedItem is ConnectionProfile selected)
            {
                model.NewTab(selected);
            }
        };
        Closing += (_, _) => model.SaveTabs();
        HistoryBox.SelectionChanged += (_, _) =>
        {
            if (HistoryBox.SelectedItem is string text)
            {
                Editor.Text = text;
                HistoryBox.SelectedItem = null;
            }
        };
        RunButton.Click += async (_, _) => await RunAsync();
        CancelButton.Click += (_, _) => model.Cancel();
        SaveButton.Click += (_, _) => SaveProfile();
        DeleteButton.Click += (_, _) =>
        {
            if (model.DeleteProfile(model.Profile.Name))
            {
                ShowTab();
            }
        };
        CopyCsvButton.Click += async (_, _) =>
        {
            if (model.Result is { Kind: WorkbenchResultKind.Table } table && Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(ResultExport.ToCsv(table));
                StatusText.Text = "Copied " + table.Rows.Count + " row(s) as CSV.";
            }
        };
    }

    /// <summary>Gets the highlighting definitions offered in the syntax list, in display order.</summary>
    internal static IReadOnlyList<string> SyntaxNames { get; } =
        ["SparqlQuery11", "SparqlQuery10", "SparqlUpdate11", "Turtle", "Notation3", "NTriples", "NQuads", "TriG", "RdfXml", "RdfJson"];

    private static string DefaultSyntax => SyntaxNames[0];

    /// <summary>Runs the editor text, as the Run button does. Public so tests can drive the window.</summary>
    /// <returns>A task that completes when the result is shown.</returns>
    public async Task RunAsync()
    {
        model.QueryText = Editor.Text;
        if (ReadProfile(model.Profile.Name) is { } edited)
        {
            model.Profile = edited;
        }

        await model.RunAsync();
    }

    /// <summary>
    /// Registers every ported <c>.xshd</c> under the name in its root element. The legacy files import each other by that
    /// name (for example SPARQL 1.1 imports <c>SparqlQuery10</c> and <c>Turtle</c>), so all must be known before any loads.
    /// </summary>
    private static void RegisterHighlightings()
    {
        var assembly = typeof(MainWindow).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".xshd", StringComparison.Ordinal)))
        {
            string name;
            using (var stream = assembly.GetManifestResourceStream(resource)!)
            {
                name = System.Xml.Linq.XDocument.Load(stream).Root!.Attribute("name")!.Value;
            }

            if (HighlightingManager.Instance.GetDefinition(name) is not null)
            {
                continue;
            }

            var captured = resource;
            HighlightingManager.Instance.RegisterHighlighting(name, [], () =>
            {
                using var stream = assembly.GetManifestResourceStream(captured)!;
                using var reader = XmlReader.Create(stream);
                return HighlightingLoader.Load(reader, HighlightingManager.Instance);
            });
        }
    }

    /// <summary>Fills every control from the tab in front: its own document (with its own undo history), syntax, connection and result.</summary>
    private void ShowTab()
    {
        var tab = model.ActiveTab;
        showingTab = true;
        try
        {
            if (!documents.TryGetValue(tab, out var document))
            {
                document = new TextDocument(tab.QueryText);
                document.TextChanged += (_, _) => tab.QueryText = document.Text;
                documents[tab] = document;
            }

            Editor.Document = document;
            SyntaxBox.SelectedItem = tab.Syntax;
            Editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition(tab.Syntax);
            ApplyHighlightingTheme();
            ProfileBox.SelectedItem = tab.Profile;
            ConnectionList.SelectedItem = tab.Profile;
            TabHeaders.SelectedItem = tab;
            ShowProfile(tab.Profile);
            StatusText.Text = tab.Status;
            RunButton.IsEnabled = !tab.IsRunning;
            CancelButton.IsEnabled = tab.IsRunning;
            ShowResult(tab.Result);
        }
        finally
        {
            showingTab = false;
        }
    }

    private StackPanel MakeTabHeader(EditorTabViewModel tab)
    {
        var title = new TextBlock { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        title.Bind(TextBlock.TextProperty, new Binding(nameof(EditorTabViewModel.Header)) { Source = tab });
        var close = new Button { Content = "×", Padding = new Avalonia.Thickness(6, 0), Margin = new Avalonia.Thickness(6, 0, 0, 0), Background = Avalonia.Media.Brushes.Transparent };
        close.Click += (_, e) =>
        {
            model.CloseTab(tab);
            documents.Remove(tab);
            e.Handled = true;
        };
        return new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { title, close } };
    }

    private void ApplyHighlightingTheme()
    {
        if (Editor.SyntaxHighlighting is { } definition)
        {
            HighlightingTheme.Apply(definition, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
            Editor.TextArea.TextView.Redraw();
        }
    }

    private void ShowProfile(ConnectionProfile profile)
    {
        NameBox.Text = profile.Name;
        EndpointBox.Text = profile.QueryEndpoint.AbsoluteUri;
        UpdateEndpointBox.Text = profile.UpdateEndpoint?.AbsoluteUri;
    }

    /// <summary>Reads the endpoint boxes into a profile; <see langword="null"/> when the query endpoint is not a URL.</summary>
    private ConnectionProfile? ReadProfile(string name)
    {
        if (!Uri.TryCreate(EndpointBox.Text, UriKind.Absolute, out var query))
        {
            return null;
        }

        Uri? update = Uri.TryCreate(UpdateEndpointBox.Text, UriKind.Absolute, out var parsed) ? parsed : null;
        return model.Profile with { Name = name, QueryEndpoint = query, UpdateEndpoint = update };
    }

    private void SaveProfile()
    {
        var name = NameBox.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            StatusText.Text = "Give the connection a name first.";
            return;
        }

        if (ReadProfile(name) is not { } profile)
        {
            StatusText.Text = "The query endpoint is not a valid URL.";
            return;
        }

        model.SaveProfile(profile);
        ShowTab();
        StatusText.Text = "Saved connection " + name + ".";
    }

    private void ShowResult(WorkbenchResult? result)
    {
        ResultsGrid.Columns.Clear();
        CopyCsvButton.IsEnabled = result is { Kind: WorkbenchResultKind.Table };
        if (result is null || result.Kind != WorkbenchResultKind.Table)
        {
            ResultsGrid.ItemsSource = null;
            return;
        }

        for (var i = 0; i < result.Columns.Count; i++)
        {
            ResultsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = result.Columns[i],
                Binding = new Binding($"[{i}]"),
            });
        }

        ResultsGrid.ItemsSource = result.Rows;
    }
}
