using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Dml;

/// <summary>Creates, reads and deletes entities. Port of the legacy <c>DMLEntity</c>.</summary>
/// <remarks>Updating and deleting entities by search conditions arrives with the tabular search port (#77).</remarks>
public sealed class EntityDml
{
    private readonly DdlContext _context;
    private readonly DdlService _schema;
    private readonly AttributeDml _attributes;
    private readonly LinkDml _links;
    private readonly Func<string> _newUid;

    internal EntityDml(DdlContext context, DdlService schema, AttributeDml attributes, LinkDml links, Func<string> newUid)
    {
        _context = context;
        _schema = schema;
        _attributes = attributes;
        _links = links;
        _newUid = newUid;
    }

    /// <summary>Tests whether any statement about an entity exists.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the store holds a statement with the entity as subject.</returns>
    public Task<bool> ExistsAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default) =>
        _context.AskPatternAsync($"{SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid))} ?pred ?obj .", cancellationToken);

    /// <summary>Creates an entity with a new identifier.</summary>
    /// <remarks>
    /// Attribute names may be short names; each is resolved against the attribute types in the entity type's domain.
    /// An empty value of a non-string attribute is left out, because it is not a valid value of that type.
    /// Values are stored with the data type of the attribute type, whatever <see cref="AriadneEntityAttribute.DataType"/> says.
    /// All statements are sent as one update, so a failed check leaves nothing behind.
    /// </remarks>
    /// <param name="entity">The entity to create. <see cref="AriadneEntity.NamespaceParam"/> and <see cref="AriadneEntity.EntityTypeName"/> must be set; <see cref="AriadneEntity.Uid"/> is replaced by the new identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The identifier of the new entity.</returns>
    /// <exception cref="AriadneRecordMissingException">The entity type or an attribute type does not exist.</exception>
    /// <exception cref="AriadneDomainRangeException">An attribute type does not apply to the entity type.</exception>
    public async Task<string> AddAsync(AriadneEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(entity.NamespaceParam);
        ArgumentException.ThrowIfNullOrWhiteSpace(entity.EntityTypeName);
        if (!await _schema.EntityTypes.ExistsAsync(entity.NamespaceParam, entity.EntityTypeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("addEntity", "entity type", entity.EntityTypeName);
        }

        var uid = _newUid();
        var entityIri = entity.NamespaceParam + uid;
        var subject = SparqlTerms.Iri(entityIri);
        var typeIri = DdlContext.Resolve(entity.NamespaceParam, entity.EntityTypeName);
        var triples = new List<Triple> { new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfType), SparqlTerms.Iri(typeIri)) };
        if (!string.IsNullOrEmpty(entity.EntityLabel))
        {
            triples.Add(new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsLabel), SparqlTerms.Literal(entity.EntityLabel)));
        }

        // The entity does not exist yet, so the attribute checks look at the type instead of the entity.
        foreach (var attribute in entity.Attributes)
        {
            var attributeNamespace = await ResolveAttributeNamespaceAsync(entity, attribute, cancellationToken).ConfigureAwait(false);
            var (attNs, attName) = DdlContext.Split(attributeNamespace, attribute.AttributeName);
            var domains = await _context.SelectColumnAsync("d", $"{SparqlTerms.Iri(attNs + attName)} {SparqlTerms.Iri(SchemaVocabulary.RdfsDomain)} ?d .", cancellationToken).ConfigureAwait(false);
            if (!domains.Contains(typeIri, StringComparer.Ordinal))
            {
                throw new AriadneDomainRangeException(attNs + attName, typeIri, string.Empty);
            }

            var dataType = await _schema.AttributeTypes.GetDataTypeAsync(attNs, attName, cancellationToken).ConfigureAwait(false);
            var value = attribute.Value ?? string.Empty;
            if (value.Length == 0 && dataType is not (null or "string"))
            {
                // An empty value is "no value" (an unbound search cell copied with %alias.column); it is not a valid number, date or boolean.
                continue;
            }

            triples.Add(new(
                subject,
                SparqlTerms.Iri(attNs + attName),
                dataType is null ? SparqlTerms.Literal(value) : SparqlTerms.TypedLiteral(value, SchemaVocabulary.XsdNamespace + dataType)));
        }

        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(entity.NamespaceParam), triples), cancellationToken).ConfigureAwait(false);
        entity.Uid = uid;
        return uid;
    }

    /// <summary>Deletes an entity and every link to or from it.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the entity existed, <see langword="false"/> when there was nothing to delete.</returns>
    public async Task<bool> DeleteAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var existed = await ExistsAsync(entityNamespace, uid, cancellationToken).ConfigureAwait(false);
        await _schema.LinkTypes.DeleteEntityLinksAsync(entityNamespace, uid, cancellationToken).ConfigureAwait(false);
        return existed;
    }

    /// <summary>Gets the local name of an entity's type.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The entity type name, or <see langword="null"/> when the entity has no type.</returns>
    public async Task<string?> GetTypeNameAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var types = await _context.SelectColumnAsync("t", $"{SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid))} {SparqlTerms.Iri(SchemaVocabulary.RdfType)} ?t .", cancellationToken).ConfigureAwait(false);
        return types.Count == 0 ? null : RdfNames.SplitIri(types[0]).LocalName;
    }

    /// <summary>Reads an entity: its type, label and attribute values.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The entity.</returns>
    /// <exception cref="AriadneRecordMissingException">The entity does not exist.</exception>
    public async Task<AriadneEntity> GetByIdAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var subject = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        var query = $"SELECT DISTINCT ?name ?value WHERE {{ {DdlContext.Anywhere($"{subject} ?name ?value .")} }}";
        var result = await _context.Connector.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        if (result.Rows.Count == 0)
        {
            throw new AriadneRecordMissingException("Get entity", "entity", uid);
        }

        var entity = new AriadneEntity { NamespaceParam = entityNamespace, Uid = uid };
        foreach (var row in result.Rows)
        {
            var name = row["name"];
            var value = row["value"];
            if (name is null || value is null)
            {
                continue;
            }

            if (name == SchemaVocabulary.RdfsLabel)
            {
                entity.EntityLabel = value;
            }
            else if (name == SchemaVocabulary.RdfType)
            {
                entity.EntityTypeName = RdfNames.IsAbsoluteIri(value) ? RdfNames.SplitIri(value).LocalName : value;
            }
            else if (await _schema.AttributeTypes.ExistsAsync(entityNamespace, name, cancellationToken).ConfigureAwait(false))
            {
                var (attNs, attName) = RdfNames.SplitIri(name);
                entity.Attributes.Add(new AriadneEntityAttribute(attNs, attName, value)
                {
                    DataType = await _schema.AttributeTypes.GetDataTypeAsync(attNs, attName, cancellationToken).ConfigureAwait(false),
                });
            }
        }

        return entity;
    }

    /// <summary>Gets the links that start at an entity.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The links.</returns>
    public Task<IReadOnlyList<AriadneLink>> GetLinksFromAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default) =>
        _links.GetFromLinksAsync(entityNamespace, uid, cancellationToken);

    /// <summary>Sets an attribute value on an existing entity.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="attribute">The attribute to set.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task SetAttributeAsync(string entityNamespace, string uid, AriadneEntityAttribute attribute, CancellationToken cancellationToken = default) =>
        _attributes.SetAsync(entityNamespace, uid, attribute, cancellationToken);

    private async Task<string> ResolveAttributeNamespaceAsync(AriadneEntity entity, AriadneEntityAttribute attribute, CancellationToken cancellationToken)
    {
        if (RdfNames.IsAbsoluteIri(attribute.AttributeName) || !string.IsNullOrEmpty(attribute.AttributeNamespace))
        {
            return string.IsNullOrEmpty(attribute.AttributeNamespace) ? entity.NamespaceParam : attribute.AttributeNamespace;
        }

        if (!await _schema.EntityTypes.ExistsAsync(entity.NamespaceParam, entity.EntityTypeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("addEntity", "entity type", entity.EntityTypeName);
        }

        try
        {
            return await _schema.AttributeTypes.GetNamespaceInEntityTypeAsync(entity.NamespaceParam, entity.EntityTypeName, attribute.AttributeName, cancellationToken).ConfigureAwait(false);
        }
        catch (AriadneGeneralException)
        {
            throw new AriadneRecordMissingException("addEntity", "attribute type", attribute.AttributeName);
        }
    }
}
