namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Turns one EQL statement into the Ariadne XML that <see cref="AriadneXmlExecutor"/> runs.
/// </summary>
/// <remarks>
/// The EQL grammar lives in a separate project (the legacy <c>EQL_CSharp</c> parser) and is ported in milestone M3.
/// This interface is the seam: until then callers supply their own translator, or run XML directly.
/// </remarks>
public interface IEqlTranslator
{
    /// <summary>Translates one statement.</summary>
    /// <param name="statement">One EQL statement, with its closing semicolon.</param>
    /// <returns>The Ariadne XML document for the statement.</returns>
    string ToXml(string statement);
}
