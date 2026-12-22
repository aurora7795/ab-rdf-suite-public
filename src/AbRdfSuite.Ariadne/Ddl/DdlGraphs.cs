namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>Strategies that decide which named graph holds the schema and data for a namespace.</summary>
public static class DdlGraphs
{
    /// <summary>
    /// Uses one graph per scheme and authority, so <c>http://example.org/ont#</c> maps to <c>http://example.org/</c>.
    /// This follows the legacy engine, except that the IRI gains the trailing slash that <see cref="Uri"/> normalizes to.
    /// </summary>
    public static Func<string, Uri?> PerAuthority { get; } = static ns =>
        Uri.TryCreate(ns, UriKind.Absolute, out var uri) ? new Uri(uri.GetLeftPart(UriPartial.Authority)) : null;

    /// <summary>Writes everything to the store's default graph. Use for stores without named-graph support.</summary>
    public static Func<string, Uri?> DefaultGraph { get; } = static _ => null;
}
