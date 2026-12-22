using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AbRdfSuite.Ui;

/// <summary>A name and a value shown by the inspector.</summary>
/// <param name="Name">The attribute or link name.</param>
/// <param name="Value">The value, or the entity at the other end of a link.</param>
public sealed record InspectorRow(string Name, string Value);

/// <summary>The panel that describes the selected entity or link (ADR 0011): a type chip and a title, its attributes, its links and its identifier; an empty state when nothing is selected.</summary>
public sealed class EntityInspector : TemplatedControl
{
    /// <summary>The title, usually the entity label. Empty means nothing is selected.</summary>
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<EntityInspector, string?>(nameof(Title));

    /// <summary>The type name shown on the chip.</summary>
    public static readonly StyledProperty<string?> TypeTextProperty = AvaloniaProperty.Register<EntityInspector, string?>(nameof(TypeText));

    /// <summary>The colour of the chip, the type colour.</summary>
    public static readonly StyledProperty<IBrush?> TypeBrushProperty = AvaloniaProperty.Register<EntityInspector, IBrush?>(nameof(TypeBrush));

    /// <summary>The attributes.</summary>
    public static readonly StyledProperty<IEnumerable<InspectorRow>?> AttributesProperty = AvaloniaProperty.Register<EntityInspector, IEnumerable<InspectorRow>?>(nameof(Attributes));

    /// <summary>The links, name and the entity at the other end.</summary>
    public static readonly StyledProperty<IEnumerable<InspectorRow>?> LinksProperty = AvaloniaProperty.Register<EntityInspector, IEnumerable<InspectorRow>?>(nameof(Links));

    /// <summary>The identifier of the entity.</summary>
    public static readonly StyledProperty<string?> IdentifierProperty = AvaloniaProperty.Register<EntityInspector, string?>(nameof(Identifier));

    /// <summary>Whether something is selected (the title is not empty); a read-only convenience for the template.</summary>
    public static readonly DirectProperty<EntityInspector, bool> HasSelectionProperty = AvaloniaProperty.RegisterDirect<EntityInspector, bool>(nameof(HasSelection), o => o.HasSelection);

    private bool hasSelection;

    static EntityInspector() => TitleProperty.Changed.AddClassHandler<EntityInspector>((o, _) => o.SetAndRaise(HasSelectionProperty, ref o.hasSelection, !string.IsNullOrEmpty(o.Title)));

    /// <summary>Gets or sets the title.</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Gets or sets the type name.</summary>
    public string? TypeText
    {
        get => GetValue(TypeTextProperty);
        set => SetValue(TypeTextProperty, value);
    }

    /// <summary>Gets or sets the chip colour.</summary>
    public IBrush? TypeBrush
    {
        get => GetValue(TypeBrushProperty);
        set => SetValue(TypeBrushProperty, value);
    }

    /// <summary>Gets or sets the attributes.</summary>
    public IEnumerable<InspectorRow>? Attributes
    {
        get => GetValue(AttributesProperty);
        set => SetValue(AttributesProperty, value);
    }

    /// <summary>Gets or sets the links.</summary>
    public IEnumerable<InspectorRow>? Links
    {
        get => GetValue(LinksProperty);
        set => SetValue(LinksProperty, value);
    }

    /// <summary>Gets or sets the identifier.</summary>
    public string? Identifier
    {
        get => GetValue(IdentifierProperty);
        set => SetValue(IdentifierProperty, value);
    }

    /// <summary>Gets a value indicating whether something is selected.</summary>
    public bool HasSelection => hasSelection;

    /// <summary>Clears everything, so the empty state shows.</summary>
    public void Clear()
    {
        Title = null;
        TypeText = null;
        TypeBrush = null;
        Attributes = null;
        Links = null;
        Identifier = null;
    }
}
