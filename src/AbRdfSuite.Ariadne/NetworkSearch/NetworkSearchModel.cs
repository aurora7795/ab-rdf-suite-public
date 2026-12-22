using AbRdfSuite.Ariadne.Model;

namespace AbRdfSuite.Ariadne.NetworkSearch;

/// <summary>A condition on one attribute of an entity in a network search.</summary>
/// <param name="Attribute">The attribute IRI, a local name resolved in the entity type's namespace, or <c>*</c> for any attribute.</param>
/// <param name="Operator">The comparison. <see cref="AriadneOperator.Equality"/> and <see cref="AriadneOperator.Like"/> match strings as regular expressions, as the legacy engine did.</param>
/// <param name="Value">The value to compare with.</param>
public sealed record NetworkSearchCondition(string Attribute, AriadneOperator Operator, string Value);

/// <summary>One entity that the network must contain.</summary>
public sealed class NetworkSearchEntity
{
    /// <summary>Gets or sets the name that links use to refer to the entity.</summary>
    public string Alias { get; set; } = string.Empty;

    /// <summary>Gets or sets the entity type IRI, or <c>*</c> for any entity.</summary>
    public string EntityType { get; set; } = "*";

    /// <summary>Gets the conditions the entity must meet.</summary>
    public IList<NetworkSearchCondition> Conditions { get; } = [];
}

/// <summary>A link, or a chain of links, between two entities of a network search.</summary>
public sealed class NetworkSearchLink
{
    /// <summary>Gets or sets the alias of the entity the link starts at.</summary>
    public string FromAlias { get; set; } = string.Empty;

    /// <summary>Gets or sets the alias of the entity the link ends at.</summary>
    public string ToAlias { get; set; } = string.Empty;

    /// <summary>Gets or sets the link type IRI, or <c>*</c> for any link type. Ignored for elastic links, which always match any.</summary>
    public string Description { get; set; } = "*";

    /// <summary>Gets or sets a value indicating whether the link may be followed in either direction.</summary>
    public bool NonDirectional { get; set; }

    /// <summary>Gets or sets a value indicating whether the link is a chain of up to <see cref="MaximumHops"/> links through other entities.</summary>
    public bool IsElastic { get; set; }

    /// <summary>Gets or sets the longest chain of an elastic link.</summary>
    public int MaximumHops { get; set; } = 1;
}

/// <summary>A network search: entities and the links between them.</summary>
public sealed class NetworkSearchQuery
{
    /// <summary>Gets or sets the namespace used for entity types and link types that are not IRIs.</summary>
    public string Namespace { get; set; } = string.Empty;

    /// <summary>Gets the entities of the network.</summary>
    public IList<NetworkSearchEntity> Entities { get; } = [];

    /// <summary>Gets the links of the network, fixed and elastic.</summary>
    public IList<NetworkSearchLink> Links { get; } = [];
}

/// <summary>An entity in a network search result.</summary>
/// <param name="Iri">The entity IRI.</param>
/// <param name="Label">Its <c>rdfs:label</c>, or an empty string.</param>
public sealed record NetworkResultEntity(string Iri, string Label);

/// <summary>A link in a network search result.</summary>
/// <param name="FromIri">The IRI of the entity the link starts at.</param>
/// <param name="ToIri">The IRI of the entity it ends at.</param>
/// <param name="Description">The local name of the link type.</param>
public sealed record NetworkResultLink(string FromIri, string ToIri, string Description);

/// <summary>One network found by a search.</summary>
/// <param name="Entities">The entities, in query order, intermediate entities of elastic links last.</param>
/// <param name="Links">The links.</param>
public sealed record NetworkSearchResult(IReadOnlyList<NetworkResultEntity> Entities, IReadOnlyList<NetworkResultLink> Links)
{
    /// <summary>Gets a key that is equal for results holding the same entities and links.</summary>
    internal string Key => string.Join('|', Entities.Select(e => e.Iri).Order(StringComparer.Ordinal))
        + "#" + string.Join('|', Links.Select(l => l.FromIri + ">" + l.Description + ">" + l.ToIri).Order(StringComparer.Ordinal));
}
