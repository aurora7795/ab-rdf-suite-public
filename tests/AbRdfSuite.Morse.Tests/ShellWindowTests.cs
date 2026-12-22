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
        Assert.Equal("Local Fuseki", window.FindControl<TextBlock>("ConnectedName")!.Text);

        Click(window, "DisconnectButton");

        Assert.True(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
        Assert.False(window.Model.IsConnected);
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

    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent("{\"head\":{},\"boolean\":true}", Encoding.UTF8, "application/sparql-results+json"),
            });
    }
}
