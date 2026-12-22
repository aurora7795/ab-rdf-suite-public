namespace AbRdfSuite.Ariadne.Eql;

/// <summary>An EQL statement could not be parsed.</summary>
public sealed class EqlSyntaxException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="EqlSyntaxException"/> class.</summary>
    public EqlSyntaxException()
        : base("Syntax error")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="EqlSyntaxException"/> class.</summary>
    /// <param name="message">The error text.</param>
    public EqlSyntaxException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="EqlSyntaxException"/> class.</summary>
    /// <param name="message">The error text.</param>
    /// <param name="innerException">The cause.</param>
    public EqlSyntaxException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="EqlSyntaxException"/> class.</summary>
    /// <param name="message">What was wrong, for example "unexpected ID, expecting SEMICOLON".</param>
    /// <param name="token">The text of the offending token, empty at the end of the input.</param>
    /// <param name="line">The line of the token, counted from 1.</param>
    /// <param name="column">The column of the token, counted from 1.</param>
    public EqlSyntaxException(string message, string token, int line, int column)
        : base($"{message} at '{token}', line {line}, column {column}")
    {
        Token = token;
        Line = line;
        Column = column;
    }

    /// <summary>Gets the text of the offending token.</summary>
    public string Token { get; } = string.Empty;

    /// <summary>Gets the line of the offending token, counted from 1.</summary>
    public int Line { get; }

    /// <summary>Gets the column of the offending token, counted from 1.</summary>
    public int Column { get; }
}
