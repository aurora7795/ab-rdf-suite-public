namespace AbRdfSuite.Ariadne.Connectors;

/// <summary>Raised when a store rejects a request or cannot be reached.</summary>
public class StoreException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="StoreException"/> class.</summary>
    public StoreException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="StoreException"/> class.</summary>
    /// <param name="message">The error message.</param>
    public StoreException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="StoreException"/> class.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The underlying failure.</param>
    public StoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
