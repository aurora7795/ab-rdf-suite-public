namespace AbRdfSuite.AppCore;

/// <summary>Splits entity IRIs the way the entity store names them: a namespace that ends in a separator, then the identifier.</summary>
internal static class EntityIris
{
    /// <summary>Splits an entity IRI at its last <c>/</c> or <c>#</c>, or at its last <c>:</c> when it has neither (<c>urn:ariadne:e1</c>).</summary>
    /// <param name="iri">The entity IRI.</param>
    /// <returns>The namespace, with its separator, and the identifier.</returns>
    public static (string Namespace, string Uid) Split(string iri)
    {
        ArgumentNullException.ThrowIfNull(iri);
        var cut = iri.LastIndexOfAny(['/', '#']);
        if (cut < 0)
        {
            cut = iri.LastIndexOf(':');
        }

        cut++;
        return (iri[..cut], iri[cut..]);
    }
}
