using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Dml;

/// <summary>Adds, changes and removes attribute values on entities. Port of the legacy <c>DMLAttribute</c>.</summary>
public sealed class AttributeDml
{
    private readonly DdlContext _context;
    private readonly DdlService _schema;

    internal AttributeDml(DdlContext context, DdlService schema)
    {
        _context = context;
        _schema = schema;
    }

    /// <summary>Tests whether an entity has a value for an attribute type.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="attributeNamespace">The namespace of the attribute type, used when <paramref name="attributeName"/> is not an IRI.</param>
    /// <param name="attributeName">The local name or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the entity has at least one value.</returns>
    public Task<bool> HasAsync(string entityNamespace, string uid, string attributeNamespace, string attributeName, CancellationToken cancellationToken = default) =>
        _context.AskPatternAsync(
            $"{SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid))} {SparqlTerms.Iri(DdlContext.Resolve(attributeNamespace, attributeName))} ?to .",
            cancellationToken);

    /// <summary>Reads an attribute value from an entity.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="attributeName">The local name (in the entity namespace) or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The attribute with its value and data type.</returns>
    /// <exception cref="AriadneRecordMissingException">The entity has no value for the attribute type.</exception>
    public async Task<AriadneEntityAttribute> GetAsync(string entityNamespace, string uid, string attributeName, CancellationToken cancellationToken = default)
    {
        var (attributeNamespace, localName) = DdlContext.Split(entityNamespace, attributeName);
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        var values = await _context.SelectColumnAsync("to", $"{entity} {SparqlTerms.Iri(attributeNamespace + localName)} ?to .", cancellationToken).ConfigureAwait(false);
        if (values.Count == 0)
        {
            throw new AriadneRecordMissingException("Get attribute", "attribute", attributeNamespace + localName);
        }

        return new AriadneEntityAttribute(attributeNamespace, localName, values[0])
        {
            DataType = await _schema.AttributeTypes.GetDataTypeAsync(attributeNamespace, localName, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// Sets an attribute value on an entity, replacing any existing value. The attribute type must exist and the entity's type must be in its domain.
    /// The value is stored with the data type of the attribute type.
    /// </summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="attribute">The attribute type and value. Its namespace defaults to the entity namespace.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneRecordMissingException">The entity or the attribute type does not exist.</exception>
    /// <exception cref="AriadneDomainRangeException">The entity's type is not in the domain of the attribute type.</exception>
    public async Task SetAsync(string entityNamespace, string uid, AriadneEntityAttribute attribute, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        var attributeNamespace = string.IsNullOrEmpty(attribute.AttributeNamespace) ? entityNamespace : attribute.AttributeNamespace;
        var (attNamespace, attName) = DdlContext.Split(attributeNamespace, attribute.AttributeName);
        var entity = DdlContext.Resolve(entityNamespace, uid);

        var triple = await BuildTripleAsync(entity, attNamespace, attName, attribute.Value ?? string.Empty, cancellationToken).ConfigureAwait(false);
        var predicate = SparqlTerms.Iri(attNamespace + attName);
        var subject = SparqlTerms.Iri(entity);
        await _context.UpdateAsync(
            [
                .. DdlContext.DeleteAnywhere($"{subject} {predicate} ?old .", $"{subject} {predicate} ?old ."),
                SparqlUpdateBuilder.InsertData(_context.GraphFor(entityNamespace), [triple]),
            ],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gives an entity its label. Fails if it already has one; use <see cref="SetLabelAsync"/> to replace it.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="label">The label text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneGeneralException">The entity already has a label.</exception>
    public async Task AddLabelAsync(string entityNamespace, string uid, string label, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(label);
        var subject = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        if (await _context.AskPatternAsync($"{subject} {SparqlTerms.Iri(SchemaVocabulary.RdfsLabel)} ?l .", cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException("Entity already has label");
        }

        await SetLabelAsync(entityNamespace, uid, label, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the label of an entity, replacing any existing label.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="label">The label text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task SetLabelAsync(string entityNamespace, string uid, string label, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(label);
        var subject = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        var predicate = SparqlTerms.Iri(SchemaVocabulary.RdfsLabel);
        return _context.UpdateAsync(
            [
                .. DdlContext.DeleteAnywhere($"{subject} {predicate} ?old .", $"{subject} {predicate} ?old ."),
                SparqlUpdateBuilder.InsertData(_context.GraphFor(entityNamespace), [new Triple(subject, predicate, SparqlTerms.Literal(label))]),
            ],
            cancellationToken);
    }

    /// <summary>Removes the value of an attribute type from an entity.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="attributeName">The local name (in the entity namespace) or full IRI of the attribute type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task DeleteAsync(string entityNamespace, string uid, string attributeName, CancellationToken cancellationToken = default)
    {
        var subject = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        var predicate = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, attributeName));
        return _context.UpdateAsync(DdlContext.DeleteAnywhere($"{subject} {predicate} ?value .", $"{subject} {predicate} ?value ."), cancellationToken);
    }

    /// <summary>Builds the triple that stores an attribute value, after checking the schema.</summary>
    internal async Task<Triple> BuildTripleAsync(string entityIri, string attributeNamespace, string attributeName, string value, CancellationToken cancellationToken)
    {
        if (!await _context.AskPatternAsync($"{SparqlTerms.Iri(entityIri)} ?p ?o .", cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Set attribute", "entity", entityIri);
        }

        if (!await _schema.AttributeTypes.ExistsAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Set attribute", "attribute type", attributeNamespace + attributeName);
        }

        var attributeIri = attributeNamespace + attributeName;
        var entityTypes = await _context.SelectColumnAsync("t", $"{SparqlTerms.Iri(entityIri)} {SparqlTerms.Iri(SchemaVocabulary.RdfType)} ?t .", cancellationToken).ConfigureAwait(false);
        var domains = await _context.SelectColumnAsync("d", $"{SparqlTerms.Iri(attributeIri)} {SparqlTerms.Iri(SchemaVocabulary.RdfsDomain)} ?d .", cancellationToken).ConfigureAwait(false);
        if (!entityTypes.Intersect(domains, StringComparer.Ordinal).Any())
        {
            throw new AriadneDomainRangeException(attributeIri, string.Join(", ", entityTypes), string.Empty);
        }

        var dataType = await _schema.AttributeTypes.GetDataTypeAsync(attributeNamespace, attributeName, cancellationToken).ConfigureAwait(false);
        var term = dataType is null ? SparqlTerms.Literal(value) : SparqlTerms.TypedLiteral(value, SchemaVocabulary.XsdNamespace + dataType);
        return new Triple(SparqlTerms.Iri(entityIri), SparqlTerms.Iri(attributeIri), term);
    }
}
