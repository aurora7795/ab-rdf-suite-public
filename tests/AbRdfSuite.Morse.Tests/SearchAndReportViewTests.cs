using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class SearchAndReportViewTests(HeadlessFixture ui)
{
    private const string Ns = "http://example.org/ont#";

    private static async Task<(InMemoryStoreConnector Store, EntityCanvasViewModel Canvas)> SeedAsync()
    {
        var store = new InMemoryStoreConnector();
        var editor = new SchemaEditor(store, Ns);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        await editor.CreateEntityTypeAsync("Car", string.Empty, [new AttributeDraft(string.Empty, "make", "string")]);
        await editor.CreateLinkTypeAsync("owns", true, ["Person"], ["Car"]);
        var canvas = new EntityCanvasViewModel(store, Ns);
        await canvas.RefreshAsync();
        foreach (var (type, field, value) in new[] { ("Person", "name", "Ann"), ("Car", "make", "Mini") })
        {
            var form = new EntityFormViewModel(canvas.Palette.Single(t => t.Name == type));
            form.Fields.Single(f => f.Name == field).Text = value;
            Assert.True(await canvas.AddEntityAsync(form), canvas.Status);
        }

        Assert.True(await canvas.LinkAsync(canvas.Nodes[0], canvas.Nodes[1], canvas.LinkTypes.Single()), canvas.Status);
        return (store, canvas);
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public Task The_search_tab_searches_and_shows_the_eql_and_the_graph() => ui.Run(async () =>
    {
        var (store, _) = await SeedAsync();
        using var _store = store;
        var model = new SearchBuilderViewModel(store, Ns);
        var view = new SearchView { DataContext = model };
        var window = new Window { Content = view, Width = 1200, Height = 700 };
        window.Show();
        await WaitAsync(() => model.EntityTypes.Count > 0);
        view.FindControl<Button>("AddEntityButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        view.FindControl<Button>("AddEntityButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        view.FindControl<Button>("AddLinkButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        model.Entities[0].EntityType = "Person";
        model.Entities[1].EntityType = "Car";
        model.Links[0].LinkType = "owns";

        view.FindControl<Button>("SearchButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => model.Networks.Count > 0);

        Assert.Equal("1 network(s) found.", model.Status);
        Assert.Contains("SELECT NETWORK", view.FindControl<TextBox>("EqlBox")!.Text, StringComparison.Ordinal);
        Assert.NotNull(model.Graph);
    });

    [Fact]
    public Task The_search_tab_in_table_mode_fills_a_grid_and_adds_the_selected_rows_to_the_canvas() => ui.Run(async () =>
    {
        var (store, canvas) = await SeedAsync();
        using var _store = store;
        canvas.Clear();
        var model = new SearchBuilderViewModel(store, Ns, canvas.AddNetworksAsync);
        var view = new SearchView { DataContext = model };
        var window = new Window { Content = view, Width = 1200, Height = 700 };
        window.Show();
        await WaitAsync(() => model.EntityTypes.Count > 0);
        Assert.False(view.Grid.IsVisible);
        view.FindControl<ToggleButton>("TableModeButton")!.IsChecked = true;
        Assert.True(model.IsTable);
        Assert.True(view.Grid.IsVisible);
        view.FindControl<Button>("AddEntityButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        model.Entities[0].EntityType = "Person";

        view.FindControl<Button>("SearchButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => model.Table is not null);

        Assert.Equal("1 row(s) found.", model.Status);
        Assert.Equal("SELECT * FROM Person;", view.FindControl<TextBox>("EqlBox")!.Text);
        Assert.Equal(model.Table!.Columns.Count, view.Grid.Columns.Count);
        view.Grid.SelectedItems.Add(model.Table.Rows[0]);
        view.FindControl<Button>("AddToCanvasButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => canvas.Nodes.Count > 0);
        Assert.Equal(["Ann"], canvas.Nodes.Select(n => n.Label));
    });

    [Fact]
    public Task The_reports_tab_lists_what_the_selected_entity_owns() => ui.Run(async () =>
    {
        var (store, canvas) = await SeedAsync();
        using var _store = store;
        var model = new ReportViewModel(store, canvas);
        var view = new ReportView { DataContext = model };
        var window = new Window { Content = view, Width = 1000, Height = 600 };
        window.Show();
        canvas.Select(canvas.Nodes[0]);

        view.FindControl<Button>("OwnsButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => model.Rows.Count > 0);

        Assert.Equal(["Mini"], model.Rows.Select(r => r.Label));
        Assert.Equal(["Mini"], view.FindControl<ListBox>("RowList")!.Items.Cast<ReportRow>().Select(r => r.Label));
    });

    [Fact]
    public Task The_main_window_has_the_tabs_and_fills_them_once_connected_to_a_file_with_a_namespace() => ui.Run(async () =>
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "abrdf-tabs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var window = new MainWindow(new InMemoryCredentialStore(), null, null);
            window.Show();
            window.Model.New();
            window.Model.UseFile(System.IO.Path.Combine(folder, "s.nq"));
            window.Model.AriadneNamespace = Ns;
            window.Model.ImageStore = new TypeImageStore(System.IO.Path.Combine(folder, "images"));
            await window.Model.ConnectAsync();

            Assert.True(window.Model.IsConnected, window.Model.Status);
            Assert.Equal(["Overview", "Canvas", "Search", "Reports", "EQL", "Types"], window.FindControl<TabControl>("Tabs")!.Items.Cast<DocumentTab>().Select(t => t.Title));
            Assert.NotNull(window.Model.Search);
            Assert.NotNull(window.Model.Reports);
            window.Model.Disconnect();
            Assert.Null(window.Model.Search);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task The_demo_connection_opens_the_sample_view_with_every_tab_filled() => ui.Run(async () =>
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "abrdf-demowin-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var samples = new DirectoryInfo(AppContext.BaseDirectory);
            while (!Directory.Exists(System.IO.Path.Combine(samples.FullName, "samples")))
            {
                samples = samples.Parent!;
            }

            var window = new MainWindow(new InMemoryCredentialStore(), null, new WorkspaceStore(System.IO.Path.Combine(folder, "workspace.json")));
            window.Show();
            window.Model.New();
            window.Model.Recents = new RecentFiles(System.IO.Path.Combine(folder, "recent.json"));
            window.Model.ImageStore = new TypeImageStore(System.IO.Path.Combine(folder, "images"));
            Assert.True(window.Model.UseDemo(System.IO.Path.Combine(samples.FullName, "samples"), System.IO.Path.Combine(folder, "demo")), window.Model.Status);
            await window.Model.ConnectAsync();
            Assert.True(window.Model.IsConnected, window.Model.Status);

            Assert.Equal(15, window.Model.Canvas!.Nodes.Count);
            var canvasView = new CanvasView { DataContext = window.Model.Canvas };
            var host = new Window { Content = canvasView, Width = 1200, Height = 800 };
            host.Show();
            Assert.Equal("demo.morseview.json", canvasView.FindControl<ComboBox>("RecentBox")!.Items.Cast<RecentView>().Single().Name);
            await window.Model.Canvas!.OpenViewAsync(window.Model.Recents.Items[0]);
            Assert.Equal(15, canvasView.Drawing.Children.OfType<Border>().Count());
            Assert.Equal(21, window.Model.Canvas.Edges.Count);
            window.Model.Disconnect();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task The_pattern_canvas_gets_most_of_the_height_and_its_hint_is_centred() => ui.Run(async () =>
    {
        var (store, _) = await SeedAsync();
        using var _store = store;
        var model = new SearchBuilderViewModel(store, Ns);
        var view = new SearchView { DataContext = model };
        var window = new Window { Content = view, Width = 1300, Height = 800 };
        window.Show();
        await WaitAsync(() => model.EntityTypes.Count > 0);
        window.UpdateLayout();
        var pattern = view.GetVisualDescendants().OfType<PatternView>().Single();
        var form = view.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.GetVisualDescendants().Any(v => v is ItemsControl { Name: "EntityList" }));

        Assert.True(pattern.Bounds.Height >= 3 * form.Bounds.Height, $"canvas {pattern.Bounds.Height}, form {form.Bounds.Height}");

        var scroller = pattern.FindControl<ScrollViewer>("Scroller")!;
        var hint = pattern.FindControl<TextBlock>("EmptyHint")!;
        var hintMiddle = Avalonia.VisualExtensions.TranslatePoint(hint, new Avalonia.Point(0, hint.Bounds.Height / 2), scroller)!.Value.Y;
        Assert.InRange(hintMiddle, scroller.Bounds.Height * 0.3, scroller.Bounds.Height * 0.7);
    });

    [Fact]
    public Task A_search_is_drawn_with_dropped_types_and_a_mouse_drawn_arrow_and_then_run() => ui.Run(async () =>
    {
        var (store, _) = await SeedAsync();
        using var _store = store;
        var model = new SearchBuilderViewModel(store, Ns);
        var view = new SearchView { DataContext = model };
        var window = new Window { Content = view, Width = 1300, Height = 800 };
        window.Show();
        await WaitAsync(() => model.EntityTypes.Count > 0);
        var pattern = view.GetVisualDescendants().OfType<PatternView>().Single();
        Assert.Equal(["Any type", "Car", "Person"], pattern.FindControl<ListBox>("TypeList")!.Items.Cast<PaletteEntry>().Select(p => p.Caption).Order());
        Assert.True(pattern.FindControl<TextBlock>("EmptyHint")!.IsVisible);

        pattern.Drop("Person", 120, 80);
        pattern.Drop("Car", 420, 80);
        window.UpdateLayout();
        Assert.Equal(["Person", "Car"], model.Entities.Select(e => e.EntityType));
        Assert.False(pattern.FindControl<TextBlock>("EmptyHint")!.IsVisible);
        var surface = pattern.FindControl<Canvas>("Surface")!;
        Assert.Equal(2, surface.Children.OfType<Border>().Count());

        // Drag the Car box down with the mouse.
        Avalonia.Point At(double x, double y) => Avalonia.VisualExtensions.TranslatePoint(surface, new Avalonia.Point(x, y), window)!.Value;
        window.MouseDown(At(420, 80), Avalonia.Input.MouseButton.Left);
        window.MouseMove(At(420, 140));
        window.MouseUp(At(420, 140), Avalonia.Input.MouseButton.Left);
        Assert.Equal(140, model.Entities[1].Y, 1);

        // Switch to link mode and draw an arrow from Person to Car.
        pattern.FindControl<ToggleButton>("LinkModeButton")!.IsChecked = true;
        window.MouseDown(At(120, 80), Avalonia.Input.MouseButton.Left);
        window.MouseMove(At(420, 140));
        window.MouseUp(At(420, 140), Avalonia.Input.MouseButton.Left);
        var link = Assert.Single(model.Links);
        Assert.Equal(("a", "b"), (link.From, link.To));
        link.LinkType = "owns";

        view.FindControl<Button>("SearchButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => model.Networks.Count > 0);
        Assert.Equal("1 network(s) found.", model.Status);
        Assert.Contains("DIRECTIONAL_LINK a TO b = owns", model.Eql, StringComparison.Ordinal);

        // Delete key removes the selected arrow.
        model.SelectedLink = link;
        Assert.True(model.RemoveSelected());
        Assert.Empty(model.Links);
    });

    [Fact]
    public Task New_tabs_show_their_own_view_and_the_close_button_removes_them() => ui.Run(async () =>
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "abrdf-newtab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var window = new MainWindow(new InMemoryCredentialStore(), null, null, null, new LayoutStore(System.IO.Path.Combine(folder, "layout.json")));
            window.Show();
            window.Model.New();
            window.Model.UseFile(System.IO.Path.Combine(folder, "s.nq"));
            window.Model.AriadneNamespace = Ns;
            window.Model.ImageStore = new TypeImageStore(System.IO.Path.Combine(folder, "images"));
            await window.Model.ConnectAsync();
            var tabs = window.FindControl<TabControl>("Tabs")!;

            var tab = window.Model.OpenDocument(DocumentKind.Search)!;
            window.UpdateLayout();
            Assert.Equal(7, tabs.ItemCount);
            Assert.Same(tab, tabs.SelectedItem);
            Assert.Equal("Search 2", tab.Title);
            var shown = window.GetVisualDescendants().OfType<SearchView>().Single();
            Assert.Same(tab.Content, shown.DataContext);

            var close = window.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string == "×").ToList();
            Assert.Equal(7, close.Count);
            close[^1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal(6, tabs.ItemCount);
            Assert.DoesNotContain(tab, window.Model.Documents);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });
}
