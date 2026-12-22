using AbRdfSuite.Ariadne.Eql;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Turns one EQL statement into a syntax tree that <see cref="EqlExecutor"/> runs directly. A translator that implements this
/// as well as <see cref="IEqlTranslator"/> makes <see cref="AriadneSession"/> skip the XML form.
/// </summary>
public interface IEqlCompiler
{
    /// <summary>Parses one statement.</summary>
    /// <param name="statement">One EQL statement, with its closing semicolon.</param>
    /// <returns>The syntax tree.</returns>
    EqlStatement Compile(string statement);
}
