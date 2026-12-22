namespace AbRdfSuite.Ariadne.Model;

/// <summary>A namespace and identifier pair that names an entity type, link type or attribute type.</summary>
/// <param name="UriNamespace">The namespace part, usually ending in <c>#</c> or <c>/</c>.</param>
/// <param name="UriIdentifier">The local identifier within the namespace.</param>
public sealed record SemanticUri(string UriNamespace, string UriIdentifier)
{
    /// <summary>Gets the namespace and identifier joined into a single IRI string.</summary>
    public string FullUri => UriNamespace + UriIdentifier;

    /// <inheritdoc />
    public override string ToString() => FullUri;
}
