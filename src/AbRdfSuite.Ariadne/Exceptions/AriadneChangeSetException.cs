namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>Raised when a change set cannot be staged, approved or rejected.</summary>
public sealed class AriadneChangeSetException : AriadneGeneralException
{
    /// <summary>Initializes a new instance of the <see cref="AriadneChangeSetException"/> class.</summary>
    /// <param name="message">What went wrong.</param>
    public AriadneChangeSetException(string message)
        : base(message)
    {
    }
}
