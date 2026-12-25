using System.Net;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ui;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

/// <summary>Gaps in the older manual checks that no other test closes: the keys that answer a question, the keys that start one, and the last tab of a kind.</summary>
[Collection("Headless")]
public sealed class OlderScreenChecksTests(HeadlessFixture ui)
{
    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"head\":{},\"boolean\":true}", System.Text.Encoding.UTF8, "application/sparql-results+json") });
    }

    [Theory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Escape, PhysicalKey.Escape)]
    public Task Pressing_Enter_or_Escape_on_a_confirmation_cancels_it(Key key, PhysicalKey physical) => ui.Run(async () =>
    {
        var owner = new Window { Width = 400, Height = 300 };
        owner.Show();
        var dialog = new ConfirmDialog("Delete the thing? It cannot be undone.", "Delete");

        var result = dialog.ShowDialog<bool>(owner);
        dialog.KeyPress(key, RawInputModifiers.None, physical, null);

        Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(10)));
    });

    [Fact]
    public Task Delete_and_Backspace_on_the_canvas_ask_first_and_Cancel_keeps_the_entity() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var (view, model, window) = await CanvasViewTests.OpenAsync(store);
        model.SelectedType = model.Palette.Single(t => t.Name == "Person");
        await view.AddEntityAsync(CanvasViewTests.Fill(("name", "Ann")));
        var questions = new List<string>();
        view.DialogRunner = dialog =>
        {
            questions.Add(((ConfirmDialog)dialog).Question);
            return Task.FromResult(false);
        };

        view.FindControl<Canvas>("Surface")!.Focus();
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Task.Delay(100);
        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        await Task.Delay(100);
        view.FindControl<Button>("DeleteButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(100);

        Assert.Equal(3, questions.Count);
        Assert.All(questions, q => Assert.Contains("Ann", q, StringComparison.Ordinal));
        Assert.Single(model.Nodes);
    });

    [Fact]
    public Task The_last_tab_of_a_kind_cannot_be_closed_by_any_route_and_a_twin_makes_both_closable() => ui.Run(async () =>
    {
        using var handler = new Handler();
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        await window.Model.ConnectAsync();
        var count = window.Model.Documents.Count;

        // The button, the right-click menu and the middle click all call CloseDocument, which obeys CanClose.
        foreach (var tab in window.Model.Documents.ToList())
        {
            Assert.False(tab.CanClose);
            window.Model.CloseDocument(tab);
        }

        Assert.Equal(count, window.Model.Documents.Count);

        var extra = window.Model.OpenDocument(DocumentKind.Canvas)!;
        Assert.True(extra.CanClose);
        Assert.True(window.Model.Documents.First(d => d.Kind == DocumentKind.Canvas).CanClose);
        window.Model.CloseDocument(extra);
        Assert.Equal(count, window.Model.Documents.Count);
        Assert.False(window.Model.Documents.First(d => d.Kind == DocumentKind.Canvas).CanClose);
    });

    [Fact]
    public Task The_type_forms_shrink_with_a_window_narrower_than_the_readable_width() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        var model = new SchemaEditorViewModel(new SchemaEditor(store, "http://example.org/ont#"));
        var view = new TypesView { DataContext = model };
        var window = new Window { Content = view, Width = 500, Height = 700 };
        window.Show();
        for (var i = 0; i < 300 && model.IsBusy; i++)
        {
            await Task.Delay(10);
        }

        window.UpdateLayout();

        var box = view.FindControl<TextBox>("EntityNameBox")!;
        Assert.True(box.Bounds.Width > 0 && box.Bounds.Width < 500, $"the name box is {box.Bounds.Width} px wide in a 500 px window");
    });
}
