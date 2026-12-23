using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace AbRdfSuite.RobinSparql;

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
            desktop.MainWindow = new MainWindow();
            desktop.MainWindow.Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AbRdfSuite.RobinSparql/Assets/icon.png")));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
