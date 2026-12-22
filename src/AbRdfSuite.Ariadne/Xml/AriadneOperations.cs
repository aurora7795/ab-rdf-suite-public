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
/// The operations behind <see cref="AriadneXmlExecutor"/> and <see cref="Eql.EqlExecutor"/>: each takes model objects, runs them
/// through the services (which write the SPARQL) and answers in the legacy result XML. The two executors differ only in how
/// they build the model objects, so the SPARQL they send is the same by construction.
/// </summary>
internal sealed class AriadneOperations
{
    private readonly DmlService _dml;
    private readonly DescribeService _describe;
    private readonly TabularSearchService _search;
    private readonly NetworkSearchService _network;

    public AriadneOperations(IStoreConnector connector, Func<string, Uri?>? graphFor, Func<string>? newUid)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _dml = new DmlService(connector, graphFor, newUid);
        _describe = new DescribeService(connector);
        _search = new TabularSearchService(connector);
        _network = new NetworkSearchService(connector);
    }

    public const string UpdateLinkMessage = "UpdateLink is not supported yet";

    public Ddl.DdlService Schema => _dml.Schema;

    public async Task<XElement> CreateEntityTypeAsync(AriadneEntityType entityType, CancellationToken cancellationToken)
    {
        const string Result = "CreateEntityTypeResult";
        if (await _dml.Schema.EntityTypes.ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false))
        {
            return new XElement(Result, $"{entityType.EntityName} not added - already exists");
        }

        await _dml.Schema.EntityTypes.AddAsync(entityType, cancellationToken).ConfigureAwait(false);
        return new XElement(Result, $"{entityType.EntityName} added");
    }

    public async Task<XElement> DeleteEntityTypeAsync(string ns, string name, CancellationToken cancellationToken)
    {
        if (!await _dml.Schema.EntityTypes.ExistsAsync(ns, name, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("DeleteEntityTypeResult", $"{name} does not exist");
        }

        await _dml.Schema.EntityTypes.DeleteAsync(ns, name, cancellationToken).ConfigureAwait(false);
        return new XElement("DeleteEntityTypeResult", $"{name} deleted");
    }

    public async Task<XElement> AlterEntityTypeAsync(AriadneEntityType entityType, CancellationToken cancellationToken)
    {
        if (!await _dml.Schema.EntityTypes.ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("AlterEntityTypeResult", $"{entityType.EntityName} does not exist");
        }

        await _dml.Schema.EntityTypes.AlterAsync(entityType, cancellationToken).ConfigureAwait(false);
        return new XElement("AlterEntityTypeResult", $"{entityType.EntityName} altered");
    }

    public async Task<XElement> CreateLinkTypeAsync(AriadneLinkType linkType, bool uniDirectional, CancellationToken cancellationToken)
    {
        var result = uniDirectional ? "CreateDirectionalLinkTypeResult" : "CreateNonDirectionalLinkTypeResult";
        if (await _dml.Schema.LinkTypes.ExistsAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, cancellationToken).ConfigureAwait(false))
        {
            return new XElement(result, $"{linkType.LinkTypeName} not added - already exists");
        }

        await _dml.Schema.LinkTypes.AddAsync(linkType, cancellationToken).ConfigureAwait(false);
        return new XElement(result, $"{linkType.LinkTypeName} added");
    }

    public async Task<XElement> DeleteLinkTypeAsync(string ns, string name, CancellationToken cancellationToken)
    {
        if (!await _dml.Schema.LinkTypes.ExistsAsync(ns, name, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("DeleteLinkTypeResult", $"{name} does not exist");
        }

        await _dml.Schema.LinkTypes.DeleteAsync(ns, name, cancellationToken).ConfigureAwait(false);
        return new XElement("DeleteLinkTypeResult", $"{name} deleted");
    }

    public async Task<XElement> AlterLinkTypeAsync(AriadneLinkType linkType, CancellationToken cancellationToken)
    {
        var original = linkType.LinkTypeOriginalName ?? linkType.LinkTypeName;
        if (!await _dml.Schema.LinkTypes.ExistsAsync(linkType.LinkTypeNamespace, original, cancellationToken).ConfigureAwait(false))
        {
            return new XElement("AlterLinkTypeResult", $"{original} does not exist");
        }

        await _dml.Schema.LinkTypes.AlterAsync(linkType, cancellationToken).ConfigureAwait(false);
        return new XElement("AlterLinkTypeResult", $"{linkType.LinkTypeName} altered");
    }

    public async Task<XElement> DescribeAttributeAsync(string ns, string name, CancellationToken cancellationToken)
    {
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

    public async Task<XElement> DescribeEntityTypeAsync(string ns, string name, CancellationToken cancellationToken)
    {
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

    public async Task<XElement> DescribeLinkTypeAsync(string ns, string name, CancellationToken cancellationToken)
    {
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

    /// <summary>Creates an entity.</summary>
    /// <param name="ns">The namespace of the entity type.</param>
    /// <param name="name">The entity type.</param>
    /// <param name="queryAs">The query parameter, with its <c>%</c>, or <see langword="null"/>.</param>
    /// <param name="attributes">The attribute names and the values as written (quotes are removed here).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The result element.</returns>
    public async Task<XElement> CreateEntityAsync(string ns, string name, string? queryAs, IEnumerable<(string Name, string? Value)> attributes, CancellationToken cancellationToken)
    {
        var result = new XElement("QueryResult", new XAttribute("type", "CreateEntity"));
        if (queryAs is not null)
        {
            result.Add(new XAttribute("queryAs", queryAs));
        }

        var entity = new AriadneEntity { NamespaceParam = ns, EntityTypeName = name, QueryAs = queryAs };
        foreach (var (attributeName, rawValue) in attributes)
        {
            var value = rawValue?.Trim('\'');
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

    /// <summary>Deletes every entity of a type that matches a search, with its links.</summary>
    /// <param name="search">The search that finds the entities; it must have at least one filter, so a statement cannot empty a type by accident.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The result element.</returns>
    public async Task<XElement> DeleteEntitiesAsync(SimpleSearchQuery search, CancellationToken cancellationToken)
    {
        const string Result = "DeleteEntityResult";
        if (search.AndFilters.Count == 0)
        {
            return new XElement(Result, "Entities not deleted - DeleteEntity needs a Where clause");
        }

        List<string> uids;
        try
        {
            uids = await FindUidsAsync(search, cancellationToken).ConfigureAwait(false);
        }
        catch (AriadneGeneralException ex)
        {
            return new XElement(Result, "Entities not deleted - " + ex.Message);
        }

        foreach (var uid in uids)
        {
            var (ns, local) = Sparql.RdfNames.SplitIri(uid);
            await _dml.Entities.DeleteAsync(ns, local, cancellationToken).ConfigureAwait(false);
        }

        return new XElement(Result, $"{uids.Count} {(uids.Count == 1 ? "entity" : "entities")} deleted");
    }

    /// <summary>Sets attributes on every entity of a type that matches a search.</summary>
    /// <param name="search">The search that finds the entities; it must have at least one filter.</param>
    /// <param name="attributes">The attribute names and the values as written (quotes are removed here).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The result element.</returns>
    public async Task<XElement> UpdateEntitiesAsync(SimpleSearchQuery search, IEnumerable<(string Name, string? Value)> attributes, CancellationToken cancellationToken)
    {
        const string Result = "UpdateEntityResult";
        if (search.AndFilters.Count == 0)
        {
            return new XElement(Result, "Entities not updated - UpdateEntity needs a Where clause");
        }

        var type = search.EntityTypes[0];
        var resolved = new List<AriadneEntityAttribute>();
        try
        {
            foreach (var (name, rawValue) in attributes)
            {
                var value = rawValue?.Trim('\'');
                var attributeNamespace = type.EntityNamespace;
                if (!Sparql.RdfNames.IsAbsoluteIri(name) && name != Ddl.SchemaVocabulary.RdfsLabel)
                {
                    attributeNamespace = await _dml.Schema.AttributeTypes.GetNamespaceInEntityTypeAsync(type.EntityNamespace, type.EntityName, name, cancellationToken).ConfigureAwait(false);
                }

                resolved.Add(new AriadneEntityAttribute(attributeNamespace, name, value));
            }

            var uids = await FindUidsAsync(search, cancellationToken).ConfigureAwait(false);
            foreach (var uid in uids)
            {
                var (ns, local) = Sparql.RdfNames.SplitIri(uid);
                foreach (var attribute in resolved)
                {
                    await _dml.Entities.SetAttributeAsync(ns, local, attribute, cancellationToken).ConfigureAwait(false);
                }
            }

            return new XElement(Result, $"{uids.Count} {(uids.Count == 1 ? "entity" : "entities")} updated");
        }
        catch (AriadneRecordMissingException ex)
        {
            return new XElement(Result, $"Entities not updated - '{ex.ItemTypeMissing}' does not exist in database");
        }
        catch (AriadneDomainRangeException ex)
        {
            return new XElement(Result, $"Entities not updated - '{ex.AttributeOfException}' is not in the domain of '{ex.Domain}'");
        }
        catch (AriadneGeneralException ex)
        {
            return new XElement(Result, "Entities not updated - " + ex.Message);
        }
    }

    private async Task<List<string>> FindUidsAsync(SimpleSearchQuery search, CancellationToken cancellationToken)
    {
        var found = await _search.ExecuteAsync(search, cancellationToken).ConfigureAwait(false);
        return found.Rows.Select(row => row.GetValueOrDefault("UID")).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
    }

    public async Task<XElement> CreateLinkAsync(AriadneLink link, CancellationToken cancellationToken)
    {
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

    public async Task<XElement> DeleteLinkAsync(AriadneLink link, CancellationToken cancellationToken)
    {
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

    public async Task<XElement> SearchNetworkAsync(NetworkSearchQuery networkQuery, CancellationToken cancellationToken) =>
        NetworkSearchXml.Write(await _network.ExecuteAsync(networkQuery, cancellationToken).ConfigureAwait(false));

    public async Task<XElement> SearchAsync(SimpleSearchQuery query, CancellationToken cancellationToken)
    {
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

    public async Task<XElement> ListEntityTypesAsync(CancellationToken cancellationToken) =>
        DescribeXml.EntityTypeList(await _describe.ListEntityTypesAsync(cancellationToken).ConfigureAwait(false));

    public async Task<XElement> ListLinkTypesAsync(CancellationToken cancellationToken) =>
        DescribeXml.LinkTypeList(await _describe.ListLinkTypesAsync(cancellationToken).ConfigureAwait(false));

    public static XElement NotSupported(string operation, string message) => new(operation + "Result", message);
}
