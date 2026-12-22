using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Describe;

/// <summary>
/// Reads the schema back from the store: entity types, link types and attribute types, as model objects.
/// Port of the legacy <c>DescribeEntityType</c>, <c>DescribeLinkType</c> and <c>DescribeAttribute</c>. See <see cref="DescribeXml"/> for the legacy XML shapes.
/// </summary>
/// <remarks>Lists are sorted by name so the output does not depend on the order the store returns rows in.</remarks>
public sealed class DescribeService
{
    private readonly DdlContext _context;
    private readonly DdlService _schema;

    /// <summary>Initializes a new instance of the <see cref="DescribeService"/> class.</summary>
    /// <param name="connector">The store to read from.</param>
    public DescribeService(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _context = new DdlContext(connector, DdlGraphs.DefaultGraph);
        _schema = new DdlService(connector);
    }

    /// <summary>Describes an attribute type: label, XSD data type and the entity types that use it.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The attribute type.</returns>
    /// <exception cref="AriadneRecordMissingException">The attribute type does not exist.</exception>
    public async Task<AriadneAttributeType> GetAttributeTypeAsync(string attributeNamespace, string attributeName, CancellationToken cancellationToken = default)
    {
        if (!await _schema.AttributeTypes.ExistsAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Describe attribute type", "attribute type", attributeName);
        }

        var (ns, name) = DdlContext.Split(attributeNamespace, attributeName);
        var type = new AriadneAttributeType { AttributeNamespace = ns, AttributeName = name };
        foreach (var (predicate, value) in await GetStatementsAsync(ns + name, cancellationToken).ConfigureAwait(false))
        {
            switch (predicate)
            {
                case SchemaVocabulary.RdfsLabel:
                    type.AttributeLabel = value;
                    break;
                case SchemaVocabulary.RdfsRange:
                    type.DataType = RdfNames.IsAbsoluteIri(value) ? RdfNames.SplitIri(value).LocalName : value;
                    break;
                case SchemaVocabulary.RdfsDomain:
                    var (domainNs, domainName) = RdfNames.SplitIri(value);
                    type.Domains.Add(new SemanticUri(domainNs, domainName));
                    break;
            }
        }

        return type;
    }

