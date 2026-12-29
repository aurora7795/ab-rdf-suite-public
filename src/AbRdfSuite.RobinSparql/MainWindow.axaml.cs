using System.Net.Http;
using System.Xml;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ui;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input.Platform;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace AbRdfSuite.RobinSparql;

/// <summary>The workbench window. It only moves data between controls and <see cref="WorkbenchViewModel"/>.</summary>
public sealed partial class MainWindow : Window
{

    private readonly WorkbenchViewModel model;
    private readonly ICredentialStore credentials;
    private readonly WorkbenchPool? pool;
    private readonly Dictionary<EditorTabViewModel, TextDocument> documents = [];
    private bool showingTab;
    private ResultView? currentView;
    private CompletionWindow? completion;

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    public MainWindow()
        : this(
            OsCredentialStores.CreateDefaultChain(),
            new WorkspaceStore(WorkspaceStore.DefaultPath()),
            new TabsStore(TabsStore.DefaultPath()),
            new SettingsStore(SettingsStore.DefaultPath()),
            new RunHistoryStore(RunHistoryStore.DefaultPath()))
    {
    }

    private MainWindow(ICredentialStore credentials, WorkspaceStore store, TabsStore tabsStore, SettingsStore settingsStore, RunHistoryStore runStore)
        : this(new WorkbenchPool(new ConnectionFactory(credentials, fileQueriesSeeNamedGraphs: true)), credentials, store, tabsStore, settingsStore, runStore)
    {
    }

    private MainWindow(WorkbenchPool pool, ICredentialStore credentials, WorkspaceStore store, TabsStore tabsStore, SettingsStore settingsStore, RunHistoryStore runStore)
        : this(pool.Get, store, tabsStore, settingsStore, credentials, pool, runStore)
    {
    }

