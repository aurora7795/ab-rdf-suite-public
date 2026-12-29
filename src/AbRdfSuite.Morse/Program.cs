using Avalonia;

namespace AbRdfSuite.Morse;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().With(X11Options());

    /// <summary>Gets the X11 options: tool tips and menus are drawn inside the window instead of in windows of their own, which some Linux compositors (for example Hyprland with blur) draw at the wrong size.</summary>
    /// <returns>The options.</returns>
    internal static X11PlatformOptions X11Options() => new() { OverlayPopups = true };
}
