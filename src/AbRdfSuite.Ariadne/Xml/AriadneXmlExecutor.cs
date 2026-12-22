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
    private readonly DmlService _dml;
    private readonly DescribeService _describe;
    private readonly TabularSearchService _search;
    private readonly NetworkSearchService _network;
    private readonly AriadneXmlReader _reader;

    /// <summary>Initializes a new instance of the <see cref="AriadneXmlExecutor"/> class.</summary>
    /// <param name="connector">The store to run against.</param>
    /// <param name="graphFor">Chooses the graph for a namespace; see <see cref="Ddl.DdlGraphs"/>.</param>
    /// <param name="newUid">Makes identifiers for new entities.</param>
    /// <param name="defaultNamespace">The namespace for type names that are not IRIs, such as <c>Person</c> in <c>CREATE ENTITY_TYPE Person</c>. Without one, such names are rejected.</param>
    public AriadneXmlExecutor(IStoreConnector connector, Func<string, Uri?>? graphFor = null, Func<string>? newUid = null, string defaultNamespace = "")
    {
        ArgumentNullException.ThrowIfNull(connector);
        _dml = new DmlService(connector, graphFor, newUid);
        _describe = new DescribeService(connector);
        _search = new TabularSearchService(connector);
        _network = new NetworkSearchService(connector);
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
                return await CreateEntityTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DeleteEntityType":
                return await DeleteEntityTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "AlterEntityType":
                return await AlterEntityTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "CreateDirectionalLinkType":
                return await CreateLinkTypeAsync(operation, true, cancellationToken).ConfigureAwait(false);
            case "CreateNonDirectionalLinkType":
                return await CreateLinkTypeAsync(operation, false, cancellationToken).ConfigureAwait(false);
            case "DeleteLinkType":
                return await DeleteLinkTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "AlterLinkType":
                return await AlterLinkTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DescribeAttribute":
                return await DescribeAttributeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DescribeEntityType":
                return await DescribeEntityTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DescribeLinkType":
                return await DescribeLinkTypeAsync(operation, cancellationToken).ConfigureAwait(false);
            case "ListEntityTypes":
                return DescribeXml.EntityTypeList(await _describe.ListEntityTypesAsync(cancellationToken).ConfigureAwait(false));
            case "ListLinkTypes":
                return DescribeXml.LinkTypeList(await _describe.ListLinkTypesAsync(cancellationToken).ConfigureAwait(false));
            case "CreateEntity":
                return await CreateEntityAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DeleteEntity":
                return NotSupported(operation, "DeleteEntity with a Where clause is not supported yet (see the follow-up issue for update and delete by search)");
            case "UpdateEntity":
                return NotSupported(operation, "UpdateEntity is not supported yet (see the follow-up issue for update and delete by search)");
            case "UpdateLink":
                return NotSupported(operation, "UpdateLink is not supported yet");
            case "CreateLink":
                return await CreateLinkAsync(operation, cancellationToken).ConfigureAwait(false);
            case "DeleteLink":
                return await DeleteLinkAsync(operation, cancellationToken).ConfigureAwait(false);
            case "SearchQuery":
                return await SearchAsync(operation, cancellationToken).ConfigureAwait(false);
            default:
                throw new AriadneGeneralException("No valid EQLXML found");
        }
    }

    private static XElement NotSupported(XElement operation, string message) =>
        new(operation.Name.LocalName + "Result", message);

    private async Task<XElement> CreateEntityTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var entityType = _reader.ReadCreateEntityType(operation);
        const string Result = "CreateEntityTypeResult";
        if (await _dml.Schema.EntityTypes.ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false))
        {
            return new XElement(Result, $"{entityType.EntityName} not added - already exists");
        }

        await _dml.Schema.EntityTypes.AddAsync(entityType, cancellationToken).ConfigureAwait(false);
        return new XElement(Result, $"{entityType.EntityName} added");
    }

    private async Task<XElement> DeleteEntityTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var (ns, name) = _reader.EntityTypeRef(operation);
        if (!await _dml.Schema.EntityTypes.ExistsAsync(ns, name, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("DeleteEntityTypeResult", $"{name} does not exist");
        }

        await _dml.Schema.EntityTypes.DeleteAsync(ns, name, cancellationToken).ConfigureAwait(false);
        return new XElement("DeleteEntityTypeResult", $"{name} deleted");
    }

    private async Task<XElement> AlterEntityTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var entityType = _reader.ReadAlterEntityType(operation);
        if (!await _dml.Schema.EntityTypes.ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("AlterEntityTypeResult", $"{entityType.EntityName} does not exist");
        }

        await _dml.Schema.EntityTypes.AlterAsync(entityType, cancellationToken).ConfigureAwait(false);
        return new XElement("AlterEntityTypeResult", $"{entityType.EntityName} altered");
    }

    private async Task<XElement> CreateLinkTypeAsync(XElement operation, bool uniDirectional, CancellationToken cancellationToken)
    {
        var linkType = _reader.ReadCreateLinkType(operation, uniDirectional);
        var result = uniDirectional ? "CreateDirectionalLinkTypeResult" : "CreateNonDirectionalLinkTypeResult";
        if (await _dml.Schema.LinkTypes.ExistsAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, cancellationToken).ConfigureAwait(false))
        {
            return new XElement(result, $"{linkType.LinkTypeName} not added - already exists");
        }

        await _dml.Schema.LinkTypes.AddAsync(linkType, cancellationToken).ConfigureAwait(false);
        return new XElement(result, $"{linkType.LinkTypeName} added");
    }

    private async Task<XElement> DeleteLinkTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var (ns, name) = _reader.LinkTypeRef(operation);
        if (!await _dml.Schema.LinkTypes.ExistsAsync(ns, name, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("DeleteLinkTypeResult", $"{name} does not exist");
        }

        await _dml.Schema.LinkTypes.DeleteAsync(ns, name, cancellationToken).ConfigureAwait(false);
        return new XElement("DeleteLinkTypeResult", $"{name} deleted");
    }

    private async Task<XElement> AlterLinkTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var linkType = _reader.ReadAlterLinkType(operation);
        var original = linkType.LinkTypeOriginalName ?? linkType.LinkTypeName;
        if (!await _dml.Schema.LinkTypes.ExistsAsync(linkType.LinkTypeNamespace, original, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("AlterLinkTypeResult", $"{original} does not exist");
        }

        await _dml.Schema.LinkTypes.AlterAsync(linkType, cancellationToken).ConfigureAwait(false);
        return new XElement("AlterLinkTypeResult", $"{linkType.LinkTypeName} altered");
    }

    private async Task<XElement> DescribeAttributeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var (ns, name) = _reader.TypeRef(operation, "AttributeTypeUrl", ["AttributeName"]);
        try
        {
            var attribute = await _describe.GetAttributeTypeAsync(ns, name, cancellationToken).ConfigureAwait(false);
            return DescribeXml.AttributeType(attribute);
        }
        catch (AriadneRecordMissingException)
        {
            return new XElement("DescribeAttributeResult", $"{name} does not exist");
        }
    }

    private async Task<XElement> DescribeEntityTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var (ns, name) = _reader.EntityTypeRef(operation);
        try
        {
            var entityType = await _describe.GetEntityTypeAsync(ns, name, cancellationToken).ConfigureAwait(false);
            var children = await _describe.GetChildEntityTypesAsync(ns, name, cancellationToken).ConfigureAwait(false);
            return DescribeXml.EntityType(entityType, children.ToList());
        }
        catch (AriadneRecordMissingException)
        {
            return new XElement("Error", new XElement("DescribeEntityTypeResult", $"{name} does not exist"));
        }
    }

    private async Task<XElement> DescribeLinkTypeAsync(XElement operation, CancellationToken cancellationToken)
    {
        var (ns, name) = _reader.LinkTypeRef(operation);
        try
        {
            var linkType = await _describe.GetLinkTypeAsync(ns, name, cancellationToken).ConfigureAwait(false);
            return DescribeXml.LinkType(linkType);
        }
        catch (AriadneRecordMissingException)
        {
            return new XElement("DescribeLinkTypeResult", $"{name} doesn't exist");
        }
    }

    private async Task<XElement> CreateEntityAsync(XElement operation, CancellationToken cancellationToken)
    {
        var result = new XElement("QueryResult", new XAttribute("type", "CreateEntity"));
        var queryAs = (string?)operation.Attribute("queryAs");
        if (queryAs is not null)
        {
            result.Add(new XAttribute("queryAs", queryAs));
        }

        var (ns, name) = _reader.EntityTypeRef(operation);
        var entity = new AriadneEntity { NamespaceParam = ns, EntityTypeName = name, QueryAs = queryAs };
        foreach (var attribute in operation.Descendants("EntityAttribute"))
        {
            var attributeName = (string?)attribute.Attribute("name") ?? string.Empty;
            var value = ((string?)attribute.Attribute("value"))?.Trim('\'');
            if (attributeName == Ddl.SchemaVocabulary.RdfsLabel)
            {
                entity.EntityLabel = value;
                continue;
            }

            var attributeNamespace = ns;
            if (!Sparql.RdfNames.IsAbsoluteIri(attributeName))
            {
                try
                {
                    attributeNamespace = await _dml.Schema.AttributeTypes.GetNamespaceInEntityTypeAsync(ns, name, attributeName, cancellationToken).ConfigureAwait(false);
                }
                catch (AriadneGeneralException)
                {
                    result.Add(new XElement("Message", $"Entity could not be added - '{attributeName}' does not exist in database"));
                    return result;
                }
            }

            entity.Attributes.Add(new AriadneEntityAttribute(attributeNamespace, attributeName, value));
        }

        try
        {
            var uid = await _dml.Entities.AddAsync(entity, cancellationToken).ConfigureAwait(false);
            result.Add(new XElement("Message", $"Entity {uid} added"));
            result.Add(new XElement("UID", entity.NamespaceParam + uid));
        }
        catch (AriadneRecordMissingException ex)
        {
            result.Add(new XElement("Message", $"Entity could not be added - '{ex.ItemTypeMissing}' does not exist in database"));
        }
        catch (AriadneDomainRangeException ex)
        {
            result.Add(new XElement("Message", $"Entity could not be added - '{ex.AttributeOfException}' is not in the domain of '{ex.Domain}'"));
        }

        return result;
    }

    private async Task<XElement> CreateLinkAsync(XElement operation, CancellationToken cancellationToken)
    {
        var link = _reader.ReadLink(operation);
        try
        {
            await _dml.Links.AddAsync(link, cancellationToken).ConfigureAwait(false);
            return new XElement("CreateLinkResult", $"link {link.LinkDescription} added UID {link.FromUid} and UID {link.ToUid}");
        }
        catch (AriadneDuplicateLinkException ex)
        {
            return new XElement("CreateLinkResult", $"link not added: link already exists of type '{ex.DuplicateLink.LinkDescription}' between UID {ex.DuplicateLink.FromUid} and UID {ex.DuplicateLink.ToUid}");
        }
        catch (AriadneRecordMissingException ex)
        {
            return new XElement("CreateLinkResult", $"link not added: item '{ex.ItemTypeMissing}' value '{ex.ItemMissing}'doesn't exist");
        }
        catch (AriadneDomainRangeException ex)
        {
            return new XElement("CreateLinkResult", $"link not added: '{ex.AttributeOfException}' is not in the domain or range of '{ex.Domain}'");
        }
    }

    private async Task<XElement> DeleteLinkAsync(XElement operation, CancellationToken cancellationToken)
    {
        var link = _reader.ReadLink(operation);
        try
        {
            await _dml.Links.DeleteAsync(link, cancellationToken).ConfigureAwait(false);
            return new XElement("DeleteLinkResult", "Link Deleted");
        }
        catch (AriadneRecordMissingException ex)
        {
            return new XElement("DeleteLinkResult", $"Link not deleted: Link item type '{ex.ItemTypeMissing}' with value '{ex.ItemMissing}' does not exist");
        }
    }

    private async Task<XElement> SearchAsync(XElement operation, CancellationToken cancellationToken)
    {
        if (NetworkSearchXml.IsNetwork(operation))
        {
            var networkQuery = await NetworkSearchXml.ReadAsync(operation, _reader, _dml.Schema, cancellationToken).ConfigureAwait(false);
            return NetworkSearchXml.Write(await _network.ExecuteAsync(networkQuery, cancellationToken).ConfigureAwait(false));
        }

        var query = _reader.ReadSimpleSearch(operation);
        var table = await _search.ExecuteAsync(query, cancellationToken).ConfigureAwait(false);
        var result = new XElement("QueryResult", new XAttribute("type", "searchResult"));
        if (query.QueryAs is not null)
        {
            result.Add(new XAttribute("queryAs", query.QueryAs));
        }

        foreach (var row in table.Rows)
        {
            var tabular = new XElement("TabularResult");
            foreach (var column in table.Variables)
            {
                tabular.Add(new XElement("Result", new XAttribute("name", column), new XAttribute("value", row.TryGetValue(column, out var value) ? value ?? string.Empty : string.Empty)));
            }

            result.Add(tabular);
        }

        return result;
    }
}
