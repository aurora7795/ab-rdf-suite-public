using System.Text;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>Splits a script of EQL statements.</summary>
public static class EqlStatements
{
    /// <summary>Splits a script at semicolons that are not inside single or double quotes.</summary>
    /// <param name="script">One or more statements separated by semicolons.</param>
    /// <returns>The non-empty statements, trimmed, each ending with a semicolon.</returns>
    /// <remarks>The legacy splitter cut at every semicolon, which broke values such as <c>'a;b'</c>.</remarks>
    public static IReadOnlyList<string> Split(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var statements = new List<string>();
        var current = new StringBuilder();
        char? quote = null;
        foreach (var c in script)
        {
            if (quote is null && c == ';')
            {
                Flush(current, statements);
                continue;
            }

            if (quote is null && (c == '\'' || c == '"'))
            {
                quote = c;
            }
            else if (c == quote)
            {
                quote = null;
            }

            current.Append(c == '\r' || c == '\n' ? ' ' : c);
        }

        Flush(current, statements);
        return statements;
    }

    private static void Flush(StringBuilder current, List<string> statements)
    {
        var text = current.ToString().Trim();
        current.Clear();
        if (text.Length > 0)
        {
            statements.Add(text + ";");
        }
    }
}
