namespace AbRdfSuite.Ariadne.Model;

/// <summary>An entity pattern in a search, with conditions on its attributes.</summary>
public class AriadneSearchEntity
{
    /// <summary>Gets or sets the identifier to match, if a single entity is wanted.</summary>
    public string? Uid { get; set; }

    /// <summary>Gets or sets the namespace of the entity type.</summary>
    public string EntityNamespace { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the entity type.</summary>
    public string EntityName { get; set; } = string.Empty;

    /// <summary>Gets or sets the alias of the entity inside the search.</summary>
    public string? Alias { get; set; }

    /// <summary>Gets the attribute conditions.</summary>
    public IList<AriadneSearchAttribute> Attributes { get; } = [];

    /// <summary>Gets the entity patterns that must also match.</summary>
    public IList<AriadneSearchEntity> AndFilters { get; } = [];

    /// <summary>Gets the alternative entity patterns.</summary>
    public IList<AriadneSearchEntity> OrFilters { get; } = [];
}
