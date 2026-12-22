using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AbRdfSuite.Ui;

/// <summary>What a page shows when it has nothing to show yet (ADR 0011): an icon, a one-line title, one line of help and, if wanted, one action.</summary>
public sealed class EmptyState : TemplatedControl
{
    /// <summary>The icon geometry from <c>Icons.axaml</c>.</summary>
    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<EmptyState, Geometry?>(nameof(Icon));

    /// <summary>The one-line title.</summary>
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Title));

    /// <summary>One line of help.</summary>
    public static readonly StyledProperty<string?> HelpProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Help));

    /// <summary>An optional action, usually one button.</summary>
    public static readonly StyledProperty<object?> ActionProperty = AvaloniaProperty.Register<EmptyState, object?>(nameof(Action));

    /// <summary>Gets or sets the icon geometry.</summary>
    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Gets or sets the title.</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Gets or sets the help line.</summary>
    public string? Help
    {
        get => GetValue(HelpProperty);
        set => SetValue(HelpProperty, value);
    }

    /// <summary>Gets or sets the action.</summary>
    public object? Action
    {
        get => GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }
}
