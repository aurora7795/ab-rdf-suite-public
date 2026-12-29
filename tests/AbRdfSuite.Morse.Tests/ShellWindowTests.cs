using System.Net;
using System.Text;
using AbRdfSuite.AppCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Skia;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

public sealed class TestApp : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>One headless Avalonia session for all tests; the UI runs on its own thread, so each test dispatches into it.</summary>
public sealed class HeadlessFixture : IDisposable
{
    private readonly HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>Runs a test body on the UI thread and waits for all of it, so a failed assertion fails the test.</summary>
    /// <param name="test">The body.</param>
    /// <returns>A task that fails when the body fails.</returns>
    public Task Run(Func<Task> test) => session.Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        CancellationToken.None);

    public void Dispose() => session.Dispose();
}

[CollectionDefinition("Headless")]
public sealed class HeadlessDefinition : ICollectionFixture<HeadlessFixture>;

[Collection("Headless")]
public sealed class ShellWindowTests(HeadlessFixture ui)
{
    private static void Click(Window window, string name) =>
        window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task The_window_starts_in_the_connection_manager_with_the_default_profile() => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();

        Assert.True(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
        Assert.False(window.FindControl<DockPanel>("ShellPanel")!.IsVisible);
        Assert.Equal("Local Fuseki", window.FindControl<TextBox>("NameBox")!.Text);
        Assert.Equal("http://localhost:3030/ds/sparql", window.FindControl<TextBox>("QueryBox")!.Text);
        Assert.Equal(1, window.FindControl<ListBox>("ProfileList")!.ItemCount);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Typing_in_the_form_and_pressing_Save_adds_a_connection() => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        Click(window, "NewButton");
        window.FindControl<TextBox>("NameBox")!.Text = "Oxigraph";
        window.FindControl<TextBox>("QueryBox")!.Text = "http://localhost:7878/query";

        Click(window, "SaveButton");

        Assert.Equal(2, window.FindControl<ListBox>("ProfileList")!.ItemCount);
        Assert.Equal("Saved Oxigraph.", window.FindControl<TextBlock>("StatusText")!.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Deleting_a_connection_asks_first_and_Cancel_keeps_it() => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        var answer = false;
        var asked = 0;
        window.DialogRunner = _ =>
        {
            asked++;
            return Task.FromResult(answer);
        };

        Click(window, "DeleteButton");
        Assert.Equal(0, asked);

        Click(window, "NewButton");
        window.FindControl<TextBox>("NameBox")!.Text = "Oxigraph";
        window.FindControl<TextBox>("QueryBox")!.Text = "http://localhost:7878/query";
        Click(window, "SaveButton");
        var list = window.FindControl<ListBox>("ProfileList")!;

        Click(window, "DeleteButton");
        Assert.Equal(1, asked);
        Assert.Equal(2, list.ItemCount);

        answer = true;
        Click(window, "DeleteButton");
        Assert.Equal(1, list.ItemCount);
        return Task.CompletedTask;
    });

    [Fact]
    public Task An_invalid_endpoint_is_explained_in_the_status_line() => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        window.FindControl<TextBox>("QueryBox")!.Text = "nope";

        Click(window, "SaveButton");

        Assert.Contains("query endpoint", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.OrdinalIgnoreCase);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Connect_switches_to_the_shell_and_Disconnect_returns() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();

        await window.Model.ConnectAsync();

        Assert.True(window.FindControl<DockPanel>("ShellPanel")!.IsVisible);
        Assert.False(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
        window.UpdateLayout();
        Assert.Equal("Local Fuseki", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<TextBlock>().Single(t => t.Name == "ConnectedName").Text);

        Click(window, "DisconnectButton");

        Assert.True(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
        Assert.False(window.Model.IsConnected);
    });

    [Fact]
    public Task Import_RDF_loads_a_file_into_the_connected_store_and_reports_a_bad_file() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        Assert.False(window.FindControl<Button>("ImportRdfButton")!.IsEnabled);
        await window.Model.ConnectAsync();
        window.UpdateLayout();
        Assert.True(window.FindControl<Button>("ImportRdfButton")!.IsEnabled);

