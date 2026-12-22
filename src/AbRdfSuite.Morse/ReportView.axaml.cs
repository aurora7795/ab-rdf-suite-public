using AbRdfSuite.AppCore;
using Avalonia.Controls;

namespace AbRdfSuite.Morse;

/// <summary>The Reports tab: what the entity selected on the canvas owns, and who owns it.</summary>
public sealed partial class ReportView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="ReportView"/> class.</summary>
    public ReportView()
    {
        InitializeComponent();
        OwnsButton.Click += async (_, _) => await RunAsync(ReportKind.Owns);
        OwnedByButton.Click += async (_, _) => await RunAsync(ReportKind.OwnedBy);
        AddToCanvasButton.Click += async (_, _) =>
        {
            if (DataContext is ReportViewModel model)
            {
                await model.AddToCanvasAsync();
            }
        };
    }

    private async Task RunAsync(ReportKind kind)
    {
        if (DataContext is ReportViewModel model)
        {
            await model.RunAsync(kind);
        }
    }
}
