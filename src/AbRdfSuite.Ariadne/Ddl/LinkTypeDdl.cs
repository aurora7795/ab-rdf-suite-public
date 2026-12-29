using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>Creates, changes and deletes link types. Port of the legacy <c>DDLLinkType</c>.</summary>
/// <remarks>
/// A link type whose <see cref="AriadneLinkType.IsUniDirectional"/> flag is set is stored as an <c>owl:SymmetricProperty</c>:
/// the legacy name is misleading, as the flag marks the "non-directional" link types that hold in both directions.
/// </remarks>
public sealed class LinkTypeDdl
{
    private readonly DdlContext _context;
    private readonly DdlService _service;

    internal LinkTypeDdl(DdlContext context, DdlService service)
    {
        _context = context;
        _service = service;
    }

    /// <summary>Tests whether a link type exists.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the link type exists.</returns>
    public Task<bool> ExistsAsync(string linkNamespace, string linkName, CancellationToken cancellationToken = default) =>
        _context.AskAsync(DdlContext.Resolve(linkNamespace, linkName), SchemaVocabulary.RdfType, SchemaVocabulary.OwlObjectProperty, cancellationToken);

    /// <summary>Creates a link type with its domains and ranges. Every domain and range must be an existing entity type.</summary>
    /// <param name="linkType">The link type to create.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneGeneralException">The link type already exists, or a domain or range does not exist.</exception>
    public async Task AddAsync(AriadneLinkType linkType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(linkType);
        ArgumentException.ThrowIfNullOrWhiteSpace(linkType.LinkTypeNamespace);
        ArgumentException.ThrowIfNullOrWhiteSpace(linkType.LinkTypeName);
        if (await ExistsAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneGeneralException($"Link type {linkType.LinkTypeName} already exists");
        }

        var subject = SparqlTerms.Iri(DdlContext.Resolve(linkType.LinkTypeNamespace, linkType.LinkTypeName));
        var rdfType = SparqlTerms.Iri(SchemaVocabulary.RdfType);
        var triples = new List<Triple>
        {
            new(subject, rdfType, SparqlTerms.Iri(SchemaVocabulary.OwlObjectProperty)),
            new(subject, SparqlTerms.Iri(SchemaVocabulary.RdfsLabel), SparqlTerms.Literal(string.IsNullOrEmpty(linkType.LinkLabel) ? linkType.LinkTypeName : linkType.LinkLabel)),
        };
        if (linkType.IsUniDirectional)
        {
            triples.Add(new(subject, rdfType, SparqlTerms.Iri(SchemaVocabulary.OwlSymmetricProperty)));
        }

        await AddEntityTypeReferencesAsync(triples, subject, SchemaVocabulary.RdfsDomain, "domain", linkType.Domains, cancellationToken).ConfigureAwait(false);
        await AddEntityTypeReferencesAsync(triples, subject, SchemaVocabulary.RdfsRange, "range", linkType.Ranges, cancellationToken).ConfigureAwait(false);
        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(linkType.LinkTypeNamespace), triples), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a link type together with every link of that type.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneRecordMissingException">The link type does not exist.</exception>
    public async Task DeleteAsync(string linkNamespace, string linkName, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(linkNamespace, linkName, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Delete link type", "link type", linkName);
        }

        var iri = SparqlTerms.Iri(DdlContext.Resolve(linkNamespace, linkName));
        await _context.UpdateAsync(
            [
                .. DdlContext.DeleteAnywhere($"?x {iri} ?value .", $"?x {iri} ?value ."),
                .. DdlContext.DeleteAnywhere($"{iri} ?y ?value .", $"{iri} ?y ?value ."),
            ],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Counts the links of a type, which <see cref="DeleteAsync"/> removes with it.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The number of distinct links of the type.</returns>
    public async Task<int> CountLinksAsync(string linkNamespace, string linkName, CancellationToken cancellationToken = default)
    {
        var iri = SparqlTerms.Iri(DdlContext.Resolve(linkNamespace, linkName));
        var links = await _context.Connector.QueryAsync(
            $"SELECT DISTINCT ?s ?o WHERE {{ {DdlContext.Anywhere($"?s {iri} ?o .")} }}",
            cancellationToken).ConfigureAwait(false);
        return links.Rows.Count;
    }

    /// <summary>Tests whether a link type is stored as symmetric (see the type remarks).</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the link type is an <c>owl:SymmetricProperty</c>.</returns>
    public Task<bool> IsUniDirectionalAsync(string linkNamespace, string linkName, CancellationToken cancellationToken = default) =>
        _context.AskAsync(DdlContext.Resolve(linkNamespace, linkName), SchemaVocabulary.RdfType, SchemaVocabulary.OwlSymmetricProperty, cancellationToken);

    /// <summary>Sets or clears the symmetric flag of a link type.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="uniDirectional">The new value of <see cref="AriadneLinkType.IsUniDirectional"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the store changed, <see langword="false"/> when the link type already had that value.</returns>
    public async Task<bool> SetUniDirectionalAsync(string linkNamespace, string linkName, bool uniDirectional, CancellationToken cancellationToken = default)
    {
        var current = await IsUniDirectionalAsync(linkNamespace, linkName, cancellationToken).ConfigureAwait(false);
        if (current == uniDirectional)
        {
            return false;
        }

        var iri = DdlContext.Resolve(linkNamespace, linkName);
        var triple = new Triple(SparqlTerms.Iri(iri), SparqlTerms.Iri(SchemaVocabulary.RdfType), SparqlTerms.Iri(SchemaVocabulary.OwlSymmetricProperty));
        if (uniDirectional)
        {
            await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(DdlContext.Split(linkNamespace, linkName).Namespace), [triple]), cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _context.UpdateAsync(DdlContext.DeleteAnywhere(triple.ToString(), triple.ToString()), cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Renames a link type, moving its metadata and every link of that type to the new name.</summary>
    /// <param name="linkNamespace">The namespace, used when a name is not an IRI.</param>
    /// <param name="oldName">The current local name or full IRI.</param>
    /// <param name="newName">The new local name or full IRI.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the updates.</returns>
    public Task RenameAsync(string linkNamespace, string oldName, string newName, CancellationToken cancellationToken = default) =>
        _context.UpdateAsync(
            DdlContext.RenameIri(DdlContext.Resolve(linkNamespace, oldName), DdlContext.Resolve(linkNamespace, newName)),
            cancellationToken);

    /// <summary>Adds an entity type to the domain of a link type. Does nothing if it is already bound.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="domain">The entity type to add.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the domain was added, <see langword="false"/> when it was already bound.</returns>
    public Task<bool> AddDomainAsync(string linkNamespace, string linkName, SemanticUri domain, CancellationToken cancellationToken = default) =>
        AddReferenceAsync(linkNamespace, linkName, SchemaVocabulary.RdfsDomain, domain, cancellationToken);

    /// <summary>Adds an entity type to the range of a link type. Does nothing if it is already bound.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="range">The entity type to add.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the range was added, <see langword="false"/> when it was already bound.</returns>
    public Task<bool> AddRangeAsync(string linkNamespace, string linkName, SemanticUri range, CancellationToken cancellationToken = default) =>
        AddReferenceAsync(linkNamespace, linkName, SchemaVocabulary.RdfsRange, range, cancellationToken);

    /// <summary>Removes an entity type from the domain of a link type.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="domain">The entity type to remove.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task RemoveDomainAsync(string linkNamespace, string linkName, SemanticUri domain, CancellationToken cancellationToken = default) =>
        RemoveReferenceAsync(linkNamespace, linkName, SchemaVocabulary.RdfsDomain, domain, cancellationToken);

    /// <summary>Removes an entity type from the range of a link type.</summary>
    /// <param name="linkNamespace">The namespace, used when <paramref name="linkName"/> is not an IRI.</param>
    /// <param name="linkName">The local name or full IRI of the link type.</param>
    /// <param name="range">The entity type to remove.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task RemoveRangeAsync(string linkNamespace, string linkName, SemanticUri range, CancellationToken cancellationToken = default) =>
        RemoveReferenceAsync(linkNamespace, linkName, SchemaVocabulary.RdfsRange, range, cancellationToken);

    /// <summary>
    /// Applies the pending changes recorded on a link type: rename (from <see cref="AriadneLinkType.LinkTypeOriginalName"/>),
    /// directionality, then domains and ranges to add and remove.
    /// </summary>
    /// <param name="linkType">The link type with its edit lists filled in.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the updates.</returns>
    /// <exception cref="AriadneRecordMissingException">The link type does not exist.</exception>
    public async Task AlterAsync(AriadneLinkType linkType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(linkType);
        var original = string.IsNullOrEmpty(linkType.LinkTypeOriginalName) ? linkType.LinkTypeName : linkType.LinkTypeOriginalName;
        if (!await ExistsAsync(linkType.LinkTypeNamespace, original, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("Alter link type", "link type", original);
        }

        if (original != linkType.LinkTypeName)
        {
            await RenameAsync(linkType.LinkTypeNamespace, original, linkType.LinkTypeName, cancellationToken).ConfigureAwait(false);
        }

        if (linkType.ChangeDirectionality)
        {
            await SetUniDirectionalAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, linkType.IsUniDirectional, cancellationToken).ConfigureAwait(false);
        }

        foreach (var domain in linkType.DomainsToAdd)
        {
            await AddDomainAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, domain, cancellationToken).ConfigureAwait(false);
        }

        foreach (var domain in linkType.DomainsToRemove)
        {
            await RemoveDomainAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, domain, cancellationToken).ConfigureAwait(false);
        }

        foreach (var range in linkType.RangesToAdd)
        {
            await AddRangeAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, range, cancellationToken).ConfigureAwait(false);
        }

        foreach (var range in linkType.RangesToRemove)
        {
            await RemoveRangeAsync(linkType.LinkTypeNamespace, linkType.LinkTypeName, range, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Deletes every triple that has an entity as its subject or object, that is every link from and to it, plus its other statements.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    public Task DeleteEntityLinksAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        return _context.UpdateAsync(
            [
                .. DdlContext.DeleteAnywhere($"{entity} ?y ?value .", $"{entity} ?y ?value ."),
                .. DdlContext.DeleteAnywhere($"?x ?y {entity} .", $"?x ?y {entity} ."),
            ],
            cancellationToken);
    }

    private async Task AddEntityTypeReferencesAsync(List<Triple> triples, string subject, string predicate, string role, IEnumerable<SemanticUri> entityTypes, CancellationToken cancellationToken)
    {
        foreach (var entityType in entityTypes)
        {
            if (!await _service.EntityTypes.ExistsAsync(entityType.UriNamespace, entityType.UriIdentifier, cancellationToken).ConfigureAwait(false))
            {
                throw new AriadneGeneralException(
                    $"Insert link type error: Can't add {role} - Entity type {entityType.FullUri} doesn't exist");
            }

            triples.Add(new(subject, SparqlTerms.Iri(predicate), SparqlTerms.Iri(entityType.FullUri)));
        }
    }

    private async Task<bool> AddReferenceAsync(string linkNamespace, string linkName, string predicate, SemanticUri entityType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        var link = DdlContext.Resolve(linkNamespace, linkName);
        if (await _context.AskAsync(link, predicate, entityType.FullUri, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var triple = new Triple(SparqlTerms.Iri(link), SparqlTerms.Iri(predicate), SparqlTerms.Iri(entityType.FullUri));
        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(DdlContext.Split(linkNamespace, linkName).Namespace), [triple]), cancellationToken).ConfigureAwait(false);
        return true;
    }

    private Task RemoveReferenceAsync(string linkNamespace, string linkName, string predicate, SemanticUri entityType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        var pattern = new Triple(SparqlTerms.Iri(DdlContext.Resolve(linkNamespace, linkName)), SparqlTerms.Iri(predicate), SparqlTerms.Iri(entityType.FullUri)).ToString();
        return _context.UpdateAsync(DdlContext.DeleteAnywhere(pattern, pattern), cancellationToken);
    }
}