        var folder = Directory.CreateTempSubdirectory("morse-import-").FullName;
        try
        {
            var good = Path.Combine(folder, "good.ttl");
            await File.WriteAllTextAsync(good, "<http://example.org/s> <http://example.org/p> \"one\" .");
            window.FindControl<TextBox>("ImportGraphBox")!.Text = "http://example.org/g";
            await window.ImportRdfFileAsync(good);
            Assert.Equal("Imported 1 triple from good.ttl into http://example.org/g.", window.Model.Status);

            var bad = Path.Combine(folder, "bad.ttl");
            await File.WriteAllTextAsync(bad, "<http://example.org/s> <http://example.org/p> \"oops .");
            await window.ImportRdfFileAsync(bad);
            Assert.StartsWith("Error: Could not read bad.ttl", window.Model.Status, StringComparison.Ordinal);
            Assert.EndsWith("Nothing was imported.", window.Model.Status, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task The_rail_shows_the_tab_of_a_kind_and_the_chip_names_the_connection() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        Assert.False(window.FindControl<Button>("ConnectionChip")!.IsVisible);
        await window.Model.ConnectAsync();
        window.UpdateLayout();

        Assert.True(window.FindControl<Button>("ConnectionChip")!.IsVisible);
        Assert.Equal("Local Fuseki", window.Model.ConnectionName);
        var before = window.Model.Documents.Count;
        Click(window, "RailTypes");
        Assert.Equal(DocumentKind.Types, window.Model.ActiveDocument!.Kind);
        Assert.Contains("on", window.FindControl<Button>("RailTypes")!.Classes);
        Assert.Equal(before, window.Model.Documents.Count);

        Click(window, "RailSearch");
        Assert.Contains("on", window.FindControl<Button>("RailSearch")!.Classes);
        Assert.DoesNotContain("on", window.FindControl<Button>("RailTypes")!.Classes);

        var types = window.Model.Documents.First(d => d.Kind == DocumentKind.Types);
        Assert.False(types.CanClose);
        window.Model.CloseDocument(types);
        Click(window, "RailTypes");
        Assert.Equal(DocumentKind.Types, window.Model.ActiveDocument!.Kind);
        Assert.Equal(before, window.Model.Documents.Count);
    });

    [Fact]
    public Task Only_a_tab_with_a_twin_shows_a_close_button() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        await window.Model.ConnectAsync();
        window.UpdateLayout();
        var tabs = window.FindControl<TabControl>("Tabs")!;
        bool CloseShown(DocumentTab tab) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(
                Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(tabs).OfType<TabItem>().Single(t => ReferenceEquals(t.DataContext, tab))).OfType<Button>().Single(b => Equals(b.Content, "×")).IsVisible;

        Assert.All(window.Model.Documents, d => Assert.False(CloseShown(d)));

        var extra = window.Model.OpenDocument(DocumentKind.Canvas)!;
        window.UpdateLayout();

