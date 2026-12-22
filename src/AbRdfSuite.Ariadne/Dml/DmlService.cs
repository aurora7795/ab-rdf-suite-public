using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;

namespace AbRdfSuite.Ariadne.Dml;

/// <summary>
/// Entry point for data operations (DML): entities, their attributes, and the links between them. Replaces the legacy static
/// <c>DMLEntity</c>, <c>DMLAttribute</c> and <c>DMLLink</c> classes with async methods on an <see cref="IStoreConnector"/>.
/// </summary>
/// <remarks>
/// Entities and links are checked against the schema held in the same store, which <see cref="Schema"/> manages.
/// Reads and deletes match in every graph; inserts go to the graph chosen by the graph strategy (see <see cref="DdlGraphs"/>).
/// </remarks>
public sealed class DmlService
{
    /// <summary>Initializes a new instance of the <see cref="DmlService"/> class.</summary>
    /// <param name="connector">The store to read from and write to.</param>
    /// <param name="graphFor">Chooses the graph that receives inserts for a namespace. Defaults to <see cref="DdlGraphs.PerAuthority"/>.</param>
    /// <param name="newUid">Creates the identifier of a new entity. Defaults to a GUID in its canonical text form.</param>
    public DmlService(IStoreConnector connector, Func<string, Uri?>? graphFor = null, Func<string>? newUid = null)
    {
        ArgumentNullException.ThrowIfNull(connector);
        var graphs = graphFor ?? DdlGraphs.PerAuthority;
        Schema = new DdlService(connector, graphs);
        var context = new DdlContext(connector, graphs);
        var uids = newUid ?? (static () => Guid.NewGuid().ToString());
        Attributes = new AttributeDml(context, Schema);
        Links = new LinkDml(context, Schema);
        Entities = new EntityDml(context, Schema, Attributes, Links, uids);
    }

    /// <summary>Gets the schema (DDL) operations over the same store.</summary>
    public DdlService Schema { get; }

    /// <summary>Gets the entity operations.</summary>
    public EntityDml Entities { get; }

    /// <summary>Gets the attribute operations.</summary>
    public AttributeDml Attributes { get; }

    /// <summary>Gets the link operations.</summary>
    public LinkDml Links { get; }
}
