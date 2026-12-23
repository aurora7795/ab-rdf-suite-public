using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>Creates, changes and deletes entity types. Port of the legacy <c>DDLEntityType</c>.</summary>
public sealed class EntityTypeDdl
{
    private readonly DdlContext _context;
    private readonly DdlService _service;

    internal EntityTypeDdl(DdlContext context, DdlService service)
    {
        _context = context;
        _service = service;
    }

    /// <summary>Tests whether an entity type exists.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the entity type exists.</returns>
    public Task<bool> ExistsAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default) =>
        _context.AskAsync(DdlContext.Resolve(entityNamespace, entityTypeName), SchemaVocabulary.RdfType, SchemaVocabulary.OwlClass, cancellationToken);

    /// <summary>Creates an entity type and its attribute types.</summary>
    /// <remarks>
    /// Differences from the legacy engine: the type is stored under its name (the legacy engine used the label), and the parent
    /// class name is no longer converted to upper case.
    /// </remarks>
    /// <param name="entityType">The entity type. Attribute types that do not exist are created with this entity type as a domain; existing ones are bound to it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the updates.</returns>
    /// <exception cref="AriadneGeneralException">The entity type already exists.</exception>
    public async Task AddAsync(AriadneEntityType entityType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType.EntityNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType.EntityName);
        if (await ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException($"Add Entity Type error: Entity type {entityType.EntityName} already exists");
        }

        var subject = SparqlTerms.Iri(entityType.EntityNamespace + entityType.EntityName);
        var parent = string.IsNullOrEmpty(entityType.IsSubclassOf)
            ? SparqlTerms.Iri(SchemaVocabulary.OwlThing)
            : SparqlTerms.Iri(DdlContext.Resolve(entityType.EntityNamespace, entityType.IsSubclassOf));
        Triple[] triples =
        [
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfType), SparqlTerms.Iri(SchemaVocabulary.OwlClass)),
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsLabel), SparqlTerms.Literal(string.IsNullOrEmpty(entityType.EntityLabel) ? entityType.EntityName : entityType.EntityLabel)),
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsSubClassOf), parent),
        ];
        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(entityType.EntityNamespace), triples), cancellationToken).ConfigureAwait(false);

        var domain = new SemanticUri(entityType.EntityNamespace, entityType.EntityName);
        foreach (var attribute in entityType.EntAttributes)
        {
            var attributeNamespace = string.IsNullOrEmpty(attribute.AttributeNamespace) ? entityType.EntityNamespace : attribute.AttributeNamespace;
            if (!await _service.AttributeTypes.ExistsAsync(attributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false))
            {
                var toCreate = new AriadneAttributeType
                {
                    AttributeNamespace = attributeNamespace,
                    AttributeName = attribute.AttributeName,
                    AttributeLabel = attribute.AttributeLabel,
                    DataType = attribute.DataType,
                };
                toCreate.Domains.Add(domain);
                await _service.AttributeTypes.AddAsync(toCreate, domain, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _service.AttributeTypes.AddDomainAsync(attributeNamespace, attribute.AttributeName, domain, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Deletes an entity type, its entities, the links to and from those entities, and its attribute types.
    /// Attribute types shared with other entity types are only unbound.
    /// </summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the updates.</returns>
    /// <exception cref="AriadneGeneralException">The entity type does not exist.</exception>
    public async Task DeleteAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(entityNamespace, entityTypeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException($"Entity type {entityTypeName} does not exist");
        }

        // Subclasses and their instances are not handled, as in the legacy engine.
        var typeIri = DdlContext.Resolve(entityNamespace, entityTypeName);
        var type = SparqlTerms.Iri(typeIri);
        var attributes = await _service.AttributeTypes.GetForEntityTypeAsync(entityNamespace, entityTypeName, cancellationToken).ConfigureAwait(false);
        foreach (var attribute in attributes)
        {
            if (await _service.AttributeTypes.IsBoundToMultipleDomainsAsync(attribute.AttributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false))
            {
                await UnbindAttributeAsync(entityNamespace, entityTypeName, attribute.AttributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _service.AttributeTypes.DeleteAsync(attribute.AttributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false);
            }
        }

        var rdfType = SparqlTerms.Iri(SchemaVocabulary.RdfType);
        var domain = SparqlTerms.Iri(SchemaVocabulary.RdfsDomain);
        var range = SparqlTerms.Iri(SchemaVocabulary.RdfsRange);
        await _context.UpdateAsync(
            [
                // Links that point at an entity of this type, then everything the entity says, then the type itself.
                .. DeleteWithEntities($"?s ?p ?e .", type),
                .. DeleteWithEntities($"?e ?p ?o .", type),
                .. DdlContext.DeleteAnywhere($"?x {domain} {type} .", $"?x {domain} {type} ."),
                .. DdlContext.DeleteAnywhere($"?x {range} {type} .", $"?x {range} {type} ."),
                .. DdlContext.DeleteAnywhere($"{type} ?y ?value .", $"{type} ?y ?value ."),
            ],
            cancellationToken).ConfigureAwait(false);

        static IEnumerable<string> DeleteWithEntities(string pattern, string type) =>
        [
            $"DELETE {{ {pattern} }} WHERE {{ {DdlContext.Anywhere($"?e {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {type} .", "t")} {pattern} }}",
            $"DELETE {{ GRAPH ?g {{ {pattern} }} }} WHERE {{ {DdlContext.Anywhere($"?e {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {type} .", "t")} GRAPH ?g {{ {pattern} }} }}",
        ];
    }

    /// <summary>Counts what <see cref="DeleteAsync"/> would remove along with an entity type.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The number of entities of the type and of distinct links from or to them.</returns>
    public async Task<(int Entities, int Links)> CountUsageAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default)
    {
        var type = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, entityTypeName));
        var rdfType = SparqlTerms.Iri(SchemaVocabulary.RdfType);
        var entities = await _context.SelectColumnAsync("x", $"?x {rdfType} {type} .", cancellationToken).ConfigureAwait(false);
        var declared = DdlContext.Anywhere($"?p {rdfType} {SparqlTerms.Iri(SchemaVocabulary.OwlObjectProperty)} .", "a");
        var link = DdlContext.Anywhere("?s ?p ?o .", "b");
        var from = DdlContext.Anywhere($"?s {rdfType} {type} .", "c");
        var to = DdlContext.Anywhere($"?o {rdfType} {type} .", "d");
        var links = await _context.Connector.QueryAsync(
            $"SELECT DISTINCT ?s ?p ?o WHERE {{ {{ {declared} }} {{ {link} }} {{ {{ {from} }} UNION {{ {to} }} }} }}",
            cancellationToken).ConfigureAwait(false);
        return (entities.Count, links.Rows.Count);
    }

    /// <summary>Lists the identifiers of every entity of a type.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The local identifier of each entity.</returns>
    public async Task<IReadOnlyList<string>> GetUidsAsync(string entityNamespace, string entityTypeName, CancellationToken cancellationToken = default)
    {
        var type = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, entityTypeName));
        var iris = await _context.SelectColumnAsync("x", $"?x {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {type} .", cancellationToken).ConfigureAwait(false);
        return [.. iris.Select(iri => RdfNames.SplitIri(iri).LocalName)];
    }

    /// <summary>Binds an existing attribute type to an existing entity type.</summary>
    /// <param name="entityNamespace">The entity namespace, also used for the attribute when its name is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneGeneralException">The entity type or the attribute type does not exist.</exception>
    public async Task BindAttributeAsync(string entityNamespace, string entityTypeName, string attributeName, CancellationToken cancellationToken = default)
    {
        await RequireBothAsync(entityNamespace, entityTypeName, entityNamespace, attributeName, cancellationToken).ConfigureAwait(false);
        var (entityNs, entityName) = DdlContext.Split(entityNamespace, entityTypeName);
        await _service.AttributeTypes.AddDomainAsync(entityNamespace, attributeName, new SemanticUri(entityNs, entityName), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes an attribute type from an entity type's domain without touching stored values.</summary>
    /// <param name="entityNamespace">The namespace, used when <paramref name="entityTypeName"/> is not an IRI.</param>
    /// <param name="entityTypeName">The local name or full IRI of the entity type.</param>
    /// <param name="attributeNamespace">The namespace of the attribute type.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneGeneralException">The entity type or the attribute type does not exist.</exception>
    public async Task UnbindAttributeAsync(string entityNamespace, string entityTypeName, string attributeNamespace, string attributeName, CancellationToken cancellationToken = default)
    {
        await RequireBothAsync(entityNamespace, entityTypeName, attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false);
        var attribute = SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName));
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, entityTypeName));
        var pattern = $"{attribute} {SparqlTerms.Iri(SchemaVocabulary.RdfsDomain)} {entity} .";
        await _context.UpdateAsync(DdlContext.DeleteAnywhere(pattern, pattern), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Renames an entity type: its entities, the domains and ranges that refer to it, and its metadata.</summary>
    /// <param name="entityNamespace">The namespace, used when a name is not an IRI.</param>
    /// <param name="oldName">The current local name or full IRI.</param>
    /// <param name="newName">The new local name or full IRI.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the updates.</returns>
    public Task RenameAsync(string entityNamespace, string oldName, string newName, CancellationToken cancellationToken = default) =>
        _context.UpdateAsync(
            DdlContext.RenameIri(DdlContext.Resolve(entityNamespace, oldName), DdlContext.Resolve(entityNamespace, newName)),
            cancellationToken);

    /// <summary>Applies the pending changes recorded on an entity type: rename, then attributes to add, remove and modify.</summary>
    /// <param name="entityType">The entity type with its edit lists filled in.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the updates.</returns>
    /// <exception cref="AriadneRecordMissingException">The entity type does not exist.</exception>
    public async Task AlterAsync(AriadneEntityType entityType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        if (!await ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Alter entity type", "entity type", entityType.EntityName);
        }

        var name = entityType.EntityName;
        if (!string.IsNullOrEmpty(entityType.EntityTypeNewName))
        {
            await RenameAsync(entityType.EntityNamespace, name, entityType.EntityTypeNewName, cancellationToken).ConfigureAwait(false);
            name = entityType.EntityTypeNewName;
        }

        var domain = new SemanticUri(entityType.EntityNamespace, name);
        foreach (var attribute in entityType.EntAttribsToAdd)
        {
            var attributeNamespace = string.IsNullOrEmpty(attribute.AttributeNamespace) ? entityType.EntityNamespace : attribute.AttributeNamespace;
            if (await _service.AttributeTypes.ExistsAsync(attributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false))
            {
                await _service.AttributeTypes.AddDomainAsync(attributeNamespace, attribute.AttributeName, domain, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var toCreate = new AriadneAttributeType
            {
                AttributeNamespace = attributeNamespace,
                AttributeName = attribute.AttributeName,
                AttributeLabel = attribute.AttributeLabel,
                DataType = attribute.DataType,
            };
            toCreate.Domains.Add(domain);
            await _service.AttributeTypes.AddAsync(toCreate, cancellationToken).ConfigureAwait(false);
        }

        foreach (var attribute in entityType.EntAttribsToRemove)
        {
            var attributeNamespace = string.IsNullOrEmpty(attribute.AttributeNamespace) ? entityType.EntityNamespace : attribute.AttributeNamespace;
            if (await _service.AttributeTypes.IsEntityTypeInDomainAsync(entityType.EntityNamespace, name, attributeNamespace, attribute.AttributeName, cancellationToken).ConfigureAwait(false))
            {
                await _service.AttributeTypes.RemoveDomainAsync(attributeNamespace, attribute.AttributeName, domain, cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var attribute in entityType.EntAttribsToModify)
        {
            var attributeNamespace = string.IsNullOrEmpty(attribute.AttributeNamespace) ? entityType.EntityNamespace : attribute.AttributeNamespace;
            var attributeName = attribute.AttributeName;
            if (!string.IsNullOrEmpty(attribute.AttributeNewName))
            {
                await _service.AttributeTypes.RenameAsync(attributeNamespace, attributeName, attribute.AttributeNewName, cancellationToken).ConfigureAwait(false);
                attributeName = attribute.AttributeNewName;
            }

            if (!string.IsNullOrEmpty(attribute.DataType))
            {
                await _service.AttributeTypes.ChangeDataTypeAsync(attributeNamespace, attributeName, attribute.DataType, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task RequireBothAsync(string entityNamespace, string entityTypeName, string attributeNamespace, string attributeName, CancellationToken cancellationToken)
    {
        if (!await ExistsAsync(entityNamespace, entityTypeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException($"Entity type {entityTypeName} does not exist");
        }

        if (!await _service.AttributeTypes.ExistsAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException($"Attribute {attributeName} does not exist");
        }
    }
}
