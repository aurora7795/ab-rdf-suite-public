namespace AbRdfSuite.Ariadne.Sparql;

/// <summary>A triple pattern whose terms were produced by <see cref="SparqlTerms"/>.</summary>
/// <param name="Subject">The subject term.</param>
/// <param name="Predicate">The predicate term.</param>
/// <param name="Value">The object term.</param>
public readonly record struct Triple(string Subject, string Predicate, string Value)
{
    /// <summary>Returns the pattern as <c>s p o .</c>.</summary>
    /// <returns>The pattern text.</returns>
    public override string ToString() => $"{Subject} {Predicate} {Value} .";
}
