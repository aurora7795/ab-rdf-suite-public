using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace AbRdfSuite.Morse;

/// <summary>The application: creates the main window.</summary>
public sealed class App : Application
{
    /// <inheritdoc/>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AbRdfSuite.AppCore.EntityPalette.UseStore(AbRdfSuite.AppCore.TypeColourStore.Default());
            CanvasView.PaneStore = AbRdfSuite.AppCore.PaneStateStore.Default();
            desktop.MainWindow = new MainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