        Assert.True(CloseShown(extra));
        Assert.True(CloseShown(window.Model.Documents.First(d => d.Kind == DocumentKind.Canvas)));
        Assert.False(CloseShown(window.Model.Documents.First(d => d.Kind == DocumentKind.Search)));
    });

    [Fact]
    public Task Dragging_a_tab_header_onto_another_reorders_the_tabs() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        await window.Model.ConnectAsync();
        window.UpdateLayout();
        var tabs = window.FindControl<TabControl>("Tabs")!;
        Avalonia.Point Header(int index)
        {
            var item = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(tabs).OfType<TabItem>().Single(t => ReferenceEquals(t.DataContext, window.Model.Documents[index]));
            var box = item.Bounds;
            return Avalonia.VisualExtensions.TranslatePoint(item, new Avalonia.Point(Math.Min(20, box.Width / 2), box.Height / 2), window)!.Value;
        }

        var first = window.Model.Documents[0];
        var start = Header(0);
        var over = Header(2);
        window.MouseDown(start, Avalonia.Input.MouseButton.Left);
        window.MouseMove(over);
        window.MouseUp(over, Avalonia.Input.MouseButton.Left);

        Assert.Equal(2, window.Model.Documents.IndexOf(first));
        Assert.Equal(["Canvas", "Search", "Overview"], window.Model.Documents.Take(3).Select(d => d.Title));
    });

    [Fact]
    public Task Dragging_a_tab_clear_of_the_strip_opens_it_in_its_own_window_and_closing_it_puts_it_back() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        await window.Model.ConnectAsync();
        window.UpdateLayout();
        var tabs = window.FindControl<TabControl>("Tabs")!;
        var count = window.Model.Documents.Count;
        var tab = window.Model.Documents[1];
        var item = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(tabs).OfType<TabItem>().Single(t => ReferenceEquals(t.DataContext, tab));
        var start = Avalonia.VisualExtensions.TranslatePoint(item, new Avalonia.Point(20, item.Bounds.Height / 2), window)!.Value;
        var away = Avalonia.VisualExtensions.TranslatePoint(tabs, new Avalonia.Point(tabs.Bounds.Width / 2, tabs.Bounds.Height + 200), window)!.Value;

        window.MouseDown(start, Avalonia.Input.MouseButton.Left);
        window.MouseMove(away);
        window.MouseUp(away, Avalonia.Input.MouseButton.Left);

        Assert.Equal(count - 1, window.Model.Documents.Count);
        Assert.DoesNotContain(tab, window.Model.Documents);
        Assert.Same(tab, Assert.Single(window.Model.Floating));

        var floating = window.PopOut(window.Model.Documents[0])!;
        Assert.Equal(2, window.Model.Floating.Count);
        floating.Close();
        Assert.Equal(count - 1, window.Model.Documents.Count);
        Assert.Single(window.Model.Floating);
    });

    [Fact]
    public Task A_tab_in_its_own_window_comes_back_to_the_strip_when_that_window_closes() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        await window.Model.ConnectAsync();
        var count = window.Model.Documents.Count;
        var tab = window.Model.Documents[1];

        var floating = window.PopOut(tab)!;
        Assert.Equal(tab.Title, floating.Title);
        floating.Close();

        Assert.Equal(count, window.Model.Documents.Count);
        Assert.Same(tab, window.Model.ActiveDocument);
        Assert.Empty(window.Model.Floating);
    });

    [Fact]
    public void On_Linux_tool_tips_are_drawn_inside_the_window_not_in_windows_of_their_own()
    {
        Assert.True(Program.X11Options().OverlayPopups);
    }

    [Theory]
    [InlineData(1400)]
    [InlineData(900)]
    [InlineData(700)]
    public Task No_two_buttons_on_the_connection_screen_overlap(int width) => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null) { Width = width, Height = 800 };
        window.Show();
        window.UpdateLayout();
        var panel = window.FindControl<Grid>("ManagerPanel")!;
        var boxes = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<Control>()
            .Where(c => (c is Button || c is TextBox { Name: "ImportGraphBox" }) && c.IsEffectivelyVisible && c.Bounds.Width > 0)
            .Select(c => (c.Name, Rect: new Avalonia.Rect(Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(0, 0), window)!.Value, c.Bounds.Size)))
            .ToList();

        Assert.Contains(boxes, b => b.Name == "ConnectButton");
        Assert.Contains(boxes, b => b.Name == "ImportRdfButton");
        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                Assert.False(boxes[i].Rect.Intersects(boxes[j].Rect), $"{boxes[i].Name} overlaps {boxes[j].Name} at width {width}");
            }
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task The_connection_screen_has_a_fixed_window_and_the_shell_can_be_resized() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        Assert.False(window.CanResize);
        Assert.Equal((1000d, 640d), (window.Width, window.Height));

        await window.Model.ConnectAsync();
        Assert.True(window.CanResize);

        window.Width = 1300;
        window.Model.Disconnect();
        Assert.False(window.CanResize);
        Assert.Equal(1000, window.Width);
    });

    [Fact]
    public Task A_dead_endpoint_keeps_the_manager_open_and_says_why() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.ServiceUnavailable);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();

        await window.Model.ConnectAsync();

        Assert.True(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
        Assert.StartsWith("Failed:", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
    });

    [Fact]
    public Task The_password_box_hides_its_text_and_is_cleared_after_saving() => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        var password = window.FindControl<TextBox>("PasswordBox")!;
        Assert.Equal('●', password.PasswordChar);
        window.FindControl<TextBox>("UserBox")!.Text = "ada";
        password.Text = "secret";

        Click(window, "SaveButton");

        Assert.True(string.IsNullOrEmpty(password.Text));
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_failed_connection_shows_in_the_log_where_it_can_be_filtered_and_copied() => ui.Run(() =>
    {
        using var handler = new Handler(HttpStatusCode.ServiceUnavailable);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        Click(window, "SaveButton");
        Click(window, "ConnectButton");

        var log = window.Model.Log;
        Assert.Contains(log.Entries, e => e.Level == AbRdfSuite.AppCore.LogLevel.Error && e.Message.StartsWith("Failed:", StringComparison.Ordinal));
        Assert.Equal("1 error", window.FindControl<TextBlock>("ErrorCountText")!.Text);
        Assert.True(window.FindControl<Expander>("LogPanel")!.IsExpanded);
        var list = window.FindControl<ListBox>("LogList")!;
        Assert.True(list.ItemCount >= 2);

        window.FindControl<CheckBox>("ErrorsOnlyBox")!.IsChecked = true;
        Assert.Equal(1, list.ItemCount);
        Assert.Contains("[Shell] Failed:", log.ToText(), StringComparison.Ordinal);

        Click(window, "ClearLogButton");
        Assert.Equal(0, list.ItemCount);
        Assert.Equal(string.Empty, window.FindControl<TextBlock>("ErrorCountText")!.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_settings_dialog_changes_the_theme_and_the_font_size_of_the_window() => ui.Run(async () =>
    {
        using var handler = new Handler(HttpStatusCode.OK);
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();
        var dialog = new SettingsDialog(window.Model.Settings);
        Assert.Equal("System", Named<ComboBox>(dialog, "ThemeBox").SelectedItem);
        Assert.Equal(14, Named<NumericUpDown>(dialog, "FontSizeBox").Value);

        window.Model.ApplySettings(new AbRdfSuite.AppCore.AppSettings("http://example.org/ont#", "Dark", 20, 50));
        Assert.Equal(20, window.FontSize);
        Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, Avalonia.Application.Current!.RequestedThemeVariant);
        window.Model.ApplySettings(new AbRdfSuite.AppCore.AppSettings(string.Empty, "System", 14, 100));
        Assert.Equal(Avalonia.Styling.ThemeVariant.Default, Avalonia.Application.Current.RequestedThemeVariant);
        await Task.CompletedTask;
    });

    private static T Named<T>(Control root, string name)
        where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>().Single(c => c.Name == name);

    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent("{\"head\":{},\"boolean\":true}", Encoding.UTF8, "application/sparql-results+json"),
            });
    }
}
