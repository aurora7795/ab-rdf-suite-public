namespace AbRdfSuite.Ariadne.Model;

/// <summary>A link type: a relationship that can hold between entities of the domain and range types.</summary>
public class AriadneLinkType
{
    /// <summary>Gets or sets the namespace of the link type.</summary>
    public string LinkTypeNamespace { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the link type.</summary>
    public string LinkTypeName { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable label.</summary>
    public string? LinkLabel { get; set; }

    /// <summary>Gets or sets a value indicating whether the link runs in one direction only.</summary>
    public bool IsUniDirectional { get; set; }

    /// <summary>Gets or sets a value indicating whether an edit changes the directionality.</summary>
    public bool ChangeDirectionality { get; set; }

    /// <summary>Gets or sets the original name while the link type is being edited.</summary>
    public string? LinkTypeOriginalName { get; set; }

    /// <summary>Gets the entity types a link of this type can start from.</summary>
    public IList<SemanticUri> Domains { get; } = [];

    /// <summary>Gets the entity types a link of this type can end at.</summary>
    public IList<SemanticUri> Ranges { get; } = [];

    /// <summary>Gets the domains to add while the link type is being edited.</summary>
    public IList<SemanticUri> DomainsToAdd { get; } = [];

    /// <summary>Gets the domains to remove while the link type is being edited.</summary>
    public IList<SemanticUri> DomainsToRemove { get; } = [];

    /// <summary>Gets the ranges to add while the link type is being edited.</summary>
    public IList<SemanticUri> RangesToAdd { get; } = [];

    /// <summary>Gets the ranges to remove while the link type is being edited.</summary>
    public IList<SemanticUri> RangesToRemove { get; } = [];
}
