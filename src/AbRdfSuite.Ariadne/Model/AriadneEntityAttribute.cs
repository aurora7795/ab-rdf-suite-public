using System.Diagnostics.CodeAnalysis;

namespace AbRdfSuite.Ariadne.Model;

/// <summary>An attribute value on an <see cref="AriadneEntity"/>, or a condition on one in a search.</summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Domain term kept from the legacy API; not a System.Attribute.")]
public class AriadneEntityAttribute
{
    /// <summary>Initializes a new instance of the <see cref="AriadneEntityAttribute"/> class.</summary>
    /// <param name="attributeNamespace">The namespace of the attribute type.</param>
    /// <param name="attributeName">The name of the attribute type.</param>
    /// <param name="value">The attribute value.</param>
    /// <exception cref="ArgumentException">A name is null, empty or whitespace.</exception>
    public AriadneEntityAttribute(string attributeNamespace, string attributeName, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeName);
        AttributeNamespace = attributeNamespace;
        AttributeName = attributeName;
        Value = value;
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneEntityAttribute"/> class with a comparison operator.</summary>
    /// <param name="attributeNamespace">The namespace of the attribute type.</param>
    /// <param name="attributeName">The name of the attribute type.</param>
    /// <param name="operatorType">The operator text from the query, for example <c>=</c>.</param>
    /// <param name="value">The value to compare against.</param>
    /// <exception cref="ArgumentException">A name is null, empty or whitespace.</exception>
    public AriadneEntityAttribute(string attributeNamespace, string attributeName, string? operatorType, string? value)
        : this(attributeNamespace, attributeName, value)
    {
        OperatorType = operatorType;
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneEntityAttribute"/> class that selects every attribute.</summary>
    /// <param name="usedForWildcardSearch">Whether the attribute stands for a wildcard.</param>
    public AriadneEntityAttribute(bool usedForWildcardSearch)
    {
        UsedForWildcardSearch = usedForWildcardSearch;
    }

    /// <summary>Gets the namespace of the attribute type.</summary>
    public string AttributeNamespace { get; } = string.Empty;

    /// <summary>Gets the name of the attribute type.</summary>
    public string AttributeName { get; } = string.Empty;

    /// <summary>Gets the attribute value.</summary>
    public string? Value { get; }

    /// <summary>Gets the comparison operator text, when the attribute is used as a condition.</summary>
    public string? OperatorType { get; }

    /// <summary>Gets or sets the data type of the value.</summary>
    public string? DataType { get; set; }

    /// <summary>Gets or sets the alias used for the attribute in a query script.</summary>
    public string? Alias { get; set; }

    /// <summary>Gets a value indicating whether the attribute stands for a wildcard selection.</summary>
    public bool UsedForWildcardSearch { get; }
}
