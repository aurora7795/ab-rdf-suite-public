using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Support;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

/// <summary>The Canvas when the store stops or hangs while Morse is open (#206). The store is a real HTTP connector with a short real timeout.</summary>
[Collection("Headless")]
public sealed class StoreFailureViewTests(HeadlessFixture ui)
{
    private static string Status(CanvasView view) => view.FindControl<TextBlock>("StatusText")!.Text ?? string.Empty;

    [Fact]
    public Task Dropping_a_type_while_the_store_is_stopped_or_hung_shows_an_error_and_Morse_carries_on() => ui.Run(async () =>
    {
        using var memory = new InMemoryStoreConnector();
        var store = new SwitchableStore(memory);
        var (view, model, _) = await CanvasViewTests.OpenAsync(store);

        store.SwitchTo(StoreFailures.Connector(StoreFailures.StoppedEndpoint, TimeSpan.FromSeconds(20)));
        await view.DropTypeAsync("Person", 300, 200, CanvasViewTests.Fill(("name", "Dropped")));
        Assert.StartsWith("Error:", Status(view), StringComparison.Ordinal);
        Assert.Empty(model.Nodes);

        using var hung = new HungServer();
        store.SwitchTo(StoreFailures.Connector(hung.Endpoint));
        await view.DropTypeAsync("Person", 300, 200, CanvasViewTests.Fill(("name", "Dropped")));
        Assert.Equal("Error: the store did not answer in time.", Status(view));
        Assert.Empty(model.Nodes);

        // The store comes back and the same canvas works again.
        store.SwitchTo(memory);
        await view.DropTypeAsync("Person", 300, 200, CanvasViewTests.Fill(("name", "Back")));
        Assert.Equal("Back", Assert.Single(model.Nodes).Label);
    });

    [Fact]
    public Task Linking_two_entities_while_the_store_is_stopped_or_hung_shows_an_error_and_Morse_carries_on() => ui.Run(async () =>
    {
        using var memory = new InMemoryStoreConnector();
        var store = new SwitchableStore(memory);
        var (view, model, window) = await CanvasViewTests.OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(CanvasViewTests.Fill(("name", "Ann")), 100, 100);
        model.SelectedType = model.Palette.Single(t => t.Name == "Company");
        await view.AddEntityAsync(CanvasViewTests.Fill(("name", "Acme")), 400, 100);
        view.DialogRunner = CanvasViewTests.ChooseFirst();
        view.FindControl<Avalonia.Controls.Primitives.ToggleButton>("LinkModeButton")!.IsChecked = true;
        window.UpdateLayout();
        var ann = model.Nodes.Single(n => n.Label == "Ann");
        var acme = model.Nodes.Single(n => n.Label == "Acme");

        Avalonia.Point At(double x, double y) => Avalonia.VisualExtensions.TranslatePoint(view.Drawing, new Avalonia.Point(x, y), window)!.Value;

        async Task DragAnnToAcmeAsync(Func<string, bool> done)
        {
            window.MouseDown(At(ann.X, ann.Y), Avalonia.Input.MouseButton.Left);
            window.MouseMove(At(acme.X, acme.Y));
            window.MouseUp(At(acme.X, acme.Y), Avalonia.Input.MouseButton.Left);
            for (var i = 0; i < 200 && !done(Status(view)); i++)
            {
                await Task.Delay(50);
            }
        }

        store.SwitchTo(StoreFailures.Connector(StoreFailures.StoppedEndpoint, TimeSpan.FromSeconds(20)));
        await DragAnnToAcmeAsync(text => text.StartsWith("Error:", StringComparison.Ordinal));
        Assert.StartsWith("Error:", Status(view), StringComparison.Ordinal);
        Assert.Empty(model.Edges);

        using var hung = new HungServer();
        store.SwitchTo(StoreFailures.Connector(hung.Endpoint));
        await DragAnnToAcmeAsync(text => text.Contains("in time", StringComparison.Ordinal));
        Assert.Equal("Error: the store did not answer in time.", Status(view));
        Assert.Empty(model.Edges);

        store.SwitchTo(memory);
        await DragAnnToAcmeAsync(_ => model.Edges.Count > 0);
        Assert.Single(model.Edges);
    });
}
