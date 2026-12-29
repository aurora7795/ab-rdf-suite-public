using AbRdfSuite.Ariadne.Eql;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Turns one EQL statement into a syntax tree that <see cref="EqlExecutor"/> runs. <see cref="EqlTranslator"/> is the implementation.
/// </summary>
public interface IEqlCompiler
{
    /// <summary>Parses one statement.</summary>
    /// <param name="statement">One EQL statement, with its closing semicolon.</param>
    /// <returns>The syntax tree.</returns>
    EqlStatement Compile(string statement);
}
