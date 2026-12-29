using Avalonia;
using Avalonia.Controls;

namespace AbRdfSuite.Ui;

/// <summary>The toolbar every page uses (ADR 0011): the content on the left (create and edit, then view tools, in groups), and <see cref="RightContent"/> on the right (file and export).</summary>
public sealed class PageToolbar : ContentControl
{
    /// <summary>The content on the right edge, for file and export actions.</summary>
    public static readonly StyledProperty<object?> RightContentProperty = AvaloniaProperty.Register<PageToolbar, object?>(nameof(RightContent));

    /// <summary>Gets or sets the content on the right edge.</summary>
    public object? RightContent
    {
        get => GetValue(RightContentProperty);
        set => SetValue(RightContentProperty, value);
    }
}
