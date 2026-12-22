namespace AbRdfSuite.Ariadne.Model;

/// <summary>Links a named placeholder in a query script to the parameter that fills it.</summary>
/// <param name="QueryAs">The alias used in the query script.</param>
/// <param name="Parameter">The parameter name expected from the caller.</param>
public sealed record ParameterPair(string QueryAs, string Parameter);
