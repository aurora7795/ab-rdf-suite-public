using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace AbRdfSuite.AppCore;

/// <summary>
/// Reads view files saved by the first Morse, which wrote a <c>MorseView</c> document with one <c>ViewElement</c>
/// for each entity. Only the entity and its place are kept; the view is then a <see cref="SavedView"/> like any other.
/// </summary>
public static class LegacyViewFile
{
    private const double LegacyBoxHeight = 46;

    /// <summary>Tells whether the start of a file looks like a legacy view document.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns><see langword="true"/> when it starts like XML.</returns>
    public static bool LooksLikeXml(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n').StartsWith('<');
    }

    /// <summary>Reads a legacy view.</summary>
    /// <param name="text">The XML text.</param>
    /// <param name="fallbackName">The name to use when the document has none, usually the file name.</param>
    /// <returns>The view; each entity is placed with its centre where the legacy box's centre was.</returns>
    /// <exception cref="FormatException">The text is not a legacy view document.</exception>
    public static SavedView Parse(string text, string fallbackName)
    {
        ArgumentNullException.ThrowIfNull(text);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new FormatException("This is not a Morse view file: " + ex.Message, ex);
        }

        if (document.Root is not { } root || root.Name.LocalName != "MorseView")
        {
            throw new FormatException("This is not a Morse view file.");
        }

        var entities = new List<ViewEntity>();
        foreach (var element in root.Descendants().Where(e => e.Name.LocalName == "ViewElement"))
        {
            var entityNamespace = Text(element, "EntityNamespace");
            var uid = Text(element, "EntityUid");
            if (uid.Length == 0)
            {
                continue;
            }

            var left = Number(element, "XCoOrd");
            var top = Number(element, "YCoOrd");
            var size = Number(element, "Size");
            entities.Add(new ViewEntity(entityNamespace + uid, Math.Round(left + (size / 2), 1), Math.Round(top + (LegacyBoxHeight / 2), 1)));
        }

        var name = Text(root, "ViewName");
        return new SavedView(name.Length > 0 ? name : fallbackName, entities);
    }

    private static string Text(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? string.Empty;

    private static double Number(XElement parent, string name) =>
        double.TryParse(Text(parent, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
