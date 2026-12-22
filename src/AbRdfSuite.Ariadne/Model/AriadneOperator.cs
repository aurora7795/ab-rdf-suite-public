namespace AbRdfSuite.Ariadne.Model;

/// <summary>The comparison operators available in a search filter.</summary>
public enum AriadneOperator
{
    /// <summary>The attribute equals the value.</summary>
    Equality,

    /// <summary>The attribute matches the value as a pattern.</summary>
    Like,

    /// <summary>The attribute does not match the value as a pattern.</summary>
    NotLike,

    /// <summary>The attribute is greater than the value.</summary>
    GreaterThan,

    /// <summary>The attribute is less than the value.</summary>
    LessThan,

    /// <summary>The attribute is greater than or equal to the value.</summary>
    GreaterThanOrEqualTo,

    /// <summary>The attribute is less than or equal to the value.</summary>
    LessThanOrEqualTo,

    /// <summary>The attribute lies between two values.</summary>
    Between,

    /// <summary>The attribute is one of a list of values.</summary>
    In,

    /// <summary>The attribute is none of a list of values.</summary>
    NotIn,

    /// <summary>The attribute does not equal the value.</summary>
    NotEquality,
}
