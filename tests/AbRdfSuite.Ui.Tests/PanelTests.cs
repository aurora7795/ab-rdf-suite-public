using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;

namespace AbRdfSuite.Ui.Tests;

[Collection("Headless")]
public sealed class PanelTests(HeadlessFixture ui)
{
    [Fact]
    public Task The_toolbar_shows_left_and_right_content_at_the_toolbar_height() => ui.Run(() =>
    {
        var left = new Button { Content = "Add" };
        var right = new Button { Content = "Export" };
        var toolbar = new PageToolbar { Content = left, RightContent = right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Width = 600, Height = 200, Content = toolbar };
        window.Show();
        window.UpdateLayout();

        Assert.Equal(44, toolbar.Bounds.Height);
        var leftX = Avalonia.VisualExtensions.TranslatePoint(left, default, window)!.Value.X;
        var rightX = Avalonia.VisualExtensions.TranslatePoint(right, default, window)!.Value.X;
        Assert.True(leftX < 100);
        Assert.True(rightX > 400);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_panel_shows_its_header_and_content_and_hides_an_empty_header() => ui.Run(() =>
    {
        var body = new TextBlock { Text = "body" };
        var panel = new PagePanel { Header = "Entity types", Content = body };
        var window = new Window { Width = 300, Height = 200, Content = panel };
        window.Show();
        window.UpdateLayout();

        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Entity types", texts);
        Assert.Contains("body", texts);

        panel.Header = null;
        window.UpdateLayout();
        Assert.DoesNotContain(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<TextBlock>().Where(t => t.IsVisible), t => t.Classes.Contains("panel-header"));
        window.Close();
        return Task.CompletedTask;
    });
}
