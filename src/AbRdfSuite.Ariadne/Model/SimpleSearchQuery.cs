namespace AbRdfSuite.Ariadne.Model;

/// <summary>A tabular search that selects attributes from one or more entity types.</summary>
public class SimpleSearchQuery : AriadneSearchQuery
{
    /// <summary>Gets or sets the alias the query is referred to by in a query script.</summary>
    public string? QueryAs { get; set; }

    /// <summary>Gets the attributes selected (the SELECT part).</summary>
    public IList<AriadneEntityAttribute> Attributes { get; } = [];
}
