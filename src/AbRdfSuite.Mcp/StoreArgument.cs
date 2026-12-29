namespace AbRdfSuite.Mcp;

/// <summary>The <c>--store</c> shortcut: one setting that is either a SPARQL endpoint or an N-Quads file, so a settings form (the Claude Desktop bundle) needs a single field.</summary>
internal static class StoreArgument
{
    /// <summary>Turns <c>--store</c> into <c>--endpoint</c> or <c>--file</c>. An explicit <c>--endpoint</c> or <c>--file</c> wins.</summary>
    /// <param name="arguments">The parsed command line, changed in place.</param>
    internal static void Apply(Dictionary<string, string> arguments)
    {
        if (!arguments.Remove("store", out var store) || store.Length == 0 || arguments.ContainsKey("endpoint") || arguments.ContainsKey("file"))
        {
            return;
        }

        var isUrl = store.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || store.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        arguments[isUrl ? "endpoint" : "file"] = store;
    }
}
