namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>Raised when a transaction cannot be started or completed.</summary>
public class AriadneTransactionException : AriadneGeneralException
{
    /// <summary>Initializes a new instance of the <see cref="AriadneTransactionException"/> class.</summary>
    /// <param name="errorAtBeginTransaction">Whether the failure happened when the transaction began.</param>
    public AriadneTransactionException(bool errorAtBeginTransaction)
        : base(errorAtBeginTransaction ? "The transaction could not be started." : "The transaction failed.")
    {
        ErrorAtBeginTransaction = errorAtBeginTransaction;
    }

    /// <summary>Gets a value indicating whether the failure happened when the transaction began.</summary>
    public bool ErrorAtBeginTransaction { get; }
}
