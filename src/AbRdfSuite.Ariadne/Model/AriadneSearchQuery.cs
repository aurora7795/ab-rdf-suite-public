namespace AbRdfSuite.Ariadne.Model;

/// <summary>The common shape of a search: the entity types searched and the filters applied.</summary>
public class AriadneSearchQuery
{
    /// <summary>Gets the entity types the search reads from (the FROM part).</summary>
    public IList<AriadneEntityType> EntityTypes { get; } = [];

    /// <summary>Gets the entity patterns that must all match.</summary>
    public IList<AriadneSearchEntity> AndFilters { get; } = [];

    /// <summary>Gets the alternative entity patterns.</summary>
    public IList<AriadneSearchEntity> OrFilters { get; } = [];
}
