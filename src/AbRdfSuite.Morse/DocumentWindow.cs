using AbRdfSuite.AppCore;
using Avalonia.Controls;

namespace AbRdfSuite.Morse;

/// <summary>A tab that has been taken out of the strip; closing the window puts the tab back.</summary>
public sealed class DocumentWindow : Window
{
    private readonly ShellViewModel model;
    private readonly DocumentTab tab;
    private bool disconnected;
    private bool redocking;

    /// <summary>Initializes a new instance of the <see cref="DocumentWindow"/> class.</summary>
    /// <param name="model">The shell the tab belongs to.</param>
    /// <param name="tab">The tab to show.</param>
    internal DocumentWindow(ShellViewModel model, DocumentTab tab)
    {
        this.model = model;
        this.tab = tab;
        Title = tab.Title;
        Width = 960;
        Height = 680;
        Content = new DocumentHost { DataContext = tab };
        model.Floating.CollectionChanged += (_, _) =>
        {
            if (!redocking && !model.Floating.Contains(tab))
            {
                // The connection closed while the window was open; the tab is gone, so the window goes too.
                disconnected = true;
                Close();
            }
        };
        Closed += (_, _) =>
        {
            if (!disconnected)
            {
                redocking = true;
                model.Redock(tab);
            }
        };
    }

    /// <summary>Gets the tab shown in this window.</summary>
    internal DocumentTab Tab => tab;
}
