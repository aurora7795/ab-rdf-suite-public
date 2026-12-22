using System.Xml.Linq;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>
/// Runs a parsed EQL statement (<see cref="EqlStatement"/>) against a store, with no XML in between: the tree becomes model objects,
/// the services turn those into SPARQL, and the answer is the same legacy result XML that <see cref="AriadneXmlExecutor"/> gives.
/// See ADR 0009. Like <see cref="AriadneXmlExecutor"/> it is stateless; transactions are handled by <see cref="AriadneSession"/>.
/// </summary>
public sealed class EqlExecutor
{
    private readonly AriadneOperations _operations;
    private readonly EqlModelBuilder _builder;

    /// <summary>Initializes a new instance of the <see cref="EqlExecutor"/> class.</summary>
    /// <param name="connector">The store to run against.</param>
    /// <param name="graphFor">Chooses the graph for a namespace; see <see cref="Ddl.DdlGraphs"/>.</param>
    /// <param name="newUid">Makes identifiers for new entities.</param>
    /// <param name="defaultNamespace">The namespace for type names that are not IRIs, such as <c>Person</c> in <c>CREATE ENTITY_TYPE Person</c>. Without one, such names are rejected.</param>
    public EqlExecutor(IStoreConnector connector, Func<string, Uri?>? graphFor = null, Func<string>? newUid = null, string defaultNamespace = "")
    {
        ArgumentNullException.ThrowIfNull(connector);
        _operations = new AriadneOperations(connector, graphFor, newUid);
        _builder = new EqlModelBuilder(defaultNamespace);
    }

    /// <summary>Runs one statement.</summary>
    /// <param name="statement">The statement, from <see cref="EqlParser.ParseStatement"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>One result element per query for a search (chained queries give several), otherwise one.</returns>
    /// <exception cref="ArgumentException">The statement is <c>BEGIN TRANSACTION</c> or <c>END TRANSACTION</c>, which <see cref="AriadneSession"/> runs.</exception>
    public async Task<IReadOnlyList<XElement>> ExecuteAsync(EqlStatement statement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statement);
        if (statement is EqlSearch search)
        {
            var results = new List<XElement>();
            foreach (var query in search.Queries)
            {
                results.Add(await SearchAsync(query, cancellationToken).ConfigureAwait(false));
            }

            return results;
        }

        return [await ExecuteOneAsync(statement, cancellationToken).ConfigureAwait(false)];
    }

    private async Task<XElement> ExecuteOneAsync(EqlStatement statement, CancellationToken cancellationToken)
    {
        switch (statement)
        {
            case EqlCreateEntityType create:
                return await _operations.CreateEntityTypeAsync(_builder.CreateEntityType(create), cancellationToken).ConfigureAwait(false);
            case EqlDeleteEntityType delete:
                var (entityNamespace, entityName) = _builder.TypeRef(delete.Name);
                return await _operations.DeleteEntityTypeAsync(entityNamespace, entityName, cancellationToken).ConfigureAwait(false);
            case EqlAlterEntityType alter:
                return await _operations.AlterEntityTypeAsync(_builder.AlterEntityType(alter), cancellationToken).ConfigureAwait(false);
            case EqlCreateLinkType createLink:
                return await _operations.CreateLinkTypeAsync(_builder.CreateLinkType(createLink), createLink.Directional, cancellationToken).ConfigureAwait(false);
            case EqlDeleteLinkType deleteLink:
                var (linkNamespace, linkName) = _builder.TypeRef(deleteLink.Name);
                return await _operations.DeleteLinkTypeAsync(linkNamespace, linkName, cancellationToken).ConfigureAwait(false);
            case EqlAlterLinkType alterLink:
                return await _operations.AlterLinkTypeAsync(_builder.AlterLinkType(alterLink), cancellationToken).ConfigureAwait(false);
            case EqlDescribeAttributeType attribute:
                var (attributeNamespace, attributeName) = EqlModelBuilder.AttributeRef(attribute.Name);
                return await _operations.DescribeAttributeAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false);
            case EqlDescribeEntityType describe:
                var (describedNamespace, describedName) = _builder.TypeRef(describe.Name);
                return await _operations.DescribeEntityTypeAsync(describedNamespace, describedName, cancellationToken).ConfigureAwait(false);
            case EqlDescribeLinkType describeLink:
                var (describedLinkNamespace, describedLinkName) = _builder.TypeRef(describeLink.Name);
                return await _operations.DescribeLinkTypeAsync(describedLinkNamespace, describedLinkName, cancellationToken).ConfigureAwait(false);
            case EqlListEntityTypes:
                return await _operations.ListEntityTypesAsync(cancellationToken).ConfigureAwait(false);
            case EqlListLinkTypes:
                return await _operations.ListLinkTypesAsync(cancellationToken).ConfigureAwait(false);
            case EqlCreateEntity createEntity:
                var (ns, name) = _builder.TypeRef(createEntity.EntityType);
                var attributes = createEntity.Attributes.Select(a => (a.Name, (string?)a.Value));
                return await _operations.CreateEntityAsync(ns, name, createEntity.QueryAs is null ? null : "%" + createEntity.QueryAs, attributes, cancellationToken).ConfigureAwait(false);
            case EqlDeleteEntity deleteEntity:
                return await _operations.DeleteEntitiesAsync(_builder.EntitySearch(deleteEntity.EntityType, deleteEntity.Where), cancellationToken).ConfigureAwait(false);
            case EqlUpdateEntity updateEntity:
                var changes = updateEntity.Attributes.Select(a => (a.Name, (string?)a.Value));
                return await _operations.UpdateEntitiesAsync(_builder.EntitySearch(updateEntity.EntityType, updateEntity.Where), changes, cancellationToken).ConfigureAwait(false);
            case EqlUpdateLink:
                return AriadneOperations.NotSupported("UpdateLink", AriadneOperations.UpdateLinkMessage);
            case EqlCreateLink link:
                return await _operations.CreateLinkAsync(_builder.Link(link.LinkType, link.From, link.To), cancellationToken).ConfigureAwait(false);
            case EqlDeleteLink unlink:
                return await _operations.DeleteLinkAsync(_builder.Link(unlink.LinkType, unlink.From, unlink.To), cancellationToken).ConfigureAwait(false);
            case EqlBeginTransaction or EqlEndTransaction:
                throw new ArgumentException("Transactions are run by AriadneSession, not by EqlExecutor.", nameof(statement));
            default:
                throw new AriadneGeneralException("No valid EQLXML found");
        }
    }

    private async Task<XElement> SearchAsync(EqlQuery query, CancellationToken cancellationToken)
    {
        if (query is EqlNetworkQuery network)
        {
            var spec = _builder.NetworkSearch(network, out var searchNamespace);
            var networkQuery = new NetworkSearchQuery { Namespace = searchNamespace };
            await NetworkSearchBuilder.BuildAsync(spec, networkQuery, _operations.Schema, cancellationToken).ConfigureAwait(false);
            return await _operations.SearchNetworkAsync(networkQuery, cancellationToken).ConfigureAwait(false);
        }

        return await _operations.SearchAsync(_builder.SimpleSearch((EqlTabularQuery)query), cancellationToken).ConfigureAwait(false);
    }
}
