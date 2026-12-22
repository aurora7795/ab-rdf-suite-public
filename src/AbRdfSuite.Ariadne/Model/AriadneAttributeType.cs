namespace AbRdfSuite.Ariadne.Model;

/// <summary>An attribute type, defining an attribute that an entity type can carry.</summary>
public class AriadneAttributeType
{
    /// <summary>Gets or sets the attribute name.</summary>
    public string AttributeName { get; set; } = string.Empty;

    /// <summary>Gets or sets the data type, for example an XSD type name.</summary>
    public string DataType { get; set; } = string.Empty;

    /// <summary>Gets or sets the namespace of the attribute.</summary>
    public string AttributeNamespace { get; set; } = string.Empty;

    /// <summary>Gets the entity types the attribute applies to.</summary>
    public IList<SemanticUri> Domains { get; } = [];

    /// <summary>Gets or sets the human-readable label.</summary>
    public string? AttributeLabel { get; set; }

    /// <summary>Gets or sets the new name while an attribute type is being renamed.</summary>
    public string? AttributeNewName { get; set; }
}
