using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Skia;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Xunit;

namespace AbRdfSuite.Ui.Tests;

public sealed class TestApp : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://AbRdfSuite.Ui/")) { Source = new Uri("avares://AbRdfSuite.Ui/SuiteTheme.axaml") });
    }
}

/// <summary>One headless Avalonia session for all tests; each test dispatches into its UI thread.</summary>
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
