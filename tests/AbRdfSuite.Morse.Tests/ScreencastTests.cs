using System.Globalization;
using System.Text;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.Morse.Tests;

/// <summary>
/// Renders the frames of the README screencast from the app itself (no screen recording permission, no desktop in the picture)
/// when <c>ABRDF_SCREENCAST</c> names a folder. It writes numbered PNG files and <c>frames.txt</c>, an ffmpeg concat list with a
/// caption line per frame; <c>scripts/make-screencast.sh</c> turns them into the video. It follows one question through the demo
/// data: which engineer at Acme Robotics is under 30?
/// </summary>
[Collection("Headless")]
public sealed class ScreencastTests(HeadlessFixture ui)
{
    [Fact]
    public Task The_demo_screencast_frames_are_rendered_on_request() => ui.Run(async () =>
    {
        var target = Environment.GetEnvironmentVariable("ABRDF_SCREENCAST");
        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        Directory.CreateDirectory(target);
        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-cast-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var samples = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(IoPath.Combine(samples.FullName, "samples")))
        {
            samples = samples.Parent!;
        }

        var list = new StringBuilder();
        var count = 0;

        try
        {
            Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            var window = new MainWindow(new InMemoryCredentialStore(), null, null) { Width = 1280, Height = 800 };
            window.Show();
            window.Model.New();
            window.Model.Recents = new RecentFiles(IoPath.Combine(folder, "recent.json"));
            window.Model.ImageStore = new TypeImageStore(IoPath.Combine(folder, "images"));

            async Task Shot(string caption, double seconds, int settle = 200)
            {
                await Task.Delay(settle);
                var name = $"frame-{++count:D3}.png";
                window.CaptureRenderedFrame()!.Save(IoPath.Combine(target, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                list.Append(CultureInfo.InvariantCulture, $"file '{name}'\nduration {seconds}\n# {caption}\n");
            }

            Assert.True(window.Model.UseDemo(IoPath.Combine(samples.FullName, "samples"), IoPath.Combine(folder, "demo")));
            await Shot("Connect to the built-in Demo. No triple store needed.", 3.5);

            await window.Model.ConnectAsync();
            var tabs = window.FindControl<TabControl>("Tabs")!;
            DocumentTab Tab(string title) => tabs.Items.Cast<DocumentTab>().First(t => t.Title == title);

            tabs.SelectedItem = Tab("Canvas");
            await window.Model.Canvas!.OpenViewAsync(window.Model.Recents.Items[0]);
            await Shot("The Canvas tab: a small company network, 15 entities joined by 21 links.", 6, 400);
            window.Model.Canvas.Select(window.Model.Canvas.Nodes.First(n => n.Label == "Acme Robotics"));
            await Shot("Acme Robotics is one of three companies.", 3.5);

            tabs.SelectedItem = Tab("Search");
            var search = window.Model.Search!;
            await Shot("Search by pattern. Question: which engineer at Acme Robotics is under 30?", 4);
            var person = search.AddEntityAt("Person", 130, 90);
            await Shot("Drag Person onto the pattern.", 2.5);
            var company = search.AddEntityAt("Company", 420, 90);
            await Shot("Then Company.", 2.5);
            search.Connect(person, company)!.LinkType = "worksFor";
            await Shot("Join them with a worksFor link.", 3);
            person.AddCondition().Attribute = "role";
            person.Conditions[0].Value = "Engineer";
            search.SelectedEntity = person;
            await Shot("Add the condition role = Engineer.", 3.5);
            await search.SearchAsync();
            await Shot("Two engineers work at Acme Robotics. The EQL behind the search is shown below.", 6, 400);

            tabs.SelectedItem = Tab("EQL");
            var eql = window.Model.Eql!;
            eql.Script = "SELECT name, age FROM Person WHERE age < 30;";
            foreach (var editor in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<AvaloniaEdit.TextEditor>().Where(e => e.IsEffectivelyVisible))
            {
                editor.Text = eql.Script;
            }

            await Shot("Switch to EQL and ask the follow-up in one line.", 4);
            await eql.RunAsync();
            await Shot("Only Katherine Lowe, 29, is under 30.", 6, 400);

            window.Model.Disconnect();
            window.Close();

            // The concat demuxer ignores the duration of the last file, so repeat it.
            list.Append(CultureInfo.InvariantCulture, $"file 'frame-{count:D3}.png'\n");
            File.WriteAllText(IoPath.Combine(target, "frames.txt"), list.ToString());
        }
        finally
        {
            Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
            Directory.Delete(folder, recursive: true);
        }
    });
}
