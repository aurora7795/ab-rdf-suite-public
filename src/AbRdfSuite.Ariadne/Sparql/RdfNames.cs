using System.Diagnostics.CodeAnalysis;

namespace AbRdfSuite.Ariadne.Sparql;

/// <summary>Helpers for the entity/link vocabulary: splitting IRIs into namespace and local name, and recognising blank nodes and typed literals. Ported from the legacy <c>AriadneTools</c>.</summary>
public static class RdfNames
{
    /// <summary>Returns <see langword="true"/> when the text is an absolute IRI.</summary>
    /// <param name="text">The text to test.</param>
    /// <returns>Whether it is an absolute IRI.</returns>
    public static bool IsAbsoluteIri(string? text) => Uri.TryCreate(text, UriKind.Absolute, out _);

    /// <summary>Returns <see langword="true"/> when the text is a blank node label (<c>_:x</c>).</summary>
    /// <param name="text">The text to test.</param>
    /// <returns>Whether it is a blank node label.</returns>
    public static bool IsBlankNode(string? text) => text is not null && text.StartsWith("_:", StringComparison.Ordinal);

    /// <summary>Splits an IRI at the last <c>#</c>, or failing that the last <c>/</c>.</summary>
    /// <param name="iri">An absolute IRI.</param>
    /// <returns>The namespace (including its trailing separator) and the local name.</returns>
    /// <exception cref="ArgumentException">The text is not an absolute IRI.</exception>
    public static (string Namespace, string LocalName) SplitIri(string iri)
    {
        if (!IsAbsoluteIri(iri))
        {
            throw new ArgumentException($"'{iri}' is not an absolute IRI.", nameof(iri));
        }

        var hash = iri.LastIndexOf('#');
        var cut = hash >= 0 ? hash : iri.LastIndexOf('/');

        // A "/" that belongs to the scheme ("http://") is not a separator.
        var authorityStart = iri.IndexOf("://", StringComparison.Ordinal);
        if (cut < 0 || (hash < 0 && authorityStart >= 0 && cut <= authorityStart + 2))
        {
            return (iri, string.Empty);
        }

        return (iri[..(cut + 1)], iri[(cut + 1)..]);
    }

    /// <summary>Splits <c>lexical^^datatype</c> into its parts. The datatype may be wrapped in quotes or angle brackets.</summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="lexical">The part before <c>^^</c>.</param>
    /// <param name="datatypeIri">The datatype IRI.</param>
    /// <returns><see langword="true"/> when the text has a valid datatype part.</returns>
    public static bool TryParseTypedLiteral(string? text, [NotNullWhen(true)] out string? lexical, [NotNullWhen(true)] out string? datatypeIri)
    {
        lexical = null;
        datatypeIri = null;
        if (text is null)
        {
            return false;
        }

        var index = text.LastIndexOf("^^", StringComparison.Ordinal);
        if (index < 0)
        {
            return false;
        }

        var datatype = text[(index + 2)..].Trim().Trim('"', '<', '>');
        if (!IsAbsoluteIri(datatype))
        {
            return false;
        }

        lexical = text[..index];
        datatypeIri = datatype;
        return true;
    }
}
