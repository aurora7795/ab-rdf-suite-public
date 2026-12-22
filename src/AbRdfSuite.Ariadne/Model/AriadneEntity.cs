namespace AbRdfSuite.Ariadne.Model;

/// <summary>An entity: an instance of an <see cref="AriadneEntityType"/>.</summary>
public class AriadneEntity
{
    /// <summary>Gets or sets the namespace of the entity.</summary>
    public string NamespaceParam { get; set; } = string.Empty;

    /// <summary>Gets or sets the unique identifier of the entity.</summary>
    public string Uid { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the entity type.</summary>
    public string EntityTypeName { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable label.</summary>
    public string? EntityLabel { get; set; }

    /// <summary>Gets or sets the alias the entity is queried as inside a query script.</summary>
    public string? QueryAs { get; set; }

    /// <summary>Gets the attribute values held by the entity.</summary>
    public IList<AriadneEntityAttribute> Attributes { get; } = [];
}
