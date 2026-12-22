using System.Xml.Linq;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Ariadne.Dml;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Search;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Runs Ariadne XML documents (the form EQL translates to) against a store and answers in the legacy result XML.
/// This replaces the dispatch in the legacy <c>AriadneSparqlIo.ExecuteAriadneXml</c> and is stateless: transactions live in
/// <see cref="AriadneSession"/>.
/// </summary>
public sealed class AriadneXmlExecutor
{
    private readonly AriadneOperations _operations;
    private readonly AriadneXmlReader _reader;

    /// <summary>Initializes a new instance of the <see cref="AriadneXmlExecutor"/> class.</summary>
    /// <param name="connector">The store to run against.</param>
    /// <param name="graphFor">Chooses the graph for a namespace; see <see cref="Ddl.DdlGraphs"/>.</param>
    /// <param name="newUid">Makes identifiers for new entities.</param>
    /// <param name="defaultNamespace">The namespace for type names that are not IRIs, such as <c>Person</c> in <c>CREATE ENTITY_TYPE Person</c>. Without one, such names are rejected.</param>
    public AriadneXmlExecutor(IStoreConnector connector, Func<string, Uri?>? graphFor = null, Func<string>? newUid = null, string defaultNamespace = "")
    {
        _operations = new AriadneOperations(connector, graphFor, newUid);
        _reader = new AriadneXmlReader(defaultNamespace);
    }

    /// <summary>Runs every operation in a document.</summary>
    /// <param name="document">A root element that wraps operations (<c>EntityDefinition</c>, <c>EntityManipulation</c>, ...) or is one itself.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>One result element per operation, in document order.</returns>
    /// <exception cref="AriadneGeneralException">The document holds no operation this executor knows.</exception>
    public async Task<IReadOnlyList<XElement>> ExecuteAsync(XElement document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var operations = IsOperation(document.Name.LocalName) ? [document] : document.Elements().ToList();
        var results = new List<XElement>();
        foreach (var operation in operations)
        {
            results.Add(await ExecuteOperationAsync(operation, cancellationToken).ConfigureAwait(false));
        }

        if (results.Count == 0)
        {
            throw new AriadneGeneralException("No valid EQLXML found");
        }

        return results;
    }

    /// <summary>Parses and runs a document.</summary>
    /// <param name="xml">The document text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>One result element per operation.</returns>
    public Task<IReadOnlyList<XElement>> ExecuteAsync(string xml, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return ExecuteAsync(XElement.Parse(xml), cancellationToken);
    }

    private static bool IsOperation(string name) => name is
        "CreateEntityType" or "DeleteEntityType" or "AlterEntityType"
        or "CreateDirectionalLinkType" or "CreateNonDirectionalLinkType" or "DeleteLinkType" or "AlterLinkType"
        or "DescribeAttribute" or "DescribeEntityType" or "DescribeLinkType" or "ListEntityTypes" or "ListLinkTypes"
        or "CreateEntity" or "DeleteEntity" or "UpdateEntity" or "CreateLink" or "DeleteLink" or "UpdateLink" or "SearchQuery";

