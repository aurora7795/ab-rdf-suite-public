using System.Diagnostics.CodeAnalysis;

namespace AbRdfSuite.Ariadne.Model;

/// <summary>A condition on one attribute in a search.</summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Domain term kept from the legacy API; not a System.Attribute.")]
public class AriadneSearchAttribute
{
    /// <summary>Initializes a new instance of the <see cref="AriadneSearchAttribute"/> class with a single value.</summary>
    /// <param name="attributeName">The attribute to test.</param>
    /// <param name="attributeOperator">The comparison operator.</param>
    /// <param name="value">The value to compare against.</param>
    /// <exception cref="ArgumentException">The attribute name is null, empty or whitespace.</exception>
    public AriadneSearchAttribute(string attributeName, AriadneOperator attributeOperator, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeName);
        AttributeName = attributeName;
        AttributeOperator = attributeOperator;
        AttributeValue = value;
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneSearchAttribute"/> class for a range.</summary>
    /// <param name="attributeName">The attribute to test.</param>
    /// <param name="attributeOperator">The comparison operator, normally <see cref="AriadneOperator.Between"/>.</param>
    /// <param name="bottomValue">The lower bound.</param>
    /// <param name="topValue">The upper bound.</param>
    /// <exception cref="ArgumentException">The attribute name is null, empty or whitespace.</exception>
    public AriadneSearchAttribute(string attributeName, AriadneOperator attributeOperator, string? bottomValue, string? topValue)
        : this(attributeName, attributeOperator, bottomValue)
    {
        TopAttributeValue = topValue;
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneSearchAttribute"/> class for a list of values.</summary>
    /// <param name="attributeName">The attribute to test.</param>
    /// <param name="attributeOperator">The comparison operator, normally <see cref="AriadneOperator.In"/> or <see cref="AriadneOperator.NotIn"/>.</param>
    /// <param name="inValues">The values to test membership of.</param>
    /// <exception cref="ArgumentException">The attribute name is null, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="inValues"/> is null.</exception>
    public AriadneSearchAttribute(string attributeName, AriadneOperator attributeOperator, IEnumerable<string> inValues)
        : this(attributeName, attributeOperator, (string?)null)
    {
        ArgumentNullException.ThrowIfNull(inValues);
        InFilter = [.. inValues];
    }

    /// <summary>Gets the attribute to test.</summary>
    public string AttributeName { get; }

    /// <summary>Gets the comparison operator.</summary>
    public AriadneOperator AttributeOperator { get; }

    /// <summary>Gets the value to compare against, or the lower bound of a between filter.</summary>
    public string? AttributeValue { get; }

    /// <summary>Gets the upper bound of a between filter.</summary>
    public string? TopAttributeValue { get; }

    /// <summary>Gets the values of an in or not-in filter.</summary>
    public IList<string> InFilter { get; } = [];
}
