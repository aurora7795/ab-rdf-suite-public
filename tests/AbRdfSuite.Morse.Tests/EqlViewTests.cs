using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class EqlViewTests(HeadlessFixture ui)
{
    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(done(), "Timed out waiting for the run to finish.");
    }

    private static (EqlView View, Window Window, EqlConsoleViewModel Model) Show(InMemoryStoreConnector store)
    {
        var model = new EqlConsoleViewModel(new EqlConsole(store, "http://example.org/ont#"));
        var view = new EqlView { DataContext = model };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        return (view, window, model);
    }

    private static void Click(Control view, string name) =>
        view.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task Run_executes_the_script_and_shows_a_table_and_the_generated_sparql() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, model) = Show(store);
        var editor = view.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        editor.Text = "CREATE ENTITY_TYPE Person (name STRING, age INTEGER);\nCREATE ENTITY Person (name 'Ann', age 40);\nSELECT name, age FROM Person;";

        Click(view, "RunButton");
        await WaitAsync(() => !model.IsRunning && model.Outcomes.Count == 3);

        var grid = view.FindControl<DataGrid>("ResultsGrid")!;
        Assert.Equal(["name", "age"], grid.Columns.Select(c => c.Header?.ToString()));
        Assert.Single((IReadOnlyCollection<object>)grid.ItemsSource!);
        Assert.Contains("SELECT", view.FindControl<TextBox>("SparqlText")!.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, view.FindControl<ListBox>("OutcomeList")!.ItemCount);

        view.FindControl<ListBox>("OutcomeList")!.SelectedIndex = 0;
        Assert.Equal("Person added", view.FindControl<TextBox>("MessageText")!.Text);
        Assert.True(view.FindControl<ScrollViewer>("MessageScroll")!.IsVisible);
        Assert.False(view.FindControl<DataGrid>("ResultsGrid")!.IsVisible);
    });

    [Fact]
    public Task A_syntax_error_is_listed_as_a_problem_and_selecting_it_moves_the_caret() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, model) = Show(store);
        var editor = view.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        editor.Text = "LIST ALL_ENTITY_TYPES;\nCREATE ENTITY_TYPE Person (name BLOB);";

        Click(view, "RunButton");
        await WaitAsync(() => !model.IsRunning && model.Outcomes.Count == 2);

        var problems = view.FindControl<ListBox>("ProblemList")!;
        Assert.Equal(1, problems.ItemCount);
        problems.SelectedIndex = 0;
        var caret = editor.Document.GetLocation(editor.CaretOffset);
        Assert.Equal(2, caret.Line);
        Assert.Equal(33, caret.Column);
        Assert.StartsWith("Stopped at an error", view.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
    });

    [Fact]
    public Task Check_syntax_lists_problems_without_running() => ui.Run(() =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, model) = Show(store);
        view.FindControl<AvaloniaEdit.TextEditor>("Editor")!.Text = "FROBNICATE x;";

        Click(view, "CheckButton");

        Assert.Single(model.Problems);
        Assert.Empty(model.Outcomes);
        Assert.Equal(0, store.TripleCount);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_editor_highlights_eql_keywords() => ui.Run(() =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, _) = Show(store);
        var definition = view.FindControl<AvaloniaEdit.TextEditor>("Editor")!.SyntaxHighlighting!;
        Assert.Equal("Eql", definition.Name);
        Assert.NotNull(definition.GetNamedColor("Keyword"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Connecting_fills_the_eql_tab_and_disconnecting_clears_it() => ui.Run(async () =>
    {
        using var handler = new AskHandler();
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        Assert.Null(window.Model.Eql);

        await window.Model.ConnectAsync();
        Assert.NotNull(window.Model.Eql);

        window.Model.Disconnect();
        Assert.Null(window.Model.Eql);
    });

    [Fact]
    public Task A_network_search_is_drawn_as_a_graph_that_can_be_filtered_and_selected() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, model) = Show(store);
        var editor = view.FindControl<AvaloniaEdit.TextEditor>("Editor")!;
        editor.Text = "CREATE ENTITY_TYPE Person (name STRING);\nCREATE ENTITY_TYPE Company (name STRING);\nCREATE DIRECTIONAL_LINK_TYPE worksfor LINKFROM Person, LINKTO Company;\nCREATE ENTITY Person (name 'Ann');\nCREATE ENTITY Company (name 'Acme');";
        Click(view, "RunButton");
        await WaitAsync(() => !model.IsRunning && model.Outcomes.Count == 5);
        var ids = model.Outcomes.Skip(3).Select(o => o.Message.Split('(', ')')[1]).ToList();
        editor.Text = $"CREATE LINK worksfor LINKFROM {ids[0]}, LINKTO {ids[1]};\nSELECT NETWORK IN http://example.org/ont# FROM Person p, Company c WHERE * LINKFROM DIRECTIONAL_LINK p TO c = worksfor;";
        Click(view, "RunButton");
        await WaitAsync(() => !model.IsRunning && model.Outcomes.Count == 2);

        Assert.NotNull(model.Graph);
        var tabs = view.GetVisualDescendants().OfType<TabControl>().Single();
        tabs.SelectedItem = tabs.Items.Cast<TabItem>().Single(t => (string?)t.Header == "Graph");
        await WaitAsync(() => view.GetVisualDescendants().OfType<GraphView>().Any());
        var graph = view.GetVisualDescendants().OfType<GraphView>().Single();
        var surface = graph.FindControl<Canvas>("Surface")!;
        Assert.Equal(2, surface.Children.OfType<Border>().Count());
        Assert.Contains("2 of 2", graph.FindControl<TextBlock>("CountText")!.Text, StringComparison.Ordinal);
        Assert.Single(graph.FindControl<ItemsControl>("FilterList")!.Items);

        model.Graph!.LinkTypes[0].IsEnabled = false;
        Assert.Empty(surface.Children.OfType<Polyline>());
        model.Graph.Select(model.Graph.Drawing.Nodes[0].Id);
        Assert.Single(surface.Children.OfType<Border>(), b => b.BorderThickness.Left == 3);
    });

    private sealed class AskHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"head\":{},\"boolean\":true}", System.Text.Encoding.UTF8, "application/sparql-results+json"),
            });
    }
}
