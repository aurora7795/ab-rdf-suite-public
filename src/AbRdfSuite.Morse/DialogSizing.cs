using Avalonia.Controls;

namespace AbRdfSuite.Morse;

/// <summary>Gives the code-built dialogs one predictable size: a fixed width, a height that fits, and never maximised.</summary>
internal static class DialogSizing
{
    /// <summary>Sizes a dialog explicitly and centres it on its owner.</summary>
    /// <param name="dialog">The dialog.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height; a body taller than this scrolls.</param>
    public static void Apply(Window dialog, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        dialog.WindowState = WindowState.Normal;
        dialog.SizeToContent = SizeToContent.Manual;
        dialog.CanResize = true;
        dialog.CanMinimize = false;
        dialog.CanMaximize = false;
        dialog.ShowInTaskbar = false;
        dialog.Width = width;
        dialog.Height = Math.Clamp(height, 160, 640);
        dialog.MinWidth = Math.Min(width, 320);
        dialog.MinHeight = 160;
        dialog.MaxHeight = 800;
        dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
    }
}
