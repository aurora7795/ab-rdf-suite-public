using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Ui;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.Morse.Tests;

[Collection("Headless")]
public sealed class LayoutTests(HeadlessFixture ui)
{
    [Fact]
    public Task The_window_has_a_minimum_size() => ui.Run(() =>
    {
        var window = new MainWindow(new InMemoryCredentialStore(), null, null);
        Assert.True(window.MinWidth >= 900);
        Assert.True(window.MinHeight >= 500);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_canvas_toolbar_stays_one_row_at_the_smallest_window_size() => ui.Run(async () =>
    {
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var samples = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(IoPath.Combine(samples.FullName, "samples")))
        {
            samples = samples.Parent!;
        }

        try
        {
            var window = new MainWindow(new InMemoryCredentialStore(), null, null) { Width = 900, Height = 560 };
            window.Show();
            window.Model.New();
            window.Model.Recents = new RecentFiles(IoPath.Combine(folder, "recent.json"));
            window.Model.ImageStore = new TypeImageStore(IoPath.Combine(folder, "images"));
            Assert.True(window.Model.UseDemo(IoPath.Combine(samples.FullName, "samples"), IoPath.Combine(folder, "demo")));
            await window.Model.ConnectAsync();
            var tabs = window.FindControl<TabControl>("Tabs")!;
            tabs.SelectedItem = tabs.Items.Cast<DocumentTab>().First(t => t.Title == "Canvas");
            await Task.Delay(150);

            var toolbar = window.GetVisualDescendants().OfType<PageToolbar>().First(t => t.IsEffectivelyVisible);
            Assert.True(toolbar.Bounds.Height < 80, $"toolbar is {toolbar.Bounds.Height} px high");
            var scroller = toolbar.GetVisualDescendants().OfType<ScrollViewer>().First();
            var bar = scroller.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>().FirstOrDefault(b => b.Orientation == Avalonia.Layout.Orientation.Horizontal);
            if (bar is { IsVisible: true } && bar.Bounds.Height > 0)
            {
                var barTop = Avalonia.VisualExtensions.TranslatePoint(bar, new Avalonia.Point(0, 0), toolbar)!.Value.Y;
                foreach (var button in toolbar.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0 && b.FindAncestorOfType<Avalonia.Controls.Primitives.ScrollBar>() is null))
                {
                    var bottom = Avalonia.VisualExtensions.TranslatePoint(button, new Avalonia.Point(0, button.Bounds.Height), toolbar)!.Value.Y;
                    Assert.True(bottom <= barTop + 0.5, $"{button.Name} ends at {bottom} but the scrollbar starts at {barTop}");
                }
            }

            window.Model.Disconnect();
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });
}
