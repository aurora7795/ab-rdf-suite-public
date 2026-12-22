using AbRdfSuite.Ariadne.Connectors;

namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>
/// Entry point for schema operations (DDL): entity types, link types and attribute types. Replaces the legacy static
/// <c>DDLEntityType</c>, <c>DDLLinkType</c> and <c>DDLAttributeType</c> classes with async methods on an <see cref="IStoreConnector"/>.
/// </summary>
/// <remarks>
/// Reads and deletes match in the default graph and in every named graph, so they work whichever graph holds the data.
/// Inserts go to the graph chosen by the graph strategy (see <see cref="DdlGraphs"/>).
/// </remarks>
public sealed class DdlService
{
    /// <summary>Initializes a new instance of the <see cref="DdlService"/> class.</summary>
    /// <param name="connector">The store to read from and write to.</param>
    /// <param name="graphFor">
    /// Chooses the graph that receives inserts for a namespace, or <see langword="null"/> for the default graph.
    /// Defaults to <see cref="DdlGraphs.PerAuthority"/>.
    /// </param>
    public DdlService(IStoreConnector connector, Func<string, Uri?>? graphFor = null)
    {
        var context = new DdlContext(connector, graphFor ?? DdlGraphs.PerAuthority);
        AttributeTypes = new AttributeTypeDdl(context, this);
        EntityTypes = new EntityTypeDdl(context, this);
        LinkTypes = new LinkTypeDdl(context, this);
    }

    /// <summary>Gets the attribute type operations.</summary>
    public AttributeTypeDdl AttributeTypes { get; }

    /// <summary>Gets the entity type operations.</summary>
    public EntityTypeDdl EntityTypes { get; }

    /// <summary>Gets the link type operations.</summary>
    public LinkTypeDdl LinkTypes { get; }
}
