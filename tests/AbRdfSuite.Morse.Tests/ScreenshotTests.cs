using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using AbRdfSuite.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.Morse.Tests;

/// <summary>
/// Takes a picture of every tab in both themes so the look can be checked by eye (when <c>ABRDF_SHOTS</c> names a folder) and compares
/// the Canvas and Search pictures with the stored ones (when <c>ABRDF_GOLDEN=1</c>, see <see cref="GoldenImage"/>).
/// </summary>
[Collection("Headless")]
public sealed class ScreenshotTests(HeadlessFixture ui)
{
    [Fact]
    public Task Every_tab_is_photographed_in_both_themes_on_request() => ui.Run(async () =>
    {
        var target = Environment.GetEnvironmentVariable("ABRDF_SHOTS");
        if (string.IsNullOrEmpty(target) && !GoldenImage.Active)
        {
            return;
        }

        if (!string.IsNullOrEmpty(target))
        {
            Directory.CreateDirectory(target);
        }

        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-shots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var samples = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(IoPath.Combine(samples.FullName, "samples")))
        {
            samples = samples.Parent!;
        }

        try
        {
            foreach (var dark in (bool[])[true, false])
            {
                Avalonia.Application.Current!.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
                var window = new MainWindow(new InMemoryCredentialStore(), null, null) { Width = 1280, Height = 800 };
                window.Show();
                window.Model.New();
                window.Model.Recents = new RecentFiles(IoPath.Combine(folder, "recent-" + dark + ".json"));
                window.Model.ImageStore = new TypeImageStore(IoPath.Combine(folder, "images"));
                Assert.True(window.Model.UseDemo(IoPath.Combine(samples.FullName, "samples"), IoPath.Combine(folder, "demo-" + dark)));
                if (!string.IsNullOrEmpty(target))
                {
                    window.CaptureRenderedFrame()?.Save(IoPath.Combine(target, (dark ? "dark" : "light") + "-0-connections.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                }

                await window.Model.ConnectAsync();
                var tabs = window.FindControl<TabControl>("Tabs")!;
                var index = 1;
                foreach (var tab in tabs.Items.Cast<DocumentTab>().ToList())
                {
                    tabs.SelectedItem = tab;
                    await Task.Delay(150);
                    if (tab.Title == "Search")
                    {
                        var search = window.Model.Search!;
                        var person = search.AddEntityAt("Person", 130, 90);
                        person.AddCondition().Attribute = "role";
                        person.Conditions[0].Value = "Engineer";
                        var company = search.AddEntityAt("Company", 420, 90);
                        search.Connect(person, company)!.LinkType = "worksFor";
                        search.SelectedEntity = person;
                        await search.SearchAsync();
                        await Task.Delay(150);
                    }

                    if (tab.Title == "Reports")
                    {
                        window.Model.Canvas!.Select(window.Model.Canvas.Nodes.First(n => n.Label == "Nova Energy"));
                        await window.Model.Reports!.RunAsync(ReportKind.Owns);
                        await Task.Delay(150);
                    }

                    if (tab.Title == "EQL")
                    {
                        var eql = window.Model.Eql!;
                        eql.Script = "SELECT name FROM Person WHERE age > 40;";
                        foreach (var editor in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<AvaloniaEdit.TextEditor>().Where(e => e.IsEffectivelyVisible))
                        {
                            editor.Text = eql.Script;
                        }

                        await eql.RunAsync();
                        await Task.Delay(200);
                    }

                    if (tab.Title == "Types")
                    {
                        var types = window.Model.Types!;
                        types.SelectedEntityType = types.EntityTypes.FirstOrDefault(t => t.Name == "Person") ?? types.SelectedEntityType;
                        await Task.Delay(200);
                    }

                    var frame = window.CaptureRenderedFrame();
                    if (!string.IsNullOrEmpty(target))
                    {
                        frame?.Save(IoPath.Combine(target, $"{(dark ? "dark" : "light")}-{index}-{tab.Title}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                    }

                    index++;
                    if (tab.Title is "Canvas" or "Search")
                    {
                        GoldenImage.Check(frame, $"{(dark ? "dark" : "light")}-morse-{tab.Title.ToLowerInvariant()}");
                    }
                }

                window.Model.Disconnect();
                window.Close();
            }
        }
        finally
        {
            Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
            Directory.Delete(folder, recursive: true);
        }
    });
}
