namespace AbRdfSuite.Ariadne.Model;

/// <summary>An entity type: a class of entities with a set of attribute types.</summary>
public class AriadneEntityType
{
    /// <summary>Initializes a new instance of the <see cref="AriadneEntityType"/> class.</summary>
    public AriadneEntityType()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneEntityType"/> class.</summary>
    /// <param name="entityNamespace">The namespace of the type.</param>
    /// <param name="entityName">The name of the type.</param>
    /// <exception cref="ArgumentException">A parameter is null, empty or whitespace.</exception>
    public AriadneEntityType(string entityNamespace, string entityName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityName);
        EntityNamespace = entityNamespace;
        EntityName = entityName;
    }

    /// <summary>Gets or sets the type name.</summary>
    public string EntityName { get; set; } = string.Empty;

    /// <summary>Gets or sets the type namespace.</summary>
    public string EntityNamespace { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable label.</summary>
    public string? EntityLabel { get; set; }

    /// <summary>Gets or sets the name of the parent type, if this type is a subclass.</summary>
    public string? IsSubclassOf { get; set; }

    /// <summary>Gets or sets the new name while the type is being renamed.</summary>
    public string? EntityTypeNewName { get; set; }

    /// <summary>Gets or sets the alias used for this type inside a search.</summary>
    public string? EntityAlias { get; set; }

    /// <summary>Gets the attribute types that belong to the entity type.</summary>
    public IList<AriadneAttributeType> EntAttributes { get; } = [];

    /// <summary>Gets the attribute types to add while the type is being edited.</summary>
    public IList<AriadneAttributeType> EntAttribsToAdd { get; } = [];

    /// <summary>Gets the attribute types to remove while the type is being edited.</summary>
    public IList<AriadneAttributeType> EntAttribsToRemove { get; } = [];

    /// <summary>Gets the attribute types to modify while the type is being edited.</summary>
    public IList<AriadneAttributeType> EntAttribsToModify { get; } = [];
}