    /// <summary>Gets or sets what shows the confirmation; tests set it, because a real modal dialog blocks the test host.</summary>
    internal Func<Window, Task<bool>>? DialogRunner { get; set; }

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class with its own way to reach a store; tests use this.</summary>
    /// <param name="workbenchFactory">Makes a workbench for a connection profile.</param>
    /// <param name="store">Where connections and history are kept; <see langword="null"/> keeps them in memory.</param>
    /// <param name="tabsStore">Where the open tabs are kept; <see langword="null"/> keeps none.</param>
    /// <param name="settingsStore">Where the settings shared with Morse are kept; <see langword="null"/> uses the defaults.</param>
    /// <param name="credentials">Where passwords are kept; <see langword="null"/> keeps them in memory.</param>
    /// <param name="runStore">Where the runs shown in the history window are kept; <see langword="null"/> keeps them in memory.</param>
    /// <param name="pool">The pool behind <paramref name="workbenchFactory"/>, reset when a connection or its password changes and disposed on close; <see langword="null"/> when the factory needs none.</param>
    internal MainWindow(Func<ConnectionProfile, QueryWorkbench> workbenchFactory, WorkspaceStore? store = null, TabsStore? tabsStore = null, SettingsStore? settingsStore = null, ICredentialStore? credentials = null, WorkbenchPool? pool = null, RunHistoryStore? runStore = null)
    {
        this.credentials = credentials ?? new InMemoryCredentialStore();
        this.pool = pool;
        InitializeComponent();
        var settings = settingsStore?.Load() ?? AppSettings.Default;
        FontSize = settings.FontSize;
        if (settings.Theme != "System" && Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = settings.Theme == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        }

        model = new WorkbenchViewModel(workbenchFactory, ConnectionProfile.LocalFuseki, store, tabsStore, runStore) { HistorySize = settings.HistorySize };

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
        Opened += (_, _) => ApplyHighlightingTheme();

        ProfileBox.SelectionChanged += (_, _) =>
        {
            UpdateChip();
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
        HistoryButton.Click += (_, _) => ShowHistory();
        OpenFileButton.Click += async (_, _) => await PickAndOpenAsync();
        SaveFileButton.Click += async (_, _) => await PickAndSaveAsync();
        ImportRdfButton.Click += async (_, _) => await PickAndImportRdfAsync();
        ExportRdfButton.Click += async (_, _) => await PickAndExportRdfAsync();
        RunButton.Click += async (_, _) => await RunAsync();
        CancelButton.Click += (_, _) => model.Cancel();
        SaveButton.Click += (_, _) => SaveProfile();
        DeleteButton.Click += async (_, _) =>
        {
            var deleted = model.Profile;

            // The last connection cannot be deleted, so there is nothing to ask about.
            if (model.Profiles.Count > 1)
            {
                var password = deleted.CredentialKey is null ? string.Empty : " and its saved password";
                var dialog = new ConfirmDialog($"Delete the connection {deleted.Name}{password}? The data in the store is not touched.", "Delete");
                var confirmed = DialogRunner is { } runner ? await runner(dialog) : await dialog.ShowDialog<bool>(this);
                if (!confirmed)
                {
                    return;
                }
            }

            if (model.DeleteProfile(deleted.Name))
            {
                if (deleted.CredentialKey is { } key)
                {
                    this.credentials.RemoveSecret(key);
                }

                pool?.Reset();
                ShowTab();
            }
        };
        Closed += (_, _) => pool?.Dispose();
        CopyCsvButton.Click += async (_, _) =>
        {
            if (model.Result is { Kind: WorkbenchResultKind.Table or WorkbenchResultKind.Graph } table && Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(ResultExport.ToCsv(table));
                StatusText.Text = "Copied " + table.Rows.Count + " row(s) as CSV.";
            }
        };
        ResultTabs.ItemTemplate = new FuncDataTemplate<ResultView>((view, _) => new TextBlock { Text = view?.Name });
        ResultTabs.SelectionChanged += (_, _) =>
        {
            if (ResultTabs.SelectedItem is ResultView view)
            {
                currentView = view;
                ShowView();
            }
        };
        CommentButton.Click += (_, _) => ChangeComment(comment: true);
        UncommentButton.Click += (_, _) => ChangeComment(comment: false);
        Editor.KeyDown += OnEditorKeyDown;
        Editor.TextArea.TextEntered += (_, e) =>
        {
            if (e.Text is "?" or "$" or "<")
            {
                ShowCompletion(force: false);
            }
        };
        ExportButton.Click += async (_, _) => await PickAndExportAsync();
    }

    /// <summary>Opens the history window, as the History button does. Tests use it to drive the window.</summary>
    /// <returns>The window that was opened.</returns>
    internal HistoryWindow ShowHistory()
    {
        var history = new HistoryWindow(model, run =>
        {
            model.UseConnectionOf(run);
            Editor.Text = run.Text;
            model.QueryText = run.Text;
            StatusText.Text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Opened the run of {run.RunAt.LocalDateTime:yyyy-MM-dd HH:mm} on {run.Connection}.");
        });
        history.Show(this);
        return history;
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
            var typedPassword = !string.IsNullOrEmpty(PasswordBox.Text);
            var note = StorePassword(model.Profile, edited);
            if (note.Length > 0)
            {
                StatusText.Text = note.TrimStart();
            }

            if (typedPassword)
            {
                pool?.Reset();
            }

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

    /// <summary>Comments or uncomments the selected lines of the editor, as the buttons and Ctrl+/ do. Public so tests can drive the window.</summary>
    /// <param name="comment"><see langword="true"/> to comment, <see langword="false"/> to uncomment, <see langword="null"/> to toggle.</param>
    internal void ChangeComment(bool? comment)
    {
        var start = Editor.SelectionLength > 0 ? Editor.SelectionStart : Editor.CaretOffset;
        var edit = EditorTools.ToggleComment(Editor.Text, start, Editor.SelectionLength, model.ActiveTab.Syntax, comment);
        if (edit is null)
        {
            StatusText.Text = model.ActiveTab.Syntax == "RdfJson" ? "RDF/JSON has no comments." : "Nothing to change.";
            return;
        }

        Editor.Document.Replace(edit.Offset, edit.RemoveLength, edit.Insert);
        Editor.Select(edit.SelectionStart, edit.SelectionLength);
    }

    /// <summary>Opens the completion popup at the caret, as Ctrl+Space and typing <c>?</c>, <c>$</c> or <c>&lt;</c> do.</summary>
    /// <param name="force">Offer words after one letter too.</param>
    /// <returns>The popup, or <see langword="null"/> when nothing fits.</returns>
    internal CompletionWindow? ShowCompletion(bool force)
    {
        completion?.Close();
        completion = null;
        var offer = EditorTools.Complete(Editor.Text, Editor.CaretOffset, model.ActiveTab.Syntax.StartsWith("Sparql", StringComparison.Ordinal), force);
        if (offer is null)
        {
            return null;
        }

        var popup = new CompletionWindow(Editor.TextArea) { StartOffset = offer.ReplaceStart, EndOffset = Editor.CaretOffset };
        foreach (var item in offer.Items)
        {
            popup.CompletionList.CompletionData.Add(new CompletionItem(item, item.EndsWith(':') ? EditorTools.PrefixDeclaration(item) : null));
        }

        popup.Closed += (_, _) => completion = null;
        completion = popup;
        popup.Show();
        return popup;
    }

    private void OnEditorKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        var shortcut = e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control) || e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta);
        if (shortcut && e.Key is Avalonia.Input.Key.Oem2 or Avalonia.Input.Key.Divide)
        {
            ChangeComment(comment: null);
            e.Handled = true;
        }
        else if (shortcut && e.Key == Avalonia.Input.Key.Space)
        {
            ShowCompletion(force: true);
            e.Handled = true;
        }
    }

    /// <summary>Writes the result in the view that is showing to a stream, as the Export button does. Public so tests can drive the window.</summary>
    /// <param name="destination">Where to write; it is not closed.</param>
    /// <returns>A task that completes when the text is written; the number of characters written is not reported.</returns>
    internal async Task ExportAsync(Stream destination)
    {
        if (model.Result is not { } result || currentView is not { } view)
        {
            return;
        }

        var writer = new StreamWriter(destination, new System.Text.UTF8Encoding(false), leaveOpen: true);
        await using (writer.ConfigureAwait(true))
        {
            await writer.WriteAsync(view.Render(result)).ConfigureAwait(true);
        }

        StatusText.Text = "Exported " + view.Name + ".";
    }

    /// <summary>Puts a file into the editor and picks its syntax from the extension. Public so tests can drive the window.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A task that completes when the text is shown.</returns>
    public async Task OpenQueryFileAsync(string path)
    {
        try
        {
            Editor.Text = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = "Could not open " + Path.GetFileName(path) + ": " + ex.Message;
            return;
        }

        model.QueryText = Editor.Text;
        if (QueryFiles.SyntaxOf(path) is { } syntax)
        {
            SyntaxBox.SelectedItem = syntax;
        }

        StatusText.Text = "Opened " + Path.GetFileName(path) + ".";
    }

    /// <summary>Writes the editor text to a file. Public so tests can drive the window.</summary>
    /// <param name="path">The file; it is replaced.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public async Task SaveQueryFileAsync(string path)
    {
        try
        {
            await File.WriteAllTextAsync(path, Editor.Text, new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = "Could not save " + Path.GetFileName(path) + ": " + ex.Message;
            return;
        }

        StatusText.Text = "Saved " + Path.GetFileName(path) + ".";
    }

    /// <summary>Reads an RDF file into the store of the active tab, into the graph named in the graph box. Public so tests can drive the window.</summary>
    /// <param name="path">The file (<c>.ttl</c>, <c>.nq</c> or <c>.jsonld</c>).</param>
    /// <returns>A task that completes when the import has finished.</returns>
    public async Task ImportRdfFileAsync(string path)
    {
        StatusText.Text = "Importing " + System.IO.Path.GetFileName(path) + "…";
        var outcome = await model.ImportRdfAsync(path, GraphBox.Text);
        StatusText.Text = outcome.Succeeded ? outcome.Message : "Error: " + outcome.Message;
    }

    /// <summary>Writes the data of the active tab's store to an RDF file, from the graph named in the graph box. Public so tests can drive the window.</summary>
    /// <param name="path">The file to write; its extension gives the syntax.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public async Task ExportRdfFileAsync(string path)
    {
        StatusText.Text = "Exporting…";
        var outcome = await model.ExportRdfAsync(path, GraphBox.Text);
        StatusText.Text = outcome.Succeeded ? outcome.Message : "Error: " + outcome.Message;
    }

    private async Task PickAndImportRdfAsync()
    {
        if (StorageProvider is not { CanOpen: true } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import an RDF file",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Turtle, N-Quads, JSON-LD") { Patterns = [.. RdfFileTransfer.Patterns] }],
        });
        if (files.Count == 1 && files[0].Path is { IsFile: true, LocalPath: { } path })
        {
            await ImportRdfFileAsync(path);
        }
    }

    private async Task PickAndExportRdfAsync()
    {
        if (StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Export the store as RDF",
            SuggestedFileName = "export.ttl",
            DefaultExtension = "ttl",
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Turtle, N-Quads, JSON-LD") { Patterns = [.. RdfFileTransfer.Patterns] }],
        });
        if (file?.Path is { IsFile: true, LocalPath: { } path })
        {
            await ExportRdfFileAsync(path);
        }
    }

    private async Task PickAndOpenAsync()
    {
        if (StorageProvider is not { CanOpen: true } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Open a query file",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Query and RDF files") { Patterns = [.. QueryFiles.OpenPatterns] }, Avalonia.Platform.Storage.FilePickerFileTypes.All],
        });
        if (files.Count == 1 && files[0].Path is { IsFile: true, LocalPath: { } path })
        {
            await OpenQueryFileAsync(path);
        }
    }

    private async Task PickAndSaveAsync()
    {
        if (StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        var extension = QueryFiles.ExtensionOf(SyntaxBox.SelectedItem as string ?? DefaultSyntax);
        var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Save the editor text",
            SuggestedFileName = "query" + extension,
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Query and RDF files") { Patterns = [.. QueryFiles.OpenPatterns] }],
        });
        if (file?.Path is { IsFile: true, LocalPath: { } path })
        {
            await SaveQueryFileAsync(path);
        }
    }

    private async Task PickAndExportAsync()
    {
        if (currentView is not { } view || StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Export results as " + view.Name,
            SuggestedFileName = "result." + view.Extension,
            DefaultExtension = view.Extension,
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType(view.Name) { Patterns = ["*." + view.Extension] }],
        });
        if (file is null)
        {
            return;
        }

        await SaveExportAsync(file.OpenWriteAsync);
    }

    /// <summary>Writes the current result to the stream that <paramref name="openWrite"/> opens, and reports a file that cannot be written in the status line.</summary>
    /// <param name="openWrite">Opens the destination for writing.</param>
    /// <returns>A task that completes when the export has finished or been reported as failed.</returns>
    internal async Task SaveExportAsync(Func<Task<Stream>> openWrite)
    {
        try
        {
            var stream = await openWrite();
            await using (stream.ConfigureAwait(true))
            {
                stream.SetLength(0);
                await ExportAsync(stream);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = "Could not export: " + ex.Message;
        }
    }

    private void ApplyHighlightingTheme()
    {
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        foreach (var name in SyntaxNames)
        {
            // Rule sets are shared between definitions, so every definition is adjusted, not only the one on screen.
            if (HighlightingManager.Instance.GetDefinition(name) is { } definition)
            {
                HighlightingTheme.Apply(definition, dark);
            }
        }

        ApplyHighlightingTheme(Editor);
        ApplyHighlightingTheme(ResultText);
    }

    private void UpdateChip()
    {
        if (ProfileBox.SelectedItem is ConnectionProfile profile)
        {
            ChipName.Text = profile.Name;
            ChipDetail.Text = ShellViewModel.DisplayEndpoint(profile.QueryEndpoint.IsFile ? profile.QueryEndpoint.LocalPath : profile.QueryEndpoint.AbsoluteUri);
        }
    }

    private void ApplyHighlightingTheme(AvaloniaEdit.TextEditor editor)
    {
        if (editor.SyntaxHighlighting is { } definition)
        {
            HighlightingTheme.Apply(definition, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
            if (this.TryFindResource("UiAccent", ActualThemeVariant, out var accent) && accent is Avalonia.Media.IBrush brush)
            {
                editor.TextArea.TextView.LinkTextForegroundBrush = brush;
            }

            editor.TextArea.TextView.Redraw();
        }
    }

    private void ShowProfile(ConnectionProfile profile)
    {
        UpdateChip();
        NameBox.Text = profile.Name;
        EndpointBox.Text = profile.QueryEndpoint.AbsoluteUri;
        UpdateEndpointBox.Text = profile.UpdateEndpoint?.AbsoluteUri;
        UserBox.Text = profile.Username;
        PasswordBox.Text = string.Empty;
    }

    /// <summary>Reads the endpoint boxes into a profile; <see langword="null"/> when the query endpoint is not a URL.</summary>
    private ConnectionProfile? ReadProfile(string name)
    {
        if (!Uri.TryCreate(EndpointBox.Text, UriKind.Absolute, out var query))
        {
            return null;
        }

        Uri? update = Uri.TryCreate(UpdateEndpointBox.Text, UriKind.Absolute, out var parsed) ? parsed : null;
        var user = UserBox.Text?.Trim() ?? string.Empty;
        var key = user.Length > 0 ? "robinsparql:" + name : null;
        return model.Profile with { Name = name, QueryEndpoint = query, UpdateEndpoint = update, Username = user.Length > 0 ? user : null, CredentialKey = key };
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

        var note = StorePassword(model.Profile, profile);
        model.SaveProfile(profile);
        pool?.Reset();
        ShowTab();
        StatusText.Text = "Saved connection " + name + "." + note;
    }

    /// <summary>Keeps the typed password in the credential store, or carries the old one over when a connection is renamed.</summary>
    /// <returns>A sentence for the status line when the password could not be kept, otherwise an empty string.</returns>
    private string StorePassword(ConnectionProfile previous, ConnectionProfile saved)
    {
        var typed = PasswordBox.Text ?? string.Empty;
        PasswordBox.Text = string.Empty;
        if (saved.CredentialKey is not { } key)
        {
            return string.Empty;
        }

        if (typed.Length == 0)
        {
            if (previous.CredentialKey is { } old && old != key && credentials.CanStore && credentials.GetSecret(old) is { } secret)
            {
                credentials.SetSecret(key, secret);
            }

            return string.Empty;
        }

        if (!credentials.CanStore)
        {
            return " The password was not saved: set " + EnvironmentCredentialStore.VariableName(key) + " in the environment.";
        }

        credentials.SetSecret(key, typed);
        return string.Empty;
    }

    private void ShowResult(WorkbenchResult? result)
    {
        var views = ResultView.For(result);
        var previous = currentView;
        currentView = views.FirstOrDefault(v => previous is not null && v.Name == previous.Name) ?? (views.Count > 0 ? views[0] : null);
        ResultTabs.ItemsSource = views;
        ResultTabs.IsVisible = views.Count > 0;
        ResultTabs.SelectedItem = currentView;
        CopyCsvButton.IsEnabled = result is { Kind: WorkbenchResultKind.Table or WorkbenchResultKind.Graph };
        ExportButton.IsEnabled = views.Count > 0;
        ShowView();
    }

    private void ShowView()
    {
        var result = model.Result;
        ResultsGrid.Columns.Clear();
        ResultsGrid.ItemsSource = null;
        var asText = result is not null && currentView is { IsGrid: false };
        ResultsGrid.IsVisible = !asText;
        ResultText.IsVisible = asText;
        if (result is null)
        {
            return;
        }

        if (asText)
        {
            ResultText.SyntaxHighlighting = currentView!.Highlighting is { } name ? HighlightingManager.Instance.GetDefinition(name) : null;
            ApplyHighlightingTheme(ResultText);
            ResultText.Text = currentView.Render(result);
            return;
        }

        if (result.Kind is not (WorkbenchResultKind.Table or WorkbenchResultKind.Graph))
        {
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
