namespace AbRdfSuite.Mcp;

/// <summary>A request was refused by a guardrail. The message and hint are written for a model to act on.</summary>
public sealed class RefusedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="RefusedException"/> class.</summary>
    /// <param name="code">A short stable code such as <c>read_only</c> or <c>syntax</c>.</param>
    /// <param name="message">What was wrong.</param>
    /// <param name="hint">What to do instead, or <see langword="null"/>.</param>
    /// <param name="line">The line of the problem, counted from 1, or <see langword="null"/>.</param>
    /// <param name="column">The column of the problem, counted from 1, or <see langword="null"/>.</param>
    public RefusedException(string code, string message, string? hint = null, int? line = null, int? column = null)
        : base(message)
    {
        Code = code;
        Hint = hint;
        Line = line;
        Column = column;
    }

    /// <summary>Gets the short stable code.</summary>
    public string Code { get; }

    /// <summary>Gets what to do instead.</summary>
    public string? Hint { get; }

    /// <summary>Gets the line of the problem, counted from 1.</summary>
    public int? Line { get; }

    /// <summary>Gets the column of the problem, counted from 1.</summary>
    public int? Column { get; }
}
