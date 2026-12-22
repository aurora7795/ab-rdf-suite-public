using System.Diagnostics.CodeAnalysis;
using AbRdfSuite.AppCore;
using Avalonia.Controls;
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
        : this(new ChainedCredentialStore(new EnvironmentCredentialStore(), new InMemoryCredentialStore()), null, new WorkspaceStore(WorkspaceStore.DefaultPath()))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class with its own wiring; tests use this.</summary>
    /// <param name="credentials">Where passwords are kept.</param>
    /// <param name="handler">An HTTP handler for the connections, or <see langword="null"/> for the real network.</param>
    /// <param name="store">Where profiles are kept, or <see langword="null"/> for memory only.</param>
    internal MainWindow(ICredentialStore credentials, HttpMessageHandler? handler, WorkspaceStore? store)
    {
        InitializeComponent();
        model = new ShellViewModel(credentials, new ConnectionFactory(credentials, handler), store);
        DataContext = model;

        NewButton.Click += (_, _) => model.New();
        DeleteButton.Click += (_, _) => model.Delete();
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
        NewFileButton.Click += async (_, _) =>
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Create a file to use as the store", SuggestedFileName = "store.nq", DefaultExtension = "nq" });
            if (file?.TryGetLocalPath() is { } path)
            {
                model.UseFile(path);
            }
        };
        DisconnectButton.Click += (_, _) => model.Disconnect();
        Closed += (_, _) => model.Dispose();
    }

    /// <summary>Gets the view-model, so tests can drive the window.</summary>
    internal ShellViewModel Model => model;
}
