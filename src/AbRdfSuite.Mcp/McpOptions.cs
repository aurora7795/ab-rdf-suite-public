namespace AbRdfSuite.Mcp;

/// <summary>Limits and settings for the MCP server. The defaults are the safe ones: read-only, bounded rows, bounded time.</summary>
public sealed class McpOptions
{
    /// <summary>Gets or sets the most rows (or network results) one tool call returns. More are cut off and the result says so.</summary>
    public int MaxRows { get; set; } = 200;

    /// <summary>Gets or sets how long one tool call may take before it is abandoned.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets the most characters a tool result may hold. A longer result is refused with advice to narrow the query.</summary>
    public int MaxResultCharacters { get; set; } = 60_000;

    /// <summary>Gets or sets the most EQL statements one call may hold.</summary>
    public int MaxStatements { get; set; } = 5;

    /// <summary>Gets or sets the Ariadne namespace used for type names that are not IRIs, such as <c>Person</c>.</summary>
    public string DefaultNamespace { get; set; } = string.Empty;
}
