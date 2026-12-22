using AbRdfSuite.Ariadne.Model;

namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>Raised when a link that already exists is created again.</summary>
public class AriadneDuplicateLinkException : AriadneGeneralException
{
    /// <summary>Initializes a new instance of the <see cref="AriadneDuplicateLinkException"/> class.</summary>
    /// <param name="duplicateLink">The link that already exists.</param>
    /// <exception cref="ArgumentNullException"><paramref name="duplicateLink"/> is null.</exception>
    public AriadneDuplicateLinkException(AriadneLink duplicateLink)
        : base(FormatMessage(duplicateLink))
    {
        DuplicateLink = duplicateLink;
    }

    /// <summary>Gets the link that already exists.</summary>
    public AriadneLink DuplicateLink { get; }

    private static string FormatMessage(AriadneLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return $"The link '{link.LinkDescription}' from '{link.FromUid}' to '{link.ToUid}' already exists.";
    }
}
