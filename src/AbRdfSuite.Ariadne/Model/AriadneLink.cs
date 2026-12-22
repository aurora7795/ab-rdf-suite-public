namespace AbRdfSuite.Ariadne.Model;

/// <summary>A link between two entities: an instance of an <see cref="AriadneLinkType"/>.</summary>
public class AriadneLink
{
    /// <summary>Initializes a new instance of the <see cref="AriadneLink"/> class.</summary>
    public AriadneLink()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneLink"/> class.</summary>
    /// <param name="fromNamespace">The namespace of the source entity.</param>
    /// <param name="fromUid">The identifier of the source entity.</param>
    /// <param name="toNamespace">The namespace of the target entity.</param>
    /// <param name="toUid">The identifier of the target entity.</param>
    /// <param name="linkDescriptionNamespace">The namespace of the link type.</param>
    /// <param name="linkDescription">The name of the link type.</param>
    /// <exception cref="ArgumentException">A parameter is null, empty or whitespace.</exception>
    public AriadneLink(
        string fromNamespace,
        string fromUid,
        string toNamespace,
        string toUid,
        string linkDescriptionNamespace,
        string linkDescription)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(fromUid);
        ArgumentException.ThrowIfNullOrWhiteSpace(toNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(toUid);
        ArgumentException.ThrowIfNullOrWhiteSpace(linkDescriptionNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(linkDescription);
        FromNamespace = fromNamespace;
        FromUid = fromUid;
        ToNamespace = toNamespace;
        ToUid = toUid;
        NamespaceParam = linkDescriptionNamespace;
        LinkDescription = linkDescription;
    }

    /// <summary>Gets or sets the namespace of the link type.</summary>
    public string NamespaceParam { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the link type.</summary>
    public string LinkDescription { get; set; } = string.Empty;

    /// <summary>Gets or sets the identifier of the source entity.</summary>
    public string FromUid { get; set; } = string.Empty;

    /// <summary>Gets or sets the identifier of the target entity.</summary>
    public string ToUid { get; set; } = string.Empty;

    /// <summary>Gets or sets the namespace of the source entity.</summary>
    public string FromNamespace { get; set; } = string.Empty;

    /// <summary>Gets or sets the namespace of the target entity.</summary>
    public string ToNamespace { get; set; } = string.Empty;
}
