using System.Diagnostics.CodeAnalysis;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ui;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using IoPath = System.IO.Path;

namespace AbRdfSuite.Morse;

/// <summary>The shell window: connection manager first, then the tabs for the open connection.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The view-model is disposed when the window closes.")]
public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel model;

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    public MainWindow()
        : this(new ChainedCredentialStore(new EnvironmentCredentialStore(), new InMemoryCredentialStore()), null, new WorkspaceStore(WorkspaceStore.DefaultPath()), new SettingsStore(SettingsStore.DefaultPath()), new LayoutStore(LayoutStore.DefaultPath()))
    {
    }

    /// <summary>Gets or sets what shows the confirmation; tests set it, because a real modal dialog blocks the test host.</summary>
    internal Func<Window, Task<bool>>? DialogRunner { get; set; }

    private async Task DeleteConnectionAsync()
    {
        // With nothing selected, or one connection left, Delete only explains itself, so there is nothing to ask about.
        if (model.Selected is { } current && model.Profiles.Count > 1)
        {
            var password = current.CredentialKey is null ? string.Empty : " and its saved password";
            var dialog = new ConfirmDialog($"Delete the connection {current.Name}{password}? The data in the store is not touched.", "Delete");
            var confirmed = DialogRunner is { } runner ? await runner(dialog) : await dialog.ShowDialog<bool>(this);
            if (!confirmed)
            {
                return;
            }
        }

        model.Delete();
    }

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class with its own wiring; tests use this.</summary>
    /// <param name="credentials">Where passwords are kept.</param>
    /// <param name="handler">An HTTP handler for the connections, or <see langword="null"/> for the real network.</param>
    /// <param name="store">Where profiles are kept, or <see langword="null"/> for memory only.</param>
    /// <param name="settingsStore">Where settings are kept, or <see langword="null"/> for memory only.</param>
    /// <param name="layoutStore">Where the open tabs are kept, or <see langword="null"/> to keep none.</param>
    internal MainWindow(ICredentialStore credentials, HttpMessageHandler? handler, WorkspaceStore? store, SettingsStore? settingsStore = null, LayoutStore? layoutStore = null)
    {
        InitializeComponent();
        model = new ShellViewModel(credentials, new ConnectionFactory(credentials, handler), store, settingsStore, layoutStore);
        DataContext = model;

        NewButton.Click += (_, _) => model.New();
        DeleteButton.Click += async (_, _) => await DeleteConnectionAsync();
        SaveButton.Click += (_, _) => model.Save();
        TestButton.Click += async (_, _) => await model.TestAsync();
        ConnectButton.Click += async (_, _) => await model.ConnectAsync();
        DemoButton.Click += (_, _) => model.UseDemo(
            IoPath.Combine(AppContext.BaseDirectory, "samples"),
            IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "demo"));
        OpenFileButton.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a file as the store", AllowMultiple = false });
            if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
            {
                model.UseFile(path);
            }
        };
        ImportRdfButton.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import an RDF file",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Turtle, N-Quads, JSON-LD") { Patterns = [.. RdfFileTransfer.Patterns] }],
            });
            if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
            {
                await ImportRdfFileAsync(path);
            }
        };
        NewFileButton.Click += async (_, _) =>
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Create a file to use as the store", SuggestedFileName = "store.nq", DefaultExtension = "nq" });
            if (file?.TryGetLocalPath() is { } path)
            {
                model.UseFile(path);
            }
        };
        Tabs.AddHandler(PointerMovedEvent, OnTabsMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tabs.AddHandler(PointerReleasedEvent, OnTabsReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Deactivated += (_, _) => draggedTab = null;
        DisconnectButton.Click += (_, _) => model.Disconnect();
        ConnectionChip.Click += (_, _) => model.ShowDocument(DocumentKind.Overview);
        foreach (var button in new[] { RailCanvas, RailSearch, RailReports, RailEql, RailTypes })
        {
            button.Click += OnRailClicked;
        }

        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ShellViewModel.ActiveDocument) or nameof(ShellViewModel.IsConnected))
            {
                UpdateRail();
            }
        };
        UpdateRail();
        UpdateWindowSizing();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.IsConnected))
            {
                UpdateWindowSizing();
            }
        };
        SettingsButton.Click += async (_, _) => await EditSettingsAsync();
        ManagerSettingsButton.Click += async (_, _) => await EditSettingsAsync();
        FontSize = model.Settings.FontSize;
        if (model.Settings.Theme != "System")
        {
            ApplySettings();
        }

        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.Settings))
            {
                ApplySettings();
            }
        };
        UpdateErrorCount();
        model.Log.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ActivityLog.ErrorCount))
            {
                UpdateErrorCount();
            }
        };
        model.Log.Visible.CollectionChanged += (_, _) =>
        {
            if (model.Log.Visible.Count > 0)
            {
                LogList.ScrollIntoView(model.Log.Visible[^1]);
            }
        };
        ClearLogButton.Click += (_, _) => model.Log.Clear();
        CopyLogButton.Click += async (_, _) =>
        {
            var lines = LogList.SelectedItems?.OfType<LogEntry>().Select(e => e.Line).ToList() ?? [];
            var text = lines.Count > 0 ? string.Join(Environment.NewLine, lines) : model.Log.ToText();
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
            }
        };
        Closed += (_, _) => model.Dispose();
    }

    /// <summary>Reads an RDF file into the connected store, into the graph in the graph box. Tests drive the window with this.</summary>
    /// <param name="path">The file (<c>.ttl</c>, <c>.nq</c> or <c>.jsonld</c>).</param>
    /// <returns>A task that completes when the import has finished.</returns>
    internal Task ImportRdfFileAsync(string path) => model.ImportFileAsync(path, ImportGraphBox.Text);

    private void OnRailClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind } && Enum.TryParse<DocumentKind>(kind, out var parsed))
        {
            model.ShowDocument(parsed);
        }
    }

    private const double ManagerWidth = 1000;
    private const double ManagerHeight = 640;

    /// <summary>The connection screen has a fixed window; the shell can be resized and maximised.</summary>
    private void UpdateWindowSizing()
    {
        if (model.IsConnected)
        {
            CanResize = true;
            return;
        }

        WindowState = WindowState.Normal;
        Width = ManagerWidth;
        Height = ManagerHeight;
        CanResize = false;
    }

    private void UpdateRail()
    {
        var active = model.ActiveDocument?.Kind;
        foreach (var button in new[] { RailCanvas, RailSearch, RailReports, RailEql, RailTypes })
        {
            button.Classes.Set("on", button.Tag is string kind && active is { } current && current.ToString() == kind);
        }
    }

    private static DocumentTab? TabOf(object? sender) => (sender as Control)?.DataContext as DocumentTab
        ?? ((sender as Control)?.Tag as DocumentTab)
        ?? ((sender as MenuItem)?.Parent as ContextMenu)?.PlacementTarget?.DataContext as DocumentTab;

    private void OnCloseTab(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TabOf(sender) is { } tab)
        {
            model.CloseDocument(tab);
        }

        e.Handled = true;
    }

    private void OnMoveLeft(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TabOf(sender) is { } tab)
        {
            model.MoveDocument(tab, -1);
        }
    }

    private void OnMoveRight(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TabOf(sender) is { } tab)
        {
            model.MoveDocument(tab, 1);
        }
    }

    private const double PopOutDistance = 40;

    private DocumentTab? draggedTab;

    private void OnPopOut(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TabOf(sender) is { } tab)
        {
            PopOut(tab);
        }
    }

    /// <summary>Takes a tab out of the strip into a window of its own.</summary>
    /// <param name="tab">The tab to take out.</param>
    /// <returns>The new window, or <see langword="null"/> when the tab was not in the strip.</returns>
    internal DocumentWindow? PopOut(DocumentTab tab)
    {
        if (!model.Detach(tab))
        {
            return null;
        }

        var window = new DocumentWindow(model, tab) { FontSize = FontSize };
        window.Show(this);
        return window;
    }

    private void OnTabHeaderPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        draggedTab = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source is not Button ? TabOf(sender) : null;
        if (draggedTab is not null)
        {
            // Hold the pointer so the release always arrives, even outside the tab strip.
            e.Pointer.Capture(Tabs);
        }
    }

    private void OnTabsReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (draggedTab is not null)
        {
            draggedTab = null;
            e.Pointer.Capture(null);
        }
    }

    private void OnTabsMoved(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        if (draggedTab is not { } tab)
        {
            return;
        }

        var at = e.GetPosition(Tabs);
        if (at.X < -PopOutDistance || at.Y < -PopOutDistance || at.X > Tabs.Bounds.Width + PopOutDistance || at.Y > Tabs.Bounds.Height + PopOutDistance)
        {
            // Dragged well clear of the strip: the tab becomes a window.
            draggedTab = null;
            e.Pointer.Capture(null);
            PopOut(tab);
            return;
        }

        if (Avalonia.VisualTree.VisualExtensions.GetVisualAt(Tabs, e.GetPosition(Tabs)) is { } hit
            && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<TabItem>(hit) is { DataContext: DocumentTab target }
            && !ReferenceEquals(target, tab))
        {
            model.MoveDocumentTo(tab, target);
        }
    }

    private void OnTabHeaderReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Middle && TabOf(sender) is { } tab)
        {
            model.CloseDocument(tab);
        }
    }

    private void OnNewDocument(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string kind } && Enum.TryParse<DocumentKind>(kind, out var parsed))
        {
            model.OpenDocument(parsed);
        }
    }

    /// <summary>Opens the settings dialog and applies what is chosen.</summary>
    /// <returns>A task that completes when the dialog closes.</returns>
    internal async Task EditSettingsAsync()
    {
        if (await new SettingsDialog(model.Settings).ShowDialog<AppSettings?>(this) is { } chosen)
        {
            model.ApplySettings(chosen);
        }
    }

    private void ApplySettings()
    {
        FontSize = model.Settings.FontSize;
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = model.Settings.Theme switch
            {
                "Light" => Avalonia.Styling.ThemeVariant.Light,
                "Dark" => Avalonia.Styling.ThemeVariant.Dark,
                _ => Avalonia.Styling.ThemeVariant.Default,
            };
        }
    }

    private void UpdateErrorCount()
    {
        var errors = model.Log.ErrorCount;
        ErrorCountText.Text = errors == 0 ? string.Empty : errors + (errors == 1 ? " error" : " errors");
        if (errors > 0)
        {
            LogPanel.IsExpanded = true;
        }
    }

    /// <summary>Gets the view-model, so tests can drive the window.</summary>
    internal ShellViewModel Model => model;
}
