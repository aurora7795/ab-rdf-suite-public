using System.Globalization;
using System.Text;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Connectors;
using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;
using IoPath = System.IO.Path;

namespace AbRdfSuite.RobinSparql.Tests;

/// <summary>
/// Renders the frames of the RobinSPARQL README screencast from the app itself (no screen recording, no desktop in the picture)
/// when <c>ABRDF_SCREENCAST</c> names a folder, in the same format as the Morse one: numbered PNG files and <c>frames.txt</c>.
/// <c>scripts/make-screencast.sh robinsparql</c> turns them into the video. The store is a local file copy of <c>samples/demo.nq</c>.
/// </summary>
public sealed class ScreencastTests(HeadlessFixture ui) : IClassFixture<HeadlessFixture>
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
        var samples = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(IoPath.Combine(samples.FullName, "samples")))
        {
            samples = samples.Parent!;
        }

        var folder = IoPath.Combine(IoPath.GetTempPath(), "abrdf-cast-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var copy = IoPath.Combine(folder, "demo.nq");
        File.Copy(IoPath.Combine(samples.FullName, "samples", "demo.nq"), copy);
        var list = new StringBuilder();
        var count = 0;
        try
        {
            Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            var window = new MainWindow(p => new QueryWorkbench(new LocalStoreConnector(p.FilePath, unionDefaultGraph: true))) { Width = 1100, Height = 760 };
            window.Show();
            window.FindControl<TextBox>("EndpointBox")!.Text = new Uri(copy).AbsoluteUri;
            window.FindControl<TextBox>("NameBox")!.Text = "Demo";
            window.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var editor = window.FindControl<AvaloniaEdit.TextEditor>("Editor")!;

            async Task Shot(string caption, double seconds, int settle = 200)
            {
                await Task.Delay(settle);
                var name = $"frame-{++count:D3}.png";
                window.CaptureRenderedFrame()!.Save(IoPath.Combine(target, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                list.Append(CultureInfo.InvariantCulture, $"file '{name}'\nduration {seconds}\n# {caption}\n");
            }

            const string Prefix = "PREFIX d: <http://example.org/demo#>\n";
            editor.Text = Prefix;
            await Shot("RobinSPARQL: plain SPARQL against any store. Here, a local copy of the demo data.", 4);

            editor.Text = Prefix + "SELECT ?name ?age\nWHERE { ?p a d:Person ; d:name ?name ; d:age ?age }\nORDER BY ?age";
            await Shot("Write a query in the editor, with highlighting and completion.", 4);
            await window.RunAsync();
            await Shot("Run it: six people, as a grid. Results can also be text, CSV or HTML.", 6, 400);

            editor.Text = Prefix + "SELECT ?name ?age\nWHERE { ?p a d:Person ; d:name ?name ; d:age ?age .\n         FILTER (?age < 30) }";
            await Shot("The same question as in Morse: who is under 30?", 4);
            await window.RunAsync();
            await Shot("Only Katherine Lowe, 29. Export the results from the toolbar.", 6, 400);

            window.Close();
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
