using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>Creates, changes and deletes attribute types. Port of the legacy <c>DDLAttributeType</c>.</summary>
public sealed class AttributeTypeDdl
{
    private readonly DdlContext _context;
    private readonly DdlService _service;

    internal AttributeTypeDdl(DdlContext context, DdlService service)
    {
        _context = context;
        _service = service;
    }

    /// <summary>Tests whether an attribute type exists.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the attribute type exists.</returns>
    public Task<bool> ExistsAsync(string attributeNamespace, string attributeName, CancellationToken cancellationToken = default) =>
        _context.AskAsync(DdlContext.Resolve(attributeNamespace, attributeName), SchemaVocabulary.RdfType, SchemaVocabulary.OwlDatatypeProperty, cancellationToken);

    /// <summary>Creates an attribute type and binds it to its domains. Every domain must be an existing entity type.</summary>
    /// <param name="attributeType">The attribute type. <see cref="AriadneAttributeType.AttributeNamespace"/> and the label default from the name; the value is not modified.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneGeneralException">The attribute type already exists, or a domain does not exist.</exception>
    public Task AddAsync(AriadneAttributeType attributeType, CancellationToken cancellationToken = default) =>
        AddAsync(attributeType, null, cancellationToken);

    /// <summary>Adds an attribute type for an entity type that is being created by the same operation, so the store may not hold it yet
    /// (inside a transaction it is only buffered).</summary>
    internal async Task AddAsync(AriadneAttributeType attributeType, SemanticUri? typeBeingCreated, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attributeType);
        var (ns, name) = DdlContext.Split(attributeType.AttributeNamespace, attributeType.AttributeName);
        if (await ExistsAsync(ns, name, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException($"Attribute {name} already exists");
        }

        var subject = SparqlTerms.Iri(ns + name);
        var triples = new List<Triple>
        {
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfType), SparqlTerms.Iri(SchemaVocabulary.OwlDatatypeProperty)),
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsLabel), SparqlTerms.Literal(string.IsNullOrEmpty(attributeType.AttributeLabel) ? name : attributeType.AttributeLabel)),
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsRange), SparqlTerms.Iri(SchemaVocabulary.XsdNamespace + attributeType.DataType)),
        };

        foreach (var domain in attributeType.Domains)
        {
            if (domain.FullUri != typeBeingCreated?.FullUri
                && !await _service.EntityTypes.ExistsAsync(domain.UriNamespace, domain.UriIdentifier, cancellationToken).ConfigureAwait(false))
            {
                throw new AriadneGeneralException(
                    $"Insert attribute type error: Can't add domain - Entity type {domain.FullUri} doesn't exist");
            }

            triples.Add(new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsDomain), SparqlTerms.Iri(domain.FullUri)));
        }

        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(ns), triples), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes an attribute type together with every value of that type.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task DeleteAsync(string attributeNamespace, string attributeName, CancellationToken cancellationToken = default)
    {
        var iri = SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName));
        return _context.UpdateAsync(
            [
                .. DdlContext.DeleteAnywhere($"?x {iri} ?value .", $"?x {iri} ?value ."),
                .. DdlContext.DeleteAnywhere($"{iri} ?y ?value .", $"{iri} ?y ?value ."),
            ],
            cancellationToken);
    }

    /// <summary>Lists the attribute types whose domain is an entity type.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The attribute types, with namespace and name set.</returns>
    public async Task<IReadOnlyList<AriadneAttributeType>> GetForEntityTypeAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default)
    {
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, entityTypeName));
        var iris = await _context.SelectColumnAsync(
            "x",
            $"?x {SparqlTerms.Iri(SchemaVocabulary.RdfsDomain)} {entity} . ?x {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {SparqlTerms.Iri(SchemaVocabulary.OwlDatatypeProperty)} .",
            cancellationToken).ConfigureAwait(false);
        return [.. iris.Select(iri =>
        {
            var (ns, name) = RdfNames.SplitIri(iri);
            return new AriadneAttributeType { AttributeNamespace = ns, AttributeName = name };
        })];
    }

    /// <summary>Tests whether an attribute type is bound to more than one entity type.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when more than one domain is bound.</returns>
    public async Task<bool> IsBoundToMultipleDomainsAsync(string attributeNamespace, string attributeName, CancellationToken cancellationToken = default)
    {
        var iri = SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName));
        var domains = await _context.SelectColumnAsync("z", $"{iri} {SparqlTerms.Iri(SchemaVocabulary.RdfsDomain)} ?z .", cancellationToken).ConfigureAwait(false);
        return domains.Count > 1;
    }

    /// <summary>Tests whether an entity type is a domain of an attribute type.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="attributeNamespace">The attribute namespace. When empty, the entity namespace is used.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the attribute type has the entity type as a domain.</returns>
    public Task<bool> IsEntityTypeInDomainAsync(string entityNamespace, string entityTypeName, string attributeNamespace, string attributeName, CancellationToken cancellationToken = default)
    {
        var entity = DdlContext.Resolve(entityNamespace, entityTypeName);
        var attribute = DdlContext.Resolve(string.IsNullOrEmpty(attributeNamespace) ? entityNamespace : attributeNamespace, attributeName);
        return _context.AskAsync(attribute, SchemaVocabulary.RdfsDomain, entity, cancellationToken);
    }

    /// <summary>Adds an entity type to the domain of an attribute type. Does nothing if it is already bound.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="domain">The entity type to add.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the domain was added, <see langword="false"/> when it was already bound.</returns>
    public async Task<bool> AddDomainAsync(string attributeNamespace, string attributeName, SemanticUri domain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domain);
        var attribute = DdlContext.Resolve(attributeNamespace, attributeName);
        if (await _context.AskAsync(attribute, SchemaVocabulary.RdfsDomain, domain.FullUri, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var triple = new Triple(SparqlTerms.Iri(attribute), SparqlTerms.Iri(SchemaVocabulary.RdfsDomain), SparqlTerms.Iri(domain.FullUri));
        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(DdlContext.Split(attributeNamespace, attributeName).Namespace), [triple]), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Removes an entity type from the domain of an attribute type and deletes the values of that attribute on entities of that type.
    /// </summary>
    /// <remarks>The legacy engine deleted every triple of each affected entity here. Only the attribute values are removed now.</remarks>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="domain">The entity type to remove.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task RemoveDomainAsync(string attributeNamespace, string attributeName, SemanticUri domain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domain);
        var attribute = SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName));
        var domainIri = SparqlTerms.Iri(domain.FullUri);
        var type = SparqlTerms.Iri(SchemaVocabulary.RdfType);
        var rdfsDomain = SparqlTerms.Iri(SchemaVocabulary.RdfsDomain);
        return _context.UpdateAsync(
            [
                // The entity's type triple and its attribute value may sit in different graphs.
                $"DELETE {{ ?x {attribute} ?z . }} WHERE {{ {DdlContext.Anywhere($"?x {type} {domainIri} .", "t")} ?x {attribute} ?z . }}",
                $"DELETE {{ GRAPH ?g {{ ?x {attribute} ?z . }} }} WHERE {{ {DdlContext.Anywhere($"?x {type} {domainIri} .", "t")} GRAPH ?g {{ ?x {attribute} ?z . }} }}",
                .. DdlContext.DeleteAnywhere($"{attribute} {rdfsDomain} {domainIri} .", $"{attribute} {rdfsDomain} {domainIri} ."),
            ],
            cancellationToken);
    }

    /// <summary>Gets the XSD local name of an attribute type's data type, for example <c>integer</c>.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The data type name, or <see langword="null"/> when the attribute type has no XSD range.</returns>
    public async Task<string?> GetDataTypeAsync(string attributeNamespace, string attributeName, CancellationToken cancellationToken = default)
    {
        var iri = SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName));
        var ranges = await _context.SelectColumnAsync("z", $"{iri} {SparqlTerms.Iri(SchemaVocabulary.RdfsRange)} ?z .", cancellationToken).ConfigureAwait(false);
        return ranges
            .Where(range => range.StartsWith(SchemaVocabulary.XsdNamespace, StringComparison.Ordinal))
            .Select(range => range[SchemaVocabulary.XsdNamespace.Length..])
            .LastOrDefault();
    }

    /// <summary>Changes the data type of an attribute type that has no values yet.</summary>
    /// <param name="attributeNamespace">The namespace, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="newDataType">The XSD local name, for example <c>decimal</c>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneRecordMissingException">The attribute type does not exist.</exception>
    /// <exception cref="AriadneGeneralException">The attribute type already has values.</exception>
    public async Task ChangeDataTypeAsync(string attributeNamespace, string attributeName, string newDataType, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newDataType);
        if (!await ExistsAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Change data type", "attribute type", attributeName);
        }

        var iri = SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName));
        if (await _context.AskPatternAsync($"?x {iri} ?z .", cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException(
                $"Attribute type {attributeName} has instances - can't change datatype. Delete attribute type and reinsert");
        }

        var range = SparqlTerms.Iri(SchemaVocabulary.RdfsRange);
        var oldRange = $"{iri} {range} ?old .";
        var newRange = $"{iri} {range} {SparqlTerms.Iri(SchemaVocabulary.XsdNamespace + newDataType)} .";
        await _context.UpdateAsync(
            [
                $"DELETE {{ {oldRange} }} INSERT {{ {newRange} }} WHERE {{ {oldRange} FILTER(STRSTARTS(STR(?old), {SparqlTerms.Literal(SchemaVocabulary.XsdNamespace)})) }}",
                $"DELETE {{ GRAPH ?g {{ {oldRange} }} }} INSERT {{ GRAPH ?g {{ {newRange} }} }} WHERE {{ GRAPH ?g {{ {oldRange} FILTER(STRSTARTS(STR(?old), {SparqlTerms.Literal(SchemaVocabulary.XsdNamespace)})) }} }}",
            ],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Renames an attribute type, moving its metadata and every stored value to the new name.</summary>
    /// <param name="attributeNamespace">The namespace, used when a name is not an IRI.</param>
    /// <param name="oldName">The current local name or full IRI.</param>
    /// <param name="newName">The new local name or full IRI.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task RenameAsync(string attributeNamespace, string oldName, string newName, CancellationToken cancellationToken = default) =>
        _context.UpdateAsync(
            DdlContext.RenameIri(DdlContext.Resolve(attributeNamespace, oldName), DdlContext.Resolve(attributeNamespace, newName)),
            cancellationToken);

    /// <summary>Finds the namespace of the one attribute type with a given name in the domain of an entity type.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="attributeName">The local name of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The attribute namespace.</returns>
    /// <exception cref="AriadneGeneralException">No attribute type, or more than one, has that name.</exception>
    public async Task<string> GetNamespaceInEntityTypeAsync(string entityNamespace, string entityTypeName, string attributeName, CancellationToken cancellationToken = default)
    {
        var attributes = await GetForEntityTypeAsync(entityNamespace, entityTypeName, cancellationToken).ConfigureAwait(false);
        var matches = attributes.Where(a => a.AttributeName == attributeName).Select(a => a.AttributeNamespace).Distinct(StringComparer.Ordinal).ToList();
        return matches.Count switch
        {
            0 => throw new AriadneGeneralException("No attributes of this type exist in the domain of the entity type."),
            1 => matches[0],
            _ => throw new AriadneGeneralException(
                "Multiple attributes exist with this name in the domain of this entity type. Specify the attribute with its namespace."),
        };
    }
}
