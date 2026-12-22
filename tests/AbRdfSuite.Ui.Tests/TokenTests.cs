using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Xunit;

namespace AbRdfSuite.Ui.Tests;

[Collection("Headless")]
public sealed class TokenTests(HeadlessFixture ui)
{
    private static readonly string[] Brushes =
    [
        "UiBg0", "UiBg1", "UiBg2", "UiBorder", "UiText", "UiText2", "UiText3", "UiAccent", "UiAccentFg", "UiAccentSoft", "UiDanger", "UiSuccess",
        "UiType1", "UiType2", "UiType3", "UiType4", "UiType5", "UiType6", "UiType7", "UiType8",
    ];

    private static readonly string[] Icons =
    [
        "IconCanvas", "IconSearch", "IconReports", "IconEql", "IconTypes", "IconPlus", "IconClose", "IconCheck", "IconChevronDown", "IconLink",
        "IconEdit", "IconDelete", "IconExpand", "IconLayout", "IconRefresh", "IconSave", "IconOpen", "IconExport", "IconPlay", "IconStop",
        "IconCopy", "IconHistory", "IconSettings", "IconInfo", "IconDisconnect", "IconMore",
    ];

    private static object? Find(ThemeVariant theme, string key)
    {
        Application.Current!.TryGetResource(key, theme, out var value);
        return value;
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public Task Every_colour_token_resolves_to_a_brush_in_both_themes(string name) => ui.Run(() =>
    {
        var theme = name == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        foreach (var key in Brushes)
        {
            Assert.True(Find(theme, key) is ISolidColorBrush, $"{key} missing in {name}");
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task The_themes_differ_and_sizes_and_fonts_resolve() => ui.Run(() =>
    {
        Assert.NotEqual(((ISolidColorBrush)Find(ThemeVariant.Dark, "UiBg0")!).Color, ((ISolidColorBrush)Find(ThemeVariant.Light, "UiBg0")!).Color);
        Assert.Equal(13.0, Find(ThemeVariant.Dark, "UiFontSizeBody"));
        Assert.Equal(28.0, Find(ThemeVariant.Light, "UiControlHeight"));
        Assert.IsType<FontFamily>(Find(ThemeVariant.Dark, "UiFont"));
        Assert.IsType<CornerRadius>(Find(ThemeVariant.Dark, "UiRadiusMd"));
        foreach (var key in Icons)
        {
            Assert.True(Find(ThemeVariant.Dark, key) is Geometry, $"{key} missing");
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task A_sample_page_renders_with_the_tokens_in_both_themes() => ui.Run(() =>
    {
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            var icon = new Icon { Width = 18, Height = 18 };
            icon.Bind(Icon.DataProperty, icon.GetResourceObservable("IconSearch"));
            icon.Bind(Icon.ForegroundProperty, icon.GetResourceObservable("UiText"));
            var panel = new Border
            {
                Width = 200,
                Height = 60,
                Child = icon,
            };
            panel.Bind(Border.BackgroundProperty, panel.GetResourceObservable("UiBg1"));
            var window = new Window { Width = 200, Height = 60, Content = panel };
            window.Show();
            Assert.NotNull(icon.Data);
            Assert.NotNull(icon.Foreground);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            window.Close();
        }

        return Task.CompletedTask;
    });
}
