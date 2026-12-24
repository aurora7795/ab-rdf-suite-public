using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>Parses EQL with <see cref="EqlParser"/> and gives <see cref="AriadneSession"/> the syntax tree to run.</summary>
public sealed class EqlTranslator : IEqlCompiler
{
    /// <inheritdoc/>
    public EqlStatement Compile(string statement) => EqlParser.ParseStatement(statement);
}
