using AbRdfSuite.AppCore;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AbRdfSuite.Morse;

/// <summary>Converters for the palette: a colour per type, and the picture a user chose for it.</summary>
public static class CanvasConverters
{
    /// <summary>Gets the picture store the converters read from. Set by the canvas view.</summary>
    internal static TypeImageStore? Store { get; set; }

    /// <summary>A brush with the colour of a type.</summary>
    public static readonly IValueConverter Swatch = new FuncValueConverter<EntityTypeInfo?, IBrush?>(
        type => type is null ? null : new SolidColorBrush(Color.Parse(TypeImageStore.ColourFor(type.Name))));

    /// <summary>The picture of a type, or nothing.</summary>
    public static readonly IValueConverter Picture = new FuncValueConverter<EntityTypeInfo?, IImage?>(
        type => type is null ? null : LoadPicture(type.Namespace + type.Name));

    /// <summary>Loads the picture of a type from the current store.</summary>
    /// <param name="typeIri">The full IRI of the type.</param>
    /// <returns>The picture, or <see langword="null"/> when there is none or it cannot be read.</returns>
    internal static IImage? LoadPicture(string typeIri)
    {
        try
        {
            return Store?.Get(typeIri) is { } path ? new Bitmap(path) : null;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }
}
