using System.Globalization;
using System.Text;

namespace AbRdfSuite.Ariadne.Sparql;

/// <summary>
/// Safe construction of SPARQL 1.1 terms. All user-supplied text must pass through these helpers
/// instead of string concatenation, which the legacy engine used and which allowed query injection.
/// </summary>
public static class SparqlTerms
{
    private const string XsdString = "http://www.w3.org/2001/XMLSchema#string";
    private const string IllegalIriCharacters = "<>\"{}|^`\\";

    /// <summary>Formats an absolute IRI as <c>&lt;iri&gt;</c>.</summary>
    /// <param name="iri">The IRI text.</param>
    /// <returns>The IRI reference term.</returns>
    /// <exception cref="ArgumentException">The text is not an absolute IRI or contains characters that are illegal in an IRIREF.</exception>
    public static string Iri(string iri)
    {
        ArgumentNullException.ThrowIfNull(iri);
        if (!Uri.TryCreate(iri, UriKind.Absolute, out _) || ContainsIllegalIriCharacter(iri))
        {
            throw new ArgumentException($"'{iri}' is not a valid absolute IRI.", nameof(iri));
        }

        return "<" + iri + ">";
    }

    /// <summary>Formats a plain string literal, escaping quotes, backslashes and control characters.</summary>
    /// <param name="value">The lexical value.</param>
    /// <returns>The literal term.</returns>
    public static string Literal(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return "\"" + Escape(value) + "\"";
    }

    /// <summary>Formats a language-tagged literal.</summary>
    /// <param name="value">The lexical value.</param>
    /// <param name="languageTag">A BCP 47 tag such as <c>en</c> or <c>en-GB</c>.</param>
    /// <returns>The literal term.</returns>
    /// <exception cref="ArgumentException">The tag is empty or contains characters other than letters, digits and hyphens.</exception>
    public static string Literal(string value, string languageTag)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrEmpty(languageTag);
        if (!languageTag.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') || languageTag.StartsWith('-'))
        {
            throw new ArgumentException($"'{languageTag}' is not a valid language tag.", nameof(languageTag));
        }

        return Literal(value) + "@" + languageTag;
    }

    /// <summary>Formats a typed literal.</summary>
    /// <param name="value">The lexical value.</param>
    /// <param name="datatypeIri">The datatype IRI, for example <c>http://www.w3.org/2001/XMLSchema#integer</c>.</param>
    /// <returns>The literal term. <c>xsd:string</c> is emitted as a plain literal.</returns>
    public static string TypedLiteral(string value, string datatypeIri)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(datatypeIri);
        return string.Equals(datatypeIri, XsdString, StringComparison.Ordinal)
            ? Literal(value)
            : Literal(value) + "^^" + Iri(datatypeIri);
    }

    /// <summary>Formats a variable, validating the name.</summary>
    /// <param name="name">The name without the leading <c>?</c>.</param>
    /// <returns>The variable term.</returns>
    /// <exception cref="ArgumentException">The name is empty or contains characters other than letters, digits and underscores.</exception>
    public static string Variable(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (!name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            throw new ArgumentException($"'{name}' is not a valid variable name.", nameof(name));
        }

        return "?" + name;
    }

    /// <summary>Formats a blank node label.</summary>
    /// <param name="label">The label, with or without the leading <c>_:</c>.</param>
    /// <returns>The blank node term.</returns>
    /// <exception cref="ArgumentException">The label is empty or contains characters other than letters, digits, underscores and hyphens.</exception>
    public static string BlankNode(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        var name = label.StartsWith("_:", StringComparison.Ordinal) ? label[2..] : label;
        if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
        {
            throw new ArgumentException($"'{label}' is not a valid blank node label.", nameof(label));
        }

        return "_:" + name;
    }

    /// <summary>Formats a number as an <c>xsd:integer</c> typed literal using the invariant culture.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The typed literal.</returns>
    public static string IntegerLiteral(long value) =>
        TypedLiteral(value.ToString(CultureInfo.InvariantCulture), "http://www.w3.org/2001/XMLSchema#integer");

    private static bool ContainsIllegalIriCharacter(string iri) =>
        iri.Any(c => c <= ' ' || IllegalIriCharacters.Contains(c, StringComparison.Ordinal));

    private static string Escape(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': builder.Append("\\\\"); break;
                case '"': builder.Append("\\\""); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                default: builder.Append(c); break;
            }
        }

        return builder.ToString();
    }
}
