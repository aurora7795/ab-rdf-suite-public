using AbRdfSuite.AppCore;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AbRdfSuite.Morse;

/// <summary>Shows the view that belongs to a <see cref="DocumentTab"/>, or says why there is none.</summary>
internal sealed class DocumentHost : ContentControl
{
    /// <summary>Initializes a new instance of the <see cref="DocumentHost"/> class.</summary>
    public DocumentHost()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        DataContextChanged += (_, _) => Content = Build(DataContext as DocumentTab);
    }

    private static Control? Build(DocumentTab? tab)
    {
        if (tab is null)
        {
            return null;
        }

        switch (tab.Content)
        {
            case ShellViewModel shell:
                return BuildOverview(shell);
            case EntityCanvasViewModel canvas:
                return new CanvasView { DataContext = canvas };
            case SearchBuilderViewModel search:
                return new SearchView { DataContext = search };
            case ReportViewModel reports:
                return new ReportView { DataContext = reports };
            case EqlConsoleViewModel eql:
                return new EqlView { DataContext = eql };
            case SchemaEditorViewModel types:
                return new TypesView { DataContext = types };
            case ChangeReviewViewModel changes:
                return new ChangeReviewView { DataContext = changes };
            default:
                return new TextBlock
                {
                    Margin = new Avalonia.Thickness(12),
                    Text = "Set an Ariadne namespace on the connection (for example http://example.org/ont#), or in Settings, to use the " + tab.Kind.ToString().ToLowerInvariant() + " tab.",
                };
        }
    }

    private static Border BuildOverview(ShellViewModel shell)
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock { Name = "ConnectedName", FontSize = 20, FontWeight = Avalonia.Media.FontWeight.SemiBold, Text = shell.Session?.Profile.Name });
        var detail = new TextBlock { Text = shell.ConnectionDetail, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        detail.Bind(TextBlock.ForegroundProperty, detail.GetResourceObservable("UiText2"));
        panel.Children.Add(detail);
        if (!string.IsNullOrWhiteSpace(shell.Session?.Profile.AriadneNamespace))
        {
            var ns = new TextBlock { Text = "Namespace  " + shell.Session!.Profile.AriadneNamespace };
            ns.Bind(TextBlock.ForegroundProperty, ns.GetResourceObservable("UiText2"));
            panel.Children.Add(ns);
        }

        var card = new Border { Padding = new Avalonia.Thickness(20), MaxWidth = 640, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, MinWidth = 320, CornerRadius = new Avalonia.CornerRadius(8), BorderThickness = new Avalonia.Thickness(1), Child = panel };
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("UiBg1"));
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("UiBorder"));
        var host = new Border { Padding = new Avalonia.Thickness(20), Child = card };
        return host;
    }
}
