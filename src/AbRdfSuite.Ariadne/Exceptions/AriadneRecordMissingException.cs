namespace AbRdfSuite.Ariadne.Exceptions;

/// <summary>Raised when an operation refers to an entity, link or type that does not exist.</summary>
public class AriadneRecordMissingException : AriadneGeneralException
{
    /// <summary>Initializes a new instance of the <see cref="AriadneRecordMissingException"/> class.</summary>
    /// <param name="operationFailed">The operation that could not be completed.</param>
    /// <param name="itemTypeMissing">The kind of item that was not found.</param>
    /// <param name="itemMissing">The identifier of the item that was not found.</param>
    public AriadneRecordMissingException(string operationFailed, string itemTypeMissing, string itemMissing)
        : base($"{operationFailed} failed: {itemTypeMissing} '{itemMissing}' does not exist.")
    {
        OperationFailed = operationFailed;
        ItemTypeMissing = itemTypeMissing;
        ItemMissing = itemMissing;
    }

    /// <summary>Gets the identifier of the item that was not found.</summary>
    public string ItemMissing { get; }

    /// <summary>Gets the kind of item that was not found.</summary>
    public string ItemTypeMissing { get; }

    /// <summary>Gets the operation that could not be completed.</summary>
    public string OperationFailed { get; }
}