    /// <summary>Describes an entity type: label, parent type and attribute types.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The entity type.</returns>
    /// <exception cref="AriadneRecordMissingException">The entity type does not exist.</exception>
    public async Task<AriadneEntityType> GetEntityTypeAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default)
    {
        if (!await _schema.EntityTypes.ExistsAsync(entityNamespace, entityTypeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Describe entity type", "entity type", entityTypeName);
        }

        var (ns, name) = DdlContext.Split(entityNamespace, entityTypeName);
        var type = new AriadneEntityType { EntityNamespace = ns, EntityName = name };
        foreach (var (predicate, value) in await GetStatementsAsync(ns + name, cancellationToken).ConfigureAwait(false))
        {
            switch (predicate)
            {
                case SchemaVocabulary.RdfsLabel:
                    type.EntityLabel = value;
                    break;
                case SchemaVocabulary.RdfsSubClassOf:
                    type.IsSubclassOf = RdfNames.IsAbsoluteIri(value) && !RdfNames.IsBlankNode(value) ? RdfNames.SplitIri(value).LocalName : value;
                    break;
            }
        }

        var attributes = await _schema.AttributeTypes.GetForEntityTypeAsync(ns, name, cancellationToken).ConfigureAwait(false);
        foreach (var attribute in attributes.OrderBy(a => a.AttributeNamespace + a.AttributeName, StringComparer.Ordinal))
        {
            type.EntAttributes.Add(await GetAttributeTypeAsync(attribute.AttributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false));
        }

        return type;
    }

    /// <summary>Describes a link type: label, directionality, domains and ranges.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The link type.</returns>
    /// <exception cref="AriadneRecordMissingException">The link type does not exist.</exception>
    public async Task<AriadneLinkType> GetLinkTypeAsync(string linkNamespace, string linkName, CancellationToken cancellationToken = default)
    {
        if (!await _schema.LinkTypes.ExistsAsync(linkNamespace, linkName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Describe link type", "link type", linkName);
        }

        var (ns, name) = DdlContext.Split(linkNamespace, linkName);
        var type = new AriadneLinkType { LinkTypeNamespace = ns, LinkTypeName = name };
        foreach (var (predicate, value) in await GetStatementsAsync(ns + name, cancellationToken).ConfigureAwait(false))
        {
            switch (predicate)
            {
                case SchemaVocabulary.RdfsLabel:
                    type.LinkLabel = value;
                    break;
                case SchemaVocabulary.RdfsDomain:
                    type.Domains.Add(ToSemanticUri(value));
                    break;
                case SchemaVocabulary.RdfsRange:
                    type.Ranges.Add(ToSemanticUri(value));
                    break;
            }
        }

        type.IsUniDirectional = await _schema.LinkTypes.IsUniDirectionalAsync(ns, name, cancellationToken).ConfigureAwait(false);
        return type;
    }

    /// <summary>Lists every entity type.</summary>
    /// <remarks>The legacy engine listed only the types that are direct subclasses of <c>owl:Thing</c>, which hid subclasses. Every <c>owl:Class</c> is listed now.</remarks>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The entity types as namespace and name.</returns>
    public Task<IReadOnlyList<SemanticUri>> ListEntityTypesAsync(CancellationToken cancellationToken = default) =>
        ListAsync(SchemaVocabulary.OwlClass, cancellationToken);

    /// <summary>Lists every link type.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The link types as namespace and name.</returns>
    public Task<IReadOnlyList<SemanticUri>> ListLinkTypesAsync(CancellationToken cancellationToken = default) =>
        ListAsync(SchemaVocabulary.OwlObjectProperty, cancellationToken);

    /// <summary>Lists the direct subclasses of an entity type.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The local names of the child types, sorted.</returns>
    public async Task<IReadOnlyList<string>> GetChildEntityTypesAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default)
    {
        var parent = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, entityTypeName));
        var children = await _context.SelectColumnAsync("x", $"?x {SparqlTerms.Iri(SchemaVocabulary.RdfsSubClassOf)} {parent} .", cancellationToken).ConfigureAwait(false);
        return [.. children.Where(c => !RdfNames.IsBlankNode(c)).Select(c => RdfNames.SplitIri(c).LocalName).Order(StringComparer.Ordinal)];
    }

    private static SemanticUri ToSemanticUri(string iri)
    {
        var (ns, name) = RdfNames.SplitIri(iri);
        return new SemanticUri(ns, name);
    }

    private async Task<IReadOnlyList<SemanticUri>> ListAsync(string classIri, CancellationToken cancellationToken)
    {
        var iris = await _context.SelectColumnAsync("x", $"?x {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {SparqlTerms.Iri(classIri)} .", cancellationToken).ConfigureAwait(false);
        return [.. iris.Order(StringComparer.Ordinal).Select(ToSemanticUri)];
    }

    private async Task<IReadOnlyList<(string Predicate, string Value)>> GetStatementsAsync(string subjectIri, CancellationToken cancellationToken)
    {
        var query = $"SELECT DISTINCT ?p ?o WHERE {{ {DdlContext.Anywhere($"{SparqlTerms.Iri(subjectIri)} ?p ?o .")} }}";
        var result = await _context.Connector.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        return [.. result.Rows
            .Where(row => row["p"] is not null && row["o"] is not null)
            .Select(row => (row["p"]!, row["o"]!))
            .OrderBy(pair => pair.Item1, StringComparer.Ordinal)
            .ThenBy(pair => pair.Item2, StringComparer.Ordinal)];
    }
}
