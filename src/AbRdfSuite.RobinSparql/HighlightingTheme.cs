using Avalonia.Media;
using AvaloniaEdit.Highlighting;

namespace AbRdfSuite.RobinSparql;

/// <summary>
/// Makes syntax highlighting readable in both themes. The colour files are written for a light background; on a dark one
/// the dark reds and blues disappear, so on dark each colour keeps its hue but is moved to a lighter value. On light the colours are used as written.
/// </summary>
internal static class HighlightingTheme
{
    private static readonly Dictionary<HighlightingColor, Color?> Originals = new(ReferenceEqualityComparer.Instance);

    /// <summary>Recolours every named colour of a highlighting definition for the theme.</summary>
    /// <param name="definition">The definition (shared, so this changes it for every editor using it).</param>
    /// <param name="dark">Whether the background is dark.</param>
    internal static void Apply(IHighlightingDefinition definition, bool dark)
    {
        foreach (var colour in definition.NamedHighlightingColors)
        {
            if (!Originals.TryGetValue(colour, out var original))
            {
                original = (colour.Foreground as SimpleHighlightingBrush)?.GetBrush(null) is ISolidColorBrush solid ? solid.Color : null;
                Originals[colour] = original;
            }

            if (original is { } source)
            {
                colour.Foreground = new SimpleHighlightingBrush(Adjust(source, dark));
            }
        }
    }

    /// <summary>Moves a colour to a lightness that reads on the background, keeping its hue.</summary>
    /// <param name="colour">The colour as written for a light background.</param>
    /// <param name="dark">Whether the background is dark.</param>
    /// <returns>The colour to draw with.</returns>
    internal static Color Adjust(Color colour, bool dark)
    {
        if (!dark)
        {
            return colour;
        }

        var hsl = new HslColor(colour);
        return new HslColor(colour.A / 255.0, hsl.H, Math.Min(hsl.S, 0.85), Math.Max(hsl.L, 0.68)).ToRgb();
    }
}
