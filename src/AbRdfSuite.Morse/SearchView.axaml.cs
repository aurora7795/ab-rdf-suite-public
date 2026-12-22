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
            if (Model is { IsTable: true } table)
            {
                await table.AddRowsToCanvasAsync(SelectedRows());
            }
            else if (Model is not null)
            {
                await Model.AddToCanvasAsync();
            }
        };
        DataContextChanged += async (_, _) =>
        {
            ShowTable();
            if (Model is not null)
            {
                Model.PropertyChanged -= OnModelChanged;
                Model.PropertyChanged += OnModelChanged;
            }

            if (Model is not null)
            {
                await Model.RefreshAsync();
            }
        };
    }

    internal DataGrid Grid => TableGrid;

    private List<IReadOnlyList<string>> SelectedRows() => TableGrid.SelectedItems.OfType<IReadOnlyList<string>>().ToList();

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SearchBuilderViewModel.Table))
        {
            ShowTable();
        }
    }

    private void ShowTable()
    {
        TableGrid.Columns.Clear();
        TableGrid.ItemsSource = null;
        if (Model?.Table is not { } outcome)
        {
            return;
        }

        for (var i = 0; i < outcome.Columns.Count; i++)
        {
            TableGrid.Columns.Add(new DataGridTextColumn { Header = outcome.Columns[i], Binding = new Avalonia.Data.Binding($"[{i}]") });
        }

        TableGrid.ItemsSource = outcome.Rows;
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
