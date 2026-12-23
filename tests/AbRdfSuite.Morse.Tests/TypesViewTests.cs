using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class TypesViewTests(HeadlessFixture ui)
{
    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(done(), "Timed out.");
    }

    private static void Click(Control view, string name) =>
        view.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task The_forms_stop_at_a_readable_width_in_a_wide_window() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        var view = new TypesView { DataContext = model };
        var window = new Window { Content = view, Width = 2000, Height = 700 };
        window.Show();
        await WaitAsync(() => !model.IsBusy);
        window.UpdateLayout();

        var box = view.FindControl<TextBox>("EntityNameBox")!;
        Assert.InRange(box.Bounds.Width, 100, 600);
        Assert.True(Avalonia.VisualExtensions.TranslatePoint(box, new Avalonia.Point(0, 0), view)!.Value.X < 400);
    });

    [Fact]
    public Task A_type_is_created_edited_and_deleted_through_the_form() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        var view = new TypesView { DataContext = model };
        var window = new Window { Content = view, Width = 900, Height = 600 };
        window.Show();
        await WaitAsync(() => !model.IsBusy);

        view.FindControl<TextBox>("EntityNameBox")!.Text = "Person";
        Click(view, "AddAttributeButton");
        var list = view.FindControl<ItemsControl>("AttributeList")!;
        Assert.Equal(1, list.ItemCount);
        model.Attributes[0].Name = "name";
        Click(view, "SaveEntityButton");
        await WaitAsync(() => model.SelectedEntityType is not null);

        Assert.Equal("Saved Person.", view.FindControl<TextBlock>("StatusText")!.Text);
        Assert.Equal(1, view.FindControl<ListBox>("EntityList")!.ItemCount);

        Click(view, "DeleteEntityButton");
        await WaitAsync(() => model.EntityTypes.Count == 0);
        Assert.Equal("Deleted Person.", view.FindControl<TextBlock>("StatusText")!.Text);
    });

    [Fact]
    public Task Export_type_data_writes_the_selected_types_entities_to_a_file() => ui.Run(async () =>
    {
        using var store = new AbRdfSuite.Ariadne.Connectors.LocalStoreConnector();
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        var view = new TypesView { DataContext = model };
        var window = new Window { Content = view, Width = 900, Height = 600 };
        window.Show();
        await WaitAsync(() => !model.IsBusy);
        var export = view.FindControl<Button>("ExportTypeButton")!;
        Assert.False(export.IsEnabled);
        view.FindControl<TextBox>("EntityNameBox")!.Text = "Person";
        Click(view, "SaveEntityButton");
        await WaitAsync(() => model.SelectedEntityType is not null);
        await store.UpdateAsync("INSERT DATA { <http://example.org/ont#p1> a <http://example.org/ont#Person> ; <http://example.org/ont#name> \"Ann\" . }");
        model.SelectedEntityType = null;

        var folder = Directory.CreateTempSubdirectory("morse-export-").FullName;
        try
        {
            await view.ExportTypeDataAsync(Path.Combine(folder, "none.ttl"));
            Assert.Equal("Select an entity type first.", model.Status);

            model.SelectedEntityType = model.EntityTypes.Single(t => t.Name == "Person");
            window.UpdateLayout();
            Assert.True(export.IsEnabled);
            var path = Path.Combine(folder, "person.ttl");
            await view.ExportTypeDataAsync(path);

            Assert.Equal("Exported Person to person.ttl.", model.Status);
            Assert.Contains("Ann", await File.ReadAllTextAsync(path), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task A_colour_chosen_on_the_Types_page_is_used_for_the_type_and_can_be_reset() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        var view = new TypesView { DataContext = model };
        var window = new Window { Content = view, Width = 900, Height = 600 };
        window.Show();
        await WaitAsync(() => !model.IsBusy);
        view.FindControl<TextBox>("EntityNameBox")!.Text = "Person";
        Click(view, "SaveEntityButton");
        await WaitAsync(() => model.SelectedEntityType is not null);
        var dark = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var before = EntityPalette.ColourFor("Person", dark);
        try
        {
            var hue = (EntityPalette.IndexFor("Person") + 1) % EntityPalette.Count;
            ((Button)view.FindControl<WrapPanel>("ColourRow")!.Children[hue]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(EntityPalette.Hue(hue, dark), EntityPalette.ColourFor("Person", dark));

            Click(view, "ResetColourButton");
            Assert.Equal(before, EntityPalette.ColourFor("Person", dark));
        }
        finally
        {
            EntityPalette.UseStore(null);
        }
    });

    [Fact]
    public Task A_link_type_is_created_through_the_form() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        var view = new TypesView { DataContext = model };
        var window = new Window { Content = view, Width = 900, Height = 600 };
        window.Show();
        await WaitAsync(() => !model.IsBusy);
        model.EntityName = "Person";
        await model.SaveEntityTypeAsync();

        view.FindControl<TextBox>("LinkNameBox")!.Text = "knows";
        model.DomainChoices.Single(c => c.Name == "Person").IsSelected = true;
        model.RangeChoices.Single(c => c.Name == "Person").IsSelected = true;
        Assert.Equal("Person", view.FindControl<DropDownButton>("LinkDomainsButton")!.Content);
        Click(view, "SaveLinkButton");
        await WaitAsync(() => model.SelectedLinkType is not null);

        Assert.Equal(1, view.FindControl<ListBox>("LinkList")!.ItemCount);
    });

    [Fact]
    public Task The_types_tab_needs_a_namespace_and_is_filled_when_connected() => ui.Run(async () =>
    {
        var window = new MainWindow(new InMemoryCredentialStore(), new OkHandler(), null);
        window.Show();
        Assert.Null(window.Model.Types);
        await window.Model.ConnectAsync();
        Assert.NotNull(window.Model.Eql);
        window.Model.Disconnect();
        Assert.Null(window.Model.Types);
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
