using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Assist;
using AbRdfSuite.Ariadne.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class AssistantViewTests(HeadlessFixture ui)
{
    private const string Ns = "http://example.org/ont#";

    private sealed class Fixed(string reply) : IQueryDrafter
    {
        public string Name => "fixed";

        public Task<string> DraftAsync(string prompt, CancellationToken cancellationToken = default) => Task.FromResult(reply);
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public Task The_eql_tab_drafts_shows_and_only_runs_on_the_run_button() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        await new SchemaEditor(store, Ns).CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        var console = new EqlConsoleViewModel(new EqlConsole(store, Ns));
        console.Assistant = new QueryAssistant(store, Ns, console, () => new Fixed("```eql\nLIST ALL_ENTITY_TYPES;\n```"));
        var view = new EqlView { DataContext = console };
        var window = new Window { Content = view, Width = 1200, Height = 800 };
        window.Show();
        Assert.True(view.FindControl<Expander>("AssistantExpander")!.IsVisible);
        Assert.False(view.FindControl<Button>("DraftButton")!.IsEnabled);

        view.FindControl<TextBox>("QuestionBox")!.Text = "What kinds of things are there?";
        Assert.True(view.FindControl<Button>("DraftButton")!.IsEnabled);
        view.FindControl<Button>("DraftButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => console.Assistant.Draft.Length > 0);

        Assert.Equal("LIST ALL_ENTITY_TYPES;", view.FindControl<TextBox>("DraftBox")!.Text);
        Assert.Empty(console.Outcomes);
        Assert.True(view.FindControl<Button>("RunDraftButton")!.IsEnabled);
        Assert.False(view.FindControl<CheckBox>("ConfirmChangeBox")!.IsVisible);

        view.FindControl<Button>("RunDraftButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => console.Outcomes.Count > 0);

        Assert.Single(console.Outcomes);
        Assert.Equal("LIST ALL_ENTITY_TYPES;", view.FindControl<AvaloniaEdit.TextEditor>("Editor")!.Text);
    });

    [Fact]
    public Task A_change_draft_shows_the_confirmation_and_keeps_run_disabled_until_it_is_ticked() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        await new SchemaEditor(store, Ns).CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        var console = new EqlConsoleViewModel(new EqlConsole(store, Ns));
        console.Assistant = new QueryAssistant(store, Ns, console, () => new Fixed("DELETE ENTITY Person WHERE name = 'Ann';"));
        var view = new EqlView { DataContext = console };
        var window = new Window { Content = view, Width = 1200, Height = 800 };
        window.Show();

        console.Assistant.Question = "Remove Ann";
        await console.Assistant.DraftAsync();

        Assert.True(view.FindControl<CheckBox>("ConfirmChangeBox")!.IsVisible);
        Assert.False(view.FindControl<Button>("RunDraftButton")!.IsEnabled);
        view.FindControl<CheckBox>("ConfirmChangeBox")!.IsChecked = true;
        Assert.True(view.FindControl<Button>("RunDraftButton")!.IsEnabled);
    });
}
