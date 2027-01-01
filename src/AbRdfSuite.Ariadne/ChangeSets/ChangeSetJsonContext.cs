using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbRdfSuite.Ariadne.ChangeSets;

/// <summary>Source-generated JSON metadata for change set files, so reading and writing them works in trimmed and Native AOT builds.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ChangeSet))]
internal sealed partial class ChangeSetJsonContext : JsonSerializerContext
{
}
