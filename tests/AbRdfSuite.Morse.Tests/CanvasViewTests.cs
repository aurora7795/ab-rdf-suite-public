using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ui;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class CanvasViewTests(HeadlessFixture ui)
{
    private const string Ns = "http://example.org/ont#";

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    /// <summary>Finds a control by name in a dialog that is built in code and never shown (so it has no name scope).</summary>
    internal static T Named<T>(Window dialog, string name)
        where T : Control =>
        dialog.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    internal static Func<Window, Task<bool>> Fill(params (string Field, string Value)[] values) => dialog =>
    {
        var entity = (EntityDialog)dialog;
        foreach (var (field, value) in values)
        {
            Named<TextBox>(entity, "Field_" + field).Text = value;
        }

        Named<Button>(entity, "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return Task.FromResult(true);
    };

    internal static Func<Window, Task<bool>> ChooseFirst() => dialog =>
    {
        Named<Button>(dialog, "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return Task.FromResult(true);
    };

    internal static async Task<(CanvasView View, EntityCanvasViewModel Model, Window Window)> OpenAsync(AbRdfSuite.Ariadne.Connectors.IStoreConnector store, TypeImageStore? images = null)
    {
        var editor = new SchemaEditor(store, Ns);
        await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string"), new AttributeDraft(string.Empty, "age", "integer")]);
        await editor.CreateEntityTypeAsync("Company", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        await editor.CreateLinkTypeAsync("worksFor", true, ["Person"], ["Company"]);
        var model = new EntityCanvasViewModel(store, Ns, images);
        var view = new CanvasView { DataContext = model };
        var window = new Window { Content = view, Width = 1100, Height = 700 };
        window.Show();
        for (var i = 0; i < 300 && model.Palette.Count == 0; i++)
        {
            await Task.Delay(10);
        }

        return (view, model, window);
    }

    private static int Boxes(CanvasView view) => view.Drawing.Children.OfType<Border>().Count();

    [Fact]
    public Task Adding_entities_from_the_palette_draws_them_and_shows_their_properties() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        Assert.Equal(2, view.FindControl<ListBox>("PaletteList")!.ItemCount);

        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann"), ("age", "40")));

        Assert.Equal(1, Boxes(view));
        var inspector = view.FindControl<AbRdfSuite.Ui.EntityInspector>("Inspector")!;
        Assert.Equal("Ann", inspector.Title);
        Assert.Equal("Person", inspector.TypeText);
        var shown = inspector.Attributes!.Select(r => $"{r.Name}: {r.Value}").ToList();
        Assert.Contains("age: 40", shown);
        Assert.Contains("name: Ann", shown);
        Assert.True(inspector.HasSelection);
    });

    [Fact]
    public Task A_colour_chosen_for_a_type_shows_on_its_swatch_and_can_be_reset() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        var before = AbRdfSuite.AppCore.EntityPalette.ColourFor("Person", CanvasConverters.IsDark);
        try
        {
            var hue = (AbRdfSuite.AppCore.EntityPalette.IndexFor("Person") + 1) % AbRdfSuite.AppCore.EntityPalette.Count;
            ((Button)view.FindControl<WrapPanel>("ColourRow")!.Children[hue]).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AbRdfSuite.AppCore.EntityPalette.Hue(hue, CanvasConverters.IsDark), AbRdfSuite.AppCore.EntityPalette.ColourFor("Person", CanvasConverters.IsDark));

            view.FindControl<Button>("ResetColourButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(before, AbRdfSuite.AppCore.EntityPalette.ColourFor("Person", CanvasConverters.IsDark));
        }
        finally
        {
            AbRdfSuite.AppCore.EntityPalette.UseStore(null);
        }
    });

    [Fact]
    public Task Right_clicking_the_canvas_background_offers_an_automatic_layout() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann"), ("age", "40")));
        await view.AddEntityAsync(Fill(("name", "Bob"), ("age", "41")));
        foreach (var node in model.Nodes)
        {
            node.X = 500;
            node.Y = 400;
        }

        var menu = view.FindControl<ScrollViewer>("Scroller")!.ContextMenu;
        var layout = Assert.IsType<MenuItem>(Assert.Single(menu!.Items));
        Assert.Equal("Layout", layout.Header);
        layout.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        view.StepLayoutAnimation(TimeSpan.FromSeconds(1));

        Assert.NotEqual(400, model.Nodes[0].Y);
        Assert.NotEqual((model.Nodes[0].X, model.Nodes[0].Y), (model.Nodes[1].X, model.Nodes[1].Y));
    });

    [Fact]
    public Task Dialogs_open_at_a_fixed_sensible_size_that_is_never_maximised_and_scrolls_when_long() => ui.Run(() =>
    {
        var few = new EntityDialog(new EntityFormViewModel(new EntityTypeInfo(Ns, "T", string.Empty, [new AttributeInfo("name", "string")])));
        var many = new EntityDialog(new EntityFormViewModel(new EntityTypeInfo(Ns, "T", string.Empty, [.. Enumerable.Range(0, 40).Select(i => new AttributeInfo("a" + i, "string"))])));
        foreach (var dialog in new Window[] { new SettingsDialog(AbRdfSuite.AppCore.AppSettings.Default), few, many, new LinkDialog(new CanvasNode(Ns, "a", "T"), new CanvasNode(Ns, "b", "T"), [new LinkTypeInfo(Ns, "worksFor", true, [], [])]) })
        {
            Assert.Equal(WindowState.Normal, dialog.WindowState);
            Assert.Equal(SizeToContent.Manual, dialog.SizeToContent);
            Assert.Equal(WindowStartupLocation.CenterOwner, dialog.WindowStartupLocation);
            Assert.InRange(dialog.Width, 300, 600);
            Assert.InRange(dialog.Height, 160, 640);
        }

        Assert.True(many.Height > few.Height);
        Assert.IsType<ScrollViewer>(many.Content);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Adding_without_a_type_or_with_a_bad_value_leaves_the_canvas_empty_and_says_why() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);

        await view.AddEntityAsync(Fill());
        Assert.Equal("Pick an entity type in the palette first.", view.FindControl<TextBlock>("StatusText")!.Text);

        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann"), ("age", "x")));
        Assert.Equal(0, Boxes(view));
        Assert.Equal("Error: age must be a whole number.", view.FindControl<TextBlock>("StatusText")!.Text);
    });

    [Fact]
    public Task Editing_changes_the_label_on_the_canvas() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")));

        await view.EditSelectedAsync(Fill(("name", "Anna")));

        Assert.Equal("Anna", model.Nodes.Single().Label);
        Assert.Equal("Anna", view.FindControl<AbRdfSuite.Ui.EntityInspector>("Inspector")!.Title);
    });

    [Fact]
    public Task Linking_two_entities_draws_an_arrow_and_a_pair_without_a_fitting_link_type_is_explained() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")));
        model.SelectedType = model.Palette.Single(t => t.Name == "Company");
        await view.AddEntityAsync(Fill(("name", "Acme")));
        var ann = model.Nodes[0];
        var acme = model.Nodes[1];

        await view.LinkWithDialogAsync(acme, ann, ChooseFirst());
        Assert.StartsWith("No link type joins a Company to a Person", view.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
        Assert.Empty(model.Edges);

        await view.LinkWithDialogAsync(ann, acme, ChooseFirst());
        Assert.Single(model.Edges);
        Assert.Single(view.Drawing.Children.OfType<Polygon>());
        Assert.Contains(view.Drawing.Children.OfType<TextBlock>(), t => t.Text == "worksFor");

        await model.DeleteSelectedAsync();
        Assert.Empty(view.Drawing.Children.OfType<Polygon>());
    });

    [Fact]
    public Task Deleting_from_the_canvas_asks_first_and_cancel_keeps_the_entity() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")));
        var asked = new List<string>();

        await view.DeleteSelectedWithConfirmationAsync(dialog =>
        {
            asked.Add(((ConfirmDialog)dialog).Question);
            return Task.FromResult(false);
        });

        Assert.Single(model.Nodes);
        Assert.Contains("Ann", Assert.Single(asked), StringComparison.Ordinal);

        await view.DeleteSelectedWithConfirmationAsync(_ => Task.FromResult(true));

        Assert.Empty(model.Nodes);
    });

    [Fact]
    public Task A_type_picture_is_drawn_on_nodes_of_that_type() => ui.Run(async () =>
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-img-" + Guid.NewGuid().ToString("N"));
        var file = IoPath.Combine(IoPath.GetTempPath(), "abrdf-pic-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await File.WriteAllBytesAsync(file, Png);
            var images = new TypeImageStore(folder);
            images.Set(Ns + "Person", file);
            using var store = new InMemoryStoreConnector();
            var (view, model, _) = await OpenAsync(store, images);
            model.SelectedType = model.Palette.Single(t => t.Name == "Person");
            await view.AddEntityAsync(Fill(("name", "Ann")));
            model.SelectedType = model.Palette.Single(t => t.Name == "Company");
            await view.AddEntityAsync(Fill(("name", "Acme")));

            var boxes = view.Drawing.Children.OfType<Border>().ToList();
            Assert.Equal(1, boxes.Count(b => ((DockPanel)b.Child!).Children.OfType<Image>().Any()));
        }
        finally
        {
            File.Delete(file);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    });

    [Fact]
    public Task Moving_a_node_moves_its_box_and_expand_and_layout_buttons_work() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")));
        var box = view.Drawing.Children.OfType<Border>().Single();
        var before = Canvas.GetLeft(box);

        model.Nodes[0].X += 100;

        Assert.Equal(before + 100, Canvas.GetLeft(view.Drawing.Children.OfType<Border>().Single()));
        view.FindControl<Button>("LayoutButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        view.FindControl<Button>("ClearButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(0, Boxes(view));
    });

    [Fact]
    public Task Dragging_a_box_with_the_mouse_moves_the_entity() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, window) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")));
        var node = model.Nodes[0];
        var start = Avalonia.VisualExtensions.TranslatePoint(view.Drawing, new Avalonia.Point(node.X, node.Y), window)!.Value;

        window.UpdateLayout();
        window.MouseDown(start, Avalonia.Input.MouseButton.Left);
        Assert.Same(node, model.SelectedNode);
        window.MouseMove(new Avalonia.Point(start.X + 80, start.Y + 40));
        window.MouseUp(new Avalonia.Point(start.X + 80, start.Y + 40), Avalonia.Input.MouseButton.Left);

        Assert.Equal(90 + 80, node.X, 1);
        Assert.Equal(60 + 40, node.Y, 1);
    });

    [Fact]
    public Task Dragging_a_rectangle_marks_boxes_and_dragging_one_moves_them_all() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, window) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")), 100, 100);
        await view.AddEntityAsync(Fill(("name", "Bob")), 400, 100);
        await view.AddEntityAsync(Fill(("name", "Cy")), 100, 400);
        window.UpdateLayout();
        Avalonia.Point At(double x, double y) => Avalonia.VisualExtensions.TranslatePoint(view.Drawing, new Avalonia.Point(x, y), window)!.Value;

        window.MouseDown(At(10, 10), Avalonia.Input.MouseButton.Left);
        window.MouseMove(At(300, 60));
        window.MouseMove(At(520, 160));
        window.MouseUp(At(520, 160), Avalonia.Input.MouseButton.Left);

        Assert.Equal(2, model.Marked.Count);
        Assert.DoesNotContain(model.Nodes.Single(n => n.Label == "Cy"), model.Marked);
        var ann = model.Nodes.Single(n => n.Label == "Ann");
        var bob = model.Nodes.Single(n => n.Label == "Bob");
        var (annX, bobX) = (ann.X, bob.X);

        var grab = At(ann.X, ann.Y);
        window.MouseDown(grab, Avalonia.Input.MouseButton.Left);
        window.MouseMove(new Avalonia.Point(grab.X + 50, grab.Y + 30));
        window.MouseUp(new Avalonia.Point(grab.X + 50, grab.Y + 30), Avalonia.Input.MouseButton.Left);

        Assert.Equal(annX + 50, ann.X, 1);
        Assert.Equal(bobX + 50, bob.X, 1);
        Assert.Equal(2, model.Marked.Count);
        Assert.Equal(400, model.Nodes.Single(n => n.Label == "Cy").Y, 1);
    });

    [Fact]
    public Task The_types_and_properties_panes_collapse_and_come_back_at_their_width() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, window) = await OpenAsync(store);
        window.UpdateLayout();
        var panes = view.FindControl<Grid>("Panes")!;
        var types = view.FindControl<ToggleButton>("TypesPaneButton")!;
        var properties = view.FindControl<ToggleButton>("PropertiesPaneButton")!;
        Assert.True(view.IsPaneShown("Types"));
        Assert.True(view.IsPaneShown("Properties"));

        types.IsChecked = false;
        properties.IsChecked = false;
        window.UpdateLayout();

        Assert.False(view.IsPaneShown("Types"));
        Assert.False(view.IsPaneShown("Properties"));
        Assert.Equal(0, panes.ColumnDefinitions[0].Width.Value);
        Assert.Equal(0, panes.ColumnDefinitions[4].Width.Value);
        Assert.Equal(0, panes.ColumnDefinitions[1].Width.Value);

        types.IsChecked = true;
        properties.IsChecked = true;
        window.UpdateLayout();

        Assert.True(view.IsPaneShown("Types"));
        Assert.Equal(200, panes.ColumnDefinitions[0].Width.Value);
        Assert.Equal(230, panes.ColumnDefinitions[4].Width.Value);
        Assert.Equal(6, panes.ColumnDefinitions[3].Width.Value);
    });

    [Fact]
    public Task Laying_out_moves_the_boxes_to_their_places_over_time_and_a_press_stops_it_where_it_is() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, window) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann"), ("age", "40")));
        await view.AddEntityAsync(Fill(("name", "Bob"), ("age", "41")));
        foreach (var node in model.Nodes)
        {
            node.X = 500;
            node.Y = 400;
        }

        window.UpdateLayout();
        var plan = model.PlanLayout();
        var target = plan[0].X;
        var start = plan[0].Node.X;

        view.StartLayoutAnimation();
        Assert.True(view.IsAnimatingLayout);
        Assert.Equal(start, plan[0].Node.X);
        view.StepLayoutAnimation(TimeSpan.FromMilliseconds(100));
        var middle = plan[0].Node.X;
        Assert.NotEqual(start, middle);
        Assert.NotEqual(target, middle);

        view.StopLayoutAnimation();
        Assert.False(view.IsAnimatingLayout);
        Assert.Equal(middle, plan[0].Node.X);

        view.StartLayoutAnimation();
        view.StepLayoutAnimation(TimeSpan.FromSeconds(2));
        Assert.False(view.IsAnimatingLayout);
        Assert.Equal(target, plan[0].Node.X, 3);
    });

    [Fact]
    public Task A_hidden_pane_stays_hidden_the_next_time_the_canvas_opens() => ui.Run(async () =>
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "abrdf-panes-" + Guid.NewGuid().ToString("N") + ".json");
        var before = CanvasView.PaneStore;
        CanvasView.PaneStore = new PaneStateStore(path);
        try
        {
            using var store = new InMemoryStoreConnector();
            var (first, _, window) = await OpenAsync(store);
            first.FindControl<ToggleButton>("PropertiesPaneButton")!.IsChecked = false;
            window.Close();

            using var other = new InMemoryStoreConnector();
            var (second, _, _) = await OpenAsync(other);

            Assert.True(second.IsPaneShown("Types"));
            Assert.False(second.IsPaneShown("Properties"));
            Assert.False(second.FindControl<ToggleButton>("PropertiesPaneButton")!.IsChecked);
        }
        finally
        {
            CanvasView.PaneStore = before;
            File.Delete(path);
        }
    });

    [Fact]
    public Task Dragging_from_one_box_to_another_in_link_mode_links_them() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, window) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Ann")), 100, 100);
        model.SelectedType = model.Palette.Single(t => t.Name == "Company");
        await view.AddEntityAsync(Fill(("name", "Acme")), 400, 100);
        view.DialogRunner = ChooseFirst();
        view.FindControl<ToggleButton>("LinkModeButton")!.IsChecked = true;
        window.UpdateLayout();
        Avalonia.Point At(double x, double y) => Avalonia.VisualExtensions.TranslatePoint(view.Drawing, new Avalonia.Point(x, y), window)!.Value;
        var ann = model.Nodes.Single(n => n.Label == "Ann");
        var acme = model.Nodes.Single(n => n.Label == "Acme");

        window.MouseDown(At(ann.X, ann.Y), Avalonia.Input.MouseButton.Left);
        window.MouseMove(At(250, 100));
        Assert.Single(view.Drawing.Children.OfType<Line>(), l => l.StrokeDashArray is { Count: > 0 });
        window.MouseMove(At(acme.X, acme.Y));
        window.MouseUp(At(acme.X, acme.Y), Avalonia.Input.MouseButton.Left);
        await Task.Delay(100);

        Assert.Single(model.Edges);
        Assert.Equal((ann.Id, acme.Id), (model.Edges[0].FromId, model.Edges[0].ToId));
        Assert.Equal(100, ann.X, 1);
    });

    [Fact]
    public Task Ctrl_with_the_wheel_zooms_the_canvas_within_limits_and_the_button_resets_it() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, _, window) = await OpenAsync(store);
        window.UpdateLayout();
        var scroller = view.FindControl<ScrollViewer>("Scroller")!;
        var point = new Avalonia.Point(300, 200);
        Assert.Equal(1, view.Zoom);

        window.MouseWheel(point, new Avalonia.Vector(0, 1), Avalonia.Input.RawInputModifiers.None);
        Assert.Equal(1, view.Zoom);

        window.MouseWheel(point, new Avalonia.Vector(0, 1), Avalonia.Input.RawInputModifiers.Control);
        Assert.True(view.Zoom > 1);
        for (var i = 0; i < 40; i++)
        {
            window.MouseWheel(point, new Avalonia.Vector(0, 1), Avalonia.Input.RawInputModifiers.Control);
        }

        Assert.Equal(4, view.Zoom, 6);
        for (var i = 0; i < 80; i++)
        {
            window.MouseWheel(point, new Avalonia.Vector(0, -1), Avalonia.Input.RawInputModifiers.Control);
        }

        Assert.Equal(0.25, view.Zoom, 6);
        view.FindControl<Button>("ZoomResetButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, view.Zoom);
        Assert.Equal("100%", view.FindControl<Button>("ZoomResetButton")!.Content);
        Assert.NotNull(scroller);
    });

    [Fact]
    public Task A_view_is_saved_and_reopened_from_the_recent_list() => ui.Run(async () =>
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-view-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var store = new InMemoryStoreConnector();
            var editor = new SchemaEditor(store, Ns);
            await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
            var recents = new RecentFiles(IoPath.Combine(folder, "recent.json"));
            var model = new EntityCanvasViewModel(store, Ns, null, recents);
            var view = new CanvasView { DataContext = model };
            var window = new Window { Content = view, Width = 1100, Height = 700 };
            window.Show();
            for (var i = 0; i < 300 && model.Palette.Count == 0; i++)
            {
                await Task.Delay(10);
            }

            model.SelectedType = model.Palette.Single();
            await view.AddEntityAsync(Fill(("name", "Ann")));
            model.SaveView(IoPath.Combine(folder, "a.json"));
            Assert.Equal("a.json", view.FindControl<TextBlock>("ViewNameText")!.Text);
            model.Clear();
            Assert.Equal(0, Boxes(view));

            view.FindControl<ComboBox>("RecentBox")!.SelectedIndex = 0;
            for (var i = 0; i < 300 && Boxes(view) == 0; i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(1, Boxes(view));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task A_local_file_connection_opens_the_canvas_without_a_server() => ui.Run(async () =>
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var window = new MainWindow(new InMemoryCredentialStore(), null, new WorkspaceStore(IoPath.Combine(folder, "workspace.json")));
            window.Show();
            window.Model.New();
            window.Model.UseFile(IoPath.Combine(folder, "store.nq"));
            window.Model.AriadneNamespace = Ns;
            window.Model.ImageStore = new TypeImageStore(IoPath.Combine(folder, "images"));
            window.Model.Recents = new RecentFiles(IoPath.Combine(folder, "recent.json"));

            await window.Model.ConnectAsync();

            Assert.True(window.Model.IsConnected, window.Model.Status);
            Assert.NotNull(window.Model.Canvas);
            window.Model.Disconnect();
            Assert.NotNull(window.Model.Selected);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task Dropping_a_type_on_the_canvas_asks_for_its_values_and_places_the_entity_there() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, _) = await OpenAsync(store);

        Assert.Equal(Avalonia.Input.DragDropEffects.Copy, DragOver(view, "Person"));
        Assert.Equal(Avalonia.Input.DragDropEffects.None, DragOver(view, null));
        Assert.True(view.FindControl<TextBlock>("EmptyHint")!.IsVisible);

        await view.DropTypeAsync("Person", 320, 210, Fill(("name", "Dropped")));

        var node = Assert.Single(model.Nodes);
        Assert.Equal("Dropped", node.Label);
        Assert.Equal(320, node.X, 1);
        Assert.Equal(210, node.Y, 1);
        Assert.False(view.FindControl<TextBlock>("EmptyHint")!.IsVisible);

        await view.DropTypeAsync("NoSuchType", 10, 10, Fill());
        Assert.Single(model.Nodes);
    });

    private static Avalonia.Input.DragDropEffects DragOver(CanvasView view, string? typeName)
    {
        var data = new Avalonia.Input.DataTransfer();
        if (typeName is not null)
        {
            data.Add(Avalonia.Input.DataTransferItem.Create(CanvasView.TypeFormat, typeName));
        }

        var scroller = view.FindControl<ScrollViewer>("Scroller")!;
        var args = new Avalonia.Input.DragEventArgs(Avalonia.Input.DragDrop.DragOverEvent, data, scroller, new Avalonia.Point(5, 5), Avalonia.Input.KeyModifiers.None)
        {
            DragEffects = Avalonia.Input.DragDropEffects.Copy,
        };
        scroller.RaiseEvent(args);
        return args.DragEffects;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Text_on_the_canvas_boxes_and_the_graph_follows_the_theme(bool dark) => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        Avalonia.Application.Current!.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        try
        {
            await CheckThemeAsync(store, dark);
        }
        finally
        {
            Avalonia.Application.Current.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
        }
    });

    private static async Task CheckThemeAsync(InMemoryStoreConnector store, bool dark)
    {
        var (view, model, window) = await OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(Fill(("name", "Hello world")));

        var box = view.Drawing.Children.OfType<Border>().Single();
        var labels = box.GetVisualDescendants().OfType<TextBlock>().ToList();
        Assert.NotEmpty(labels);
        foreach (var text in labels)
        {
            AssertReadable(text, dark);
        }

        var graph = new GraphView { DataContext = new GraphExplorer([new Ariadne.NetworkSearch.NetworkSearchResult([new Ariadne.NetworkSearch.NetworkResultEntity("http://example.org/a", "Ann")], [])]) };
        window.Content = graph;
        await Task.Delay(50);
        var graphLabels = graph.GetVisualDescendants().OfType<Border>().SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).ToList();
        Assert.NotEmpty(graphLabels);
        foreach (var text in graphLabels)
        {
            AssertReadable(text, dark);
        }
    }

    private static void AssertReadable(TextBlock text, bool dark)
    {
        var colour = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(text.Foreground).Color;
        var luminance = ((0.2126 * colour.R) + (0.7152 * colour.G) + (0.0722 * colour.B)) / 255;
        Assert.True(dark ? luminance > 0.6 : luminance < 0.4, $"'{text.Text}' has luminance {luminance:0.00} in the {(dark ? "dark" : "light")} theme");
    }

    [Fact]
    public void Syntax_colours_are_moved_to_a_lightness_that_reads_on_the_background()
    {
        var darkRed = Avalonia.Media.Color.Parse("#B22222");

        var onDark = HighlightingTheme.Adjust(darkRed, dark: true);
        var onLight = HighlightingTheme.Adjust(darkRed, dark: false);

        Assert.True(new Avalonia.Media.HslColor(onDark).L >= 0.68);
        Assert.Equal(darkRed, onLight);
        Assert.NotEqual(darkRed, onDark);
        Assert.Equal(new Avalonia.Media.HslColor(darkRed).H, new Avalonia.Media.HslColor(onDark).H, 0);
    }

    [Fact]
    public void Syntax_colours_return_to_the_written_values_when_the_theme_goes_back_to_light()
    {
        var assembly = typeof(HighlightingTheme).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("eql.xshd", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = System.Xml.XmlReader.Create(stream);
        var highlighting = AvaloniaEdit.Highlighting.Xshd.HighlightingLoader.Load(reader, AvaloniaEdit.Highlighting.HighlightingManager.Instance);
        var keyword = highlighting.NamedHighlightingColors.Single(c => c.Name == "Keyword");
        var written = ((Avalonia.Media.ISolidColorBrush)keyword.Foreground!.GetBrush(null)!).Color;

        HighlightingTheme.Apply(highlighting, dark: true);
        Assert.NotEqual(written, ((Avalonia.Media.ISolidColorBrush)keyword.Foreground!.GetBrush(null)!).Color);
        HighlightingTheme.Apply(highlighting, dark: false);

        Assert.Equal(written, ((Avalonia.Media.ISolidColorBrush)keyword.Foreground!.GetBrush(null)!).Color);
    }

    [Fact]
    public Task The_canvas_can_be_exported_as_a_png_picture() => ui.Run(async () =>
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-png-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var store = new InMemoryStoreConnector();
            var editor = new SchemaEditor(store, Ns);
            await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
            var model = new EntityCanvasViewModel(store, Ns);
            var view = new CanvasView { DataContext = model };
            var window = new Window { Content = view, Width = 1100, Height = 700 };
            window.Show();
            for (var i = 0; i < 300 && model.Palette.Count == 0; i++)
            {
                await Task.Delay(10);
            }

            model.SelectedType = model.Palette.Single();
            await view.AddEntityAsync(Fill(("name", "Ann")));
            var path = IoPath.Combine(folder, "c.png");

            Assert.True(view.ExportPng(path), model.Status);

            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 100);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task Without_a_namespace_the_canvas_is_not_offered() => ui.Run(async () =>
    {
        var window = new MainWindow(new InMemoryCredentialStore(), new OkHandler(), null);
        window.Show();
        await window.Model.ConnectAsync();
        Assert.Null(window.Model.Canvas);
        window.Model.Disconnect();
    });

    private sealed class OkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"head\":{},\"boolean\":true}", System.Text.Encoding.UTF8, "application/sparql-results+json"),
            });
    }
}
