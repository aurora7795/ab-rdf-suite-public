using AbRdfSuite.AppCore;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AbRdfSuite.Morse;

/// <summary>The Search tab: a form for a network search, the EQL it makes, and the networks found drawn as a graph.</summary>
public sealed partial class SearchView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="SearchView"/> class.</summary>
    public SearchView()
    {
        InitializeComponent();
        AddEntityButton.Click += (_, _) => Model?.AddEntity();
        AddLinkButton.Click += (_, _) => Model?.AddLink();
        SearchButton.Click += async (_, _) =>
        {
            if (Model is not null)
            {
                await Model.SearchAsync();
            }
        };
        AddToCanvasButton.Click += async (_, _) =>
        {
            if (Model is not null)
            {
                await Model.AddToCanvasAsync();
            }
        };
        DataContextChanged += async (_, _) =>
        {
            if (Model is not null)
            {
                await Model.RefreshAsync();
            }
        };
    }

    private SearchBuilderViewModel? Model => DataContext as SearchBuilderViewModel;

    private void OnAddCondition(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SearchEntityRow row)
        {
            row.AddCondition();
        }
    }

    private void OnRemoveEntity(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SearchEntityRow row)
        {
            Model?.RemoveEntity(row);
        }
    }

    private void OnRemoveLink(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SearchLinkRow row)
        {
            Model?.RemoveLink(row);
        }
    }
}
