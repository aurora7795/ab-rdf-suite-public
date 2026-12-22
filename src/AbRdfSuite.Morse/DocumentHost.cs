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
                return new StackPanel
                {
                    Margin = new Avalonia.Thickness(12),
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Name = "ConnectedName", FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold, Text = shell.Session?.Profile.Name },
                        new TextBlock { Text = shell.Session?.Profile.QueryEndpoint.ToString() },
                        new TextBlock { Text = shell.Session?.Profile.AriadneNamespace },
                    },
                };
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
            default:
                return new TextBlock
                {
                    Margin = new Avalonia.Thickness(12),
                    Text = "Set an Ariadne namespace on the connection (for example http://example.org/ont#), or in Settings, to use the " + tab.Kind.ToString().ToLowerInvariant() + " tab.",
                };
        }
    }
}
