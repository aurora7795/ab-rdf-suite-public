namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>The base class for errors raised by the Ariadne engine.</summary>
public class AriadneGeneralException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="AriadneGeneralException"/> class.</summary>
    public AriadneGeneralException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneGeneralException"/> class.</summary>
    /// <param name="message">The error message.</param>
    public AriadneGeneralException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AriadneGeneralException"/> class.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The underlying failure.</param>
    public AriadneGeneralException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
