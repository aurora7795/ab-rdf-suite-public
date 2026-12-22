namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>Raised when a link or attribute is used outside the domain or range its type allows.</summary>
public class AriadneDomainRangeException : AriadneGeneralException
{
    /// <summary>Initializes a new instance of the <see cref="AriadneDomainRangeException"/> class.</summary>
    /// <param name="attributeOfException">The link or attribute type that was violated.</param>
    /// <param name="domain">The domain that was supplied.</param>
    /// <param name="range">The range that was supplied.</param>
    public AriadneDomainRangeException(string attributeOfException, string domain, string range)
        : base($"'{attributeOfException}' does not allow domain '{domain}' with range '{range}'.")
    {
        AttributeOfException = attributeOfException;
        Domain = domain;
        Range = range;
    }

    /// <summary>Gets the link or attribute type that was violated.</summary>
    public string AttributeOfException { get; }

    /// <summary>Gets the domain that was supplied.</summary>
    public string Domain { get; }

    /// <summary>Gets the range that was supplied.</summary>
    public string Range { get; }
}
