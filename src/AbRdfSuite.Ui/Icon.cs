using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace AbRdfSuite.Ui;

/// <summary>An outline icon: a 24 x 24 geometry from <c>Icons.axaml</c>, stroked with the inherited foreground and scaled to the control's size.</summary>
public sealed class Icon : Control
{
    /// <summary>The geometry, drawn on a 24 x 24 grid.</summary>
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    /// <summary>The stroke brush; inherits the text colour of the parent (so a button colours its icon).</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    /// <summary>The stroke thickness on the 24 x 24 grid.</summary>
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<Icon, double>(nameof(Thickness), 1.6);

    private const double Grid = 24;

    static Icon()
    {
        AffectsRender<Icon>(DataProperty, ForegroundProperty, ThicknessProperty);
        AffectsMeasure<Icon>(WidthProperty, HeightProperty);
    }

    /// <summary>Gets or sets the geometry.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Gets or sets the stroke brush.</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Gets or sets the stroke thickness.</summary>
    public double Thickness
    {
        get => GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsNaN(Width) ? 18 : Width, double.IsNaN(Height) ? 18 : Height);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        if (Data is null)
        {
            return;
        }

        var scale = Math.Min(Bounds.Width, Bounds.Height) / Grid;
        var pen = new Pen(Foreground ?? Brushes.Gray, Thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(null, pen, Data);
        }
    }
}