    private async Task<XElement> ExecuteOperationAsync(XElement operation, CancellationToken cancellationToken)
    {
        switch (operation.Name.LocalName)
        {
            case "CreateEntityType":
                return await _operations.CreateEntityTypeAsync(_reader.ReadCreateEntityType(operation), cancellationToken).ConfigureAwait(false);
            case "DeleteEntityType":
                var (entityNamespace, entityName) = _reader.EntityTypeRef(operation);
                return await _operations.DeleteEntityTypeAsync(entityNamespace, entityName, cancellationToken).ConfigureAwait(false);
            case "AlterEntityType":
                return await _operations.AlterEntityTypeAsync(_reader.ReadAlterEntityType(operation), cancellationToken).ConfigureAwait(false);
            case "CreateDirectionalLinkType":
                return await _operations.CreateLinkTypeAsync(_reader.ReadCreateLinkType(operation, true), true, cancellationToken).ConfigureAwait(false);
            case "CreateNonDirectionalLinkType":
                return await _operations.CreateLinkTypeAsync(_reader.ReadCreateLinkType(operation, false), false, cancellationToken).ConfigureAwait(false);
            case "DeleteLinkType":
                var (linkNamespace, linkName) = _reader.LinkTypeRef(operation);
                return await _operations.DeleteLinkTypeAsync(linkNamespace, linkName, cancellationToken).ConfigureAwait(false);
            case "AlterLinkType":
                return await _operations.AlterLinkTypeAsync(_reader.ReadAlterLinkType(operation), cancellationToken).ConfigureAwait(false);
            case "DescribeAttribute":
                var (attributeNamespace, attributeName) = _reader.TypeRef(operation, "AttributeTypeUrl", ["AttributeName"]);
                return await _operations.DescribeAttributeAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false);
            case "DescribeEntityType":
                var (describedNamespace, describedName) = _reader.EntityTypeRef(operation);
                return await _operations.DescribeEntityTypeAsync(describedNamespace, describedName, cancellationToken).ConfigureAwait(false);
            case "DescribeLinkType":
                var (describedLinkNamespace, describedLinkName) = _reader.LinkTypeRef(operation);
                return await _operations.DescribeLinkTypeAsync(describedLinkNamespace, describedLinkName, cancellationToken).ConfigureAwait(false);
            case "ListEntityTypes":
                return await _operations.ListEntityTypesAsync(cancellationToken).ConfigureAwait(false);
            case "ListLinkTypes":
                return await _operations.ListLinkTypesAsync(cancellationToken).ConfigureAwait(false);
            case "CreateEntity":
                return await CreateEntityAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DeleteEntity":
                return await _operations.DeleteEntitiesAsync(ReadEntitySearch(operation), cancellationToken).ConfigureAwait(false);
            case "UpdateEntity":
                var updated = operation.Element("EntityAttributes")?.Elements("EntityAttribute").Select(a => ((string?)a.Attribute("name") ?? string.Empty, (string?)a.Attribute("value"))) ?? [];
                return await _operations.UpdateEntitiesAsync(ReadEntitySearch(operation), updated, cancellationToken).ConfigureAwait(false);
            case "UpdateLink":
                return AriadneOperations.NotSupported("UpdateLink", AriadneOperations.UpdateLinkMessage);
            case "CreateLink":
                return await _operations.CreateLinkAsync(_reader.ReadLink(operation), cancellationToken).ConfigureAwait(false);
            case "DeleteLink":
                return await _operations.DeleteLinkAsync(_reader.ReadLink(operation), cancellationToken).ConfigureAwait(false);
            case "SearchQuery":
                return await SearchAsync(operation, cancellationToken).ConfigureAwait(false);
            default:
                throw new AriadneGeneralException("No valid EQLXML found");
        }
    }

    /// <summary>Reads the entity type and Where clause of a DeleteEntity or UpdateEntity as a search that selects the UIDs.</summary>
    private SimpleSearchQuery ReadEntitySearch(XElement operation)
    {
        var (ns, name) = _reader.EntityTypeRef(operation);
        var search = new SimpleSearchQuery();
        search.EntityTypes.Add(new AriadneEntityType(ns, name));
        foreach (var condition in AriadneXmlReader.ReadWhere(operation.Element("Where")))
        {
            var holder = new AriadneSearchEntity();
            holder.Attributes.Add(condition);
            search.AndFilters.Add(holder);
        }

        return search;
    }

    private Task<XElement> CreateEntityAsync(XElement operation, CancellationToken cancellationToken)
    {
        var (ns, name) = _reader.EntityTypeRef(operation);
        var attributes = operation.Descendants("EntityAttribute").Select(a => ((string?)a.Attribute("name") ?? string.Empty, (string?)a.Attribute("value")));
        return _operations.CreateEntityAsync(ns, name, (string?)operation.Attribute("queryAs"), attributes, cancellationToken);
    }

    private async Task<XElement> SearchAsync(XElement operation, CancellationToken cancellationToken)
    {
        if (NetworkSearchXml.IsNetwork(operation))
        {
            var networkQuery = await NetworkSearchXml.ReadAsync(operation, _reader, _operations.Schema, cancellationToken).ConfigureAwait(false);
            return await _operations.SearchNetworkAsync(networkQuery, cancellationToken).ConfigureAwait(false);
        }

        return await _operations.SearchAsync(_reader.ReadSimpleSearch(operation), cancellationToken).ConfigureAwait(false);
    }
}
