using System.Text.Json.Nodes;

namespace AbRdfSuite.Mcp;

internal static class JsonArrayExtensions
{
    /// <summary>Adds a node to the array. The generic <c>JsonArray.Add&lt;T&gt;</c> is not trim-safe; this calls the non-generic overload.</summary>
    /// <param name="array">The array.</param>
    /// <param name="node">The node to add.</param>
    public static void Append(this JsonArray array, JsonNode? node) => array.Add(node);
}
