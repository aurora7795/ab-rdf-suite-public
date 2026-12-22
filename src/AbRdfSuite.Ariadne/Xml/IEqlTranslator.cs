namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Turns one EQL statement into the Ariadne XML that <see cref="AriadneXmlExecutor"/> runs.
/// </summary>
/// <remarks>
/// <see cref="Eql.EqlTranslator"/> implements this with the EQL parser. A translator that is also an <see cref="IEqlCompiler"/>
/// is run from the syntax tree and not through this XML (ADR 0009); one that is only this interface still goes through XML.
/// </remarks>
public interface IEqlTranslator
{
    /// <summary>Translates one statement.</summary>
    /// <param name="statement">One EQL statement, with its closing semicolon.</param>
    /// <returns>The Ariadne XML document for the statement.</returns>
    string ToXml(string statement);
}
