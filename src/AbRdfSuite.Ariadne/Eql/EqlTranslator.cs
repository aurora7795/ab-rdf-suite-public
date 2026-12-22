using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>Translates EQL to Ariadne XML with <see cref="EqlParser"/>.</summary>
public sealed class EqlTranslator : IEqlTranslator
{
    /// <inheritdoc/>
    public string ToXml(string statement) => EqlParser.Parse(statement);
}
