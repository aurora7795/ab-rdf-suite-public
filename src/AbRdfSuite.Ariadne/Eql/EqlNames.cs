using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>The naming and filter rules that turn the text of an EQL statement into model objects. Shared by <see cref="EqlModelBuilder"/> and the services behind it.</summary>
internal static class EqlNames
{
    /// <summary>Makes a bare host such as <c>http://morsedata.com</c> usable as a prefix.</summary>
    public static string NormalizeNamespace(string text)
    {
        if (RdfNames.IsAbsoluteIri(text) && !text.EndsWith('/') && !text.EndsWith('#'))
        {
            return text + "/";
        }

        return text;
    }

    /// <summary>Splits an IRI into namespace and name; anything else is a name in <paramref name="defaultNamespace"/>.</summary>
    public static (string Namespace, string Name) Split(string text, string defaultNamespace)
    {
        text = text.Trim().Trim('\'', '"');
        return RdfNames.IsAbsoluteIri(text) ? RdfNames.SplitIri(text) : (defaultNamespace, text);
    }

    /// <summary>The namespace the legacy parser wrote for <c>DESCRIBE ATTRIBUTE</c>, whatever the session namespace was (normalised to end with a slash).</summary>
    internal const string LegacyDescribeNamespace = "http://morsedata.com/";

    internal static string? Clean(string? value) => value?.Trim().Trim('"').Trim('\'');

    /// <summary>Makes a search condition from an operator token (<c>EQUALITY</c>, <c>LIKE</c>, <c>GREATERTHAN</c>, ...) and already cleaned values.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="token">The operator, in upper case, without <c>NOT</c>.</param>
    /// <param name="negated">Whether the condition is negated.</param>
    /// <param name="value">The single value.</param>
    /// <param name="values">The values of <c>BETWEEN</c> and <c>IN</c>.</param>
    /// <returns>The condition.</returns>
    internal static AriadneSearchAttribute BuildFilter(string name, string token, bool negated, string? value, IReadOnlyList<string> values)
    {
        if (negated)
        {
            return token switch
            {
                "EQUALITY" => new AriadneSearchAttribute(name, AriadneOperator.NotEquality, value),
                "LIKE" => new AriadneSearchAttribute(name, AriadneOperator.NotLike, value),
                "GREATERTHAN" => new AriadneSearchAttribute(name, AriadneOperator.LessThanOrEqualTo, value),
                "LESSTHAN" => new AriadneSearchAttribute(name, AriadneOperator.GreaterThanOrEqualTo, value),
                "IN" => new AriadneSearchAttribute(name, AriadneOperator.NotIn, values),
                _ => throw new FormatException($"NOT {token} is not supported in a search filter."),
            };
        }

        return token switch
        {
            "EQUALITY" => new AriadneSearchAttribute(name, AriadneOperator.Equality, value),
            "LIKE" => new AriadneSearchAttribute(name, AriadneOperator.Like, value),
            "NOTLIKE" => new AriadneSearchAttribute(name, AriadneOperator.NotLike, value),
            "GREATERTHAN" => new AriadneSearchAttribute(name, AriadneOperator.GreaterThan, value),
            "LESSTHAN" => new AriadneSearchAttribute(name, AriadneOperator.LessThan, value),
            "GREATERTHANOREQUALTO" => new AriadneSearchAttribute(name, AriadneOperator.GreaterThanOrEqualTo, value),
            "LESSTHANOREQUALTO" => new AriadneSearchAttribute(name, AriadneOperator.LessThanOrEqualTo, value),
            "BETWEEN" when values.Count == 2 => new AriadneSearchAttribute(name, AriadneOperator.Between, values[0], values[1]),
            "IN" => new AriadneSearchAttribute(name, AriadneOperator.In, values),
            "NOTIN" => new AriadneSearchAttribute(name, AriadneOperator.NotIn, values),
            _ => throw new FormatException($"Unsupported operator '{token}' in a search filter."),
        };
    }
}
