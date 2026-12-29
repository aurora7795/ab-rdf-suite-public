using AbRdfSuite.AppCore;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Xunit;

namespace AbRdfSuite.Morse.Tests;

/// <summary>Pressing Test in the connection screen when the store is slow, hung, or the local file is damaged (#218, #228).</summary>
[Collection("Headless")]
public sealed class ConnectionFailureViewTests(HeadlessFixture ui)
{
    private sealed class TimeoutHandler : HttpMessageHandler
    {
        // HttpClient reports its own timeout as a cancelled task with a TimeoutException inside; nobody cancelled anything.
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.", new TimeoutException()));
    }

    private static async Task<string> PressTestAsync(MainWindow window)
    {
        var status = window.FindControl<TextBlock>("StatusText")!;
        window.FindControl<Button>("TestButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (var i = 0; i < 200 && (status.Text is null || status.Text.StartsWith("Testing", StringComparison.Ordinal)); i++)
        {
            await Task.Delay(25);
        }

        return status.Text ?? string.Empty;
    }

    [Fact]
    public Task Test_on_an_endpoint_that_times_out_says_it_did_not_answer_in_time() => ui.Run(async () =>
    {
        using var handler = new TimeoutHandler();
        var window = new MainWindow(new InMemoryCredentialStore(), handler, null);
        window.Show();

        Assert.Equal("Failed: The endpoint did not answer in time.", await PressTestAsync(window));
        Assert.True(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
    });

    [Fact]
    public Task Test_on_a_damaged_local_file_reports_the_error_and_Morse_carries_on() => ui.Run(async () =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "abrdf-damaged-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var damaged = Path.Combine(folder, "damaged.nq");
            await File.WriteAllTextAsync(damaged, "this is not n-quads");
            var window = new MainWindow(new InMemoryCredentialStore(), null, null);
            window.Show();
            window.Model.UseFile(damaged);

            var status = await PressTestAsync(window);

            Assert.StartsWith("Failed: ", status, StringComparison.Ordinal);
            Assert.True(window.FindControl<Grid>("ManagerPanel")!.IsVisible);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });
}
