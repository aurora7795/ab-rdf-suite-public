using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>
/// Parses EQL with <see cref="EqlParser"/>. As an <see cref="IEqlCompiler"/> it gives <see cref="AriadneSession"/> the syntax tree to run
/// directly; as an <see cref="IEqlTranslator"/> it still writes the legacy XML, for callers that want the XML form.
/// </summary>
public sealed class EqlTranslator : IEqlTranslator, IEqlCompiler
{
    /// <inheritdoc/>
    public string ToXml(string statement) => EqlParser.Parse(statement);

    /// <inheritdoc/>
    public EqlStatement Compile(string statement) => EqlParser.ParseStatement(statement);
}
