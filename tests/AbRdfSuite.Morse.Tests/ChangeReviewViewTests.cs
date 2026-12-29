using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class ChangeReviewViewTests(HeadlessFixture ui)
{
    private const string Ns = "http://example.org/ont#";

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public Task The_changes_tab_draws_a_proposal_and_approving_applies_it() => ui.Run(async () =>
    {
        using var store = new InMemoryStoreConnector();
        await new SchemaEditor(store, Ns).CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        var folder = Path.Combine(Path.GetTempPath(), "abrdf-view-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var proposer = new ChangeSetService(store, new FileChangeSetStore(folder), defaultNamespace: Ns))
            {
                await proposer.StageAsync("CREATE ENTITY Person (name 'Zed');", "Add Zed", "agent");
            }

            using var model = new ChangeReviewViewModel(store, folder, Ns, "tester");
            var view = new ChangeReviewView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 700 };
            window.Show();
            await WaitAsync(() => model.Diff is not null);

            Assert.Contains("+ 1 added", view.FindControl<TextBlock>("SummaryText")!.Text, StringComparison.Ordinal);
            Assert.NotEmpty(view.FindControl<Canvas>("Surface")!.Children);
            Assert.True(view.FindControl<Button>("ApproveButton")!.IsEnabled);

            view.FindControl<Button>("ApproveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitAsync(() => model.Changes.Count == 0);

            Assert.Empty(model.Changes);
            Assert.Contains("Applied", model.Status, StringComparison.Ordinal);
            Assert.False(view.FindControl<Button>("ApproveButton")!.IsEnabled);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    });
}
