using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Dml;

/// <summary>Creates, reads and deletes links between entities. Port of the legacy <c>DMLLink</c>.</summary>
public sealed class LinkDml
{
    private readonly DdlContext _context;
    private readonly DdlService _schema;

    internal LinkDml(DdlContext context, DdlService schema)
    {
        _context = context;
        _schema = schema;
    }

    /// <summary>Tests whether a link exists in the stated direction.</summary>
    /// <param name="link">The link to look for. Empty entity namespaces default to the link type namespace.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see langword="true"/> when the link is stored.</returns>
    public Task<bool> ExistsAsync(AriadneLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        var (from, type, to) = Resolve(link);
        return _context.AskAsync(from, type, to, cancellationToken);
    }

    /// <summary>Creates a link between two entities.</summary>
    /// <remarks>
    /// Unlike the legacy engine this also checks the domain and range of the link type, and treats a link of a symmetric link type
    /// as a duplicate when it exists in either direction.
    /// </remarks>
    /// <param name="link">The link to create. Empty entity namespaces default to the link type namespace.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneRecordMissingException">An entity or the link type does not exist.</exception>
    /// <exception cref="AriadneDomainRangeException">The entity types are outside the domain and range of the link type.</exception>
    /// <exception cref="AriadneDuplicateLinkException">The link already exists.</exception>
    public async Task AddAsync(AriadneLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        var (from, type, to) = Resolve(link);
        await RequireExistsAsync("addLink", "link.FromUID", link.FromUid, from, cancellationToken).ConfigureAwait(false);
        await RequireExistsAsync("addLink", "link.ToUID", link.ToUid, to, cancellationToken).ConfigureAwait(false);
        if (!await _schema.LinkTypes.ExistsAsync(link.NamespaceParam, link.LinkDescription, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("addLink", "link.LinkDescription", link.LinkDescription);
        }

        var symmetric = await _schema.LinkTypes.IsUniDirectionalAsync(link.NamespaceParam, link.LinkDescription, cancellationToken).ConfigureAwait(false);
        await CheckDomainAndRangeAsync(from, type, to, symmetric, cancellationToken).ConfigureAwait(false);

        if (await _context.AskAsync(from, type, to, cancellationToken).ConfigureAwait(false)
            || (symmetric && await _context.AskAsync(to, type, from, cancellationToken).ConfigureAwait(false)))
        {
            throw new AriadneDuplicateLinkException(link);
        }

        var triple = new Triple(SparqlTerms.Iri(from), SparqlTerms.Iri(type), SparqlTerms.Iri(to));
        await _context.UpdateAsync(SparqlUpdateBuilder.InsertData(_context.GraphFor(link.NamespaceParam), [triple]), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a link. Does nothing if the link does not exist, but both entities and the link type must.</summary>
    /// <param name="link">The link to delete. Empty entity namespaces default to the link type namespace.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the update.</returns>
    /// <exception cref="AriadneRecordMissingException">An entity or the link type does not exist.</exception>
    public async Task DeleteAsync(AriadneLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        var (from, type, to) = Resolve(link);
        await RequireExistsAsync("deleteLink", "link.FromUID", link.FromUid, from, cancellationToken).ConfigureAwait(false);
        await RequireExistsAsync("deleteLink", "link.ToUID", link.ToUid, to, cancellationToken).ConfigureAwait(false);
        if (!await _schema.LinkTypes.ExistsAsync(link.NamespaceParam, link.LinkDescription, cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException("deleteLink", "link.LinkDescription", link.LinkDescription);
        }

        var pattern = new Triple(SparqlTerms.Iri(from), SparqlTerms.Iri(type), SparqlTerms.Iri(to)).ToString();
        await _context.UpdateAsync(DdlContext.DeleteAnywhere(pattern, pattern), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists the links that start at an entity.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The links, one per link type and target.</returns>
    public async Task<IReadOnlyList<AriadneLink>> GetFromLinksAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        var rows = await SelectPairsAsync($"?type {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {SparqlTerms.Iri(SchemaVocabulary.OwlObjectProperty)} . {entity} ?type ?other .", cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row =>
        {
            var (otherNs, otherUid) = RdfNames.SplitIri(row.Other);
            var (typeNs, typeName) = RdfNames.SplitIri(row.Type);
            return new AriadneLink(entityNamespace, uid, otherNs, otherUid, typeNs, typeName);
        })];
    }

    /// <summary>Lists the links that end at an entity.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The links, one per link type and source.</returns>
    public async Task<IReadOnlyList<AriadneLink>> GetToLinksAsync(string entityNamespace, string uid, CancellationToken cancellationToken = default)
    {
        var entity = SparqlTerms.Iri(DdlContext.Resolve(entityNamespace, uid));
        var rows = await SelectPairsAsync($"?type {SparqlTerms.Iri(SchemaVocabulary.RdfType)} {SparqlTerms.Iri(SchemaVocabulary.OwlObjectProperty)} . ?other ?type {entity} .", cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row =>
        {
            var (otherNs, otherUid) = RdfNames.SplitIri(row.Other);
            var (typeNs, typeName) = RdfNames.SplitIri(row.Type);
            return new AriadneLink(otherNs, otherUid, entityNamespace, uid, typeNs, typeName);
        })];
    }

    private static (string From, string Type, string To) Resolve(AriadneLink link)
    {
        var fromNamespace = string.IsNullOrEmpty(link.FromNamespace) ? link.NamespaceParam : link.FromNamespace;
        var toNamespace = string.IsNullOrEmpty(link.ToNamespace) ? link.NamespaceParam : link.ToNamespace;
        return (
            DdlContext.Resolve(fromNamespace, link.FromUid),
            DdlContext.Resolve(link.NamespaceParam, link.LinkDescription),
            DdlContext.Resolve(toNamespace, link.ToUid));
    }

    private async Task RequireExistsAsync(string operation, string itemType, string item, string entityIri, CancellationToken cancellationToken)
    {
        if (!await _context.AskPatternAsync($"{SparqlTerms.Iri(entityIri)} ?p ?o .", cancellationToken).ConfigureAwait(false))
        {
            throw new AriadneRecordMissingException(operation, itemType, item);
        }
    }

    private async Task CheckDomainAndRangeAsync(string from, string type, string to, bool symmetric, CancellationToken cancellationToken)
    {
        var domains = await _context.SelectColumnAsync("d", $"{SparqlTerms.Iri(type)} {SparqlTerms.Iri(SchemaVocabulary.RdfsDomain)} ?d .", cancellationToken).ConfigureAwait(false);
        var ranges = await _context.SelectColumnAsync("r", $"{SparqlTerms.Iri(type)} {SparqlTerms.Iri(SchemaVocabulary.RdfsRange)} ?r .", cancellationToken).ConfigureAwait(false);
        var fromTypes = await TypesOfAsync(from, cancellationToken).ConfigureAwait(false);
        var toTypes = await TypesOfAsync(to, cancellationToken).ConfigureAwait(false);

        var forward = Allowed(fromTypes, domains) && Allowed(toTypes, ranges);
        var reverse = symmetric && Allowed(toTypes, domains) && Allowed(fromTypes, ranges);
        if (!forward && !reverse)
        {
            throw new AriadneDomainRangeException(type, string.Join(", ", fromTypes), string.Join(", ", toTypes));
        }

        // A link type with no domain (or range) accepts any entity type there.
        static bool Allowed(IReadOnlyList<string> entityTypes, IReadOnlyList<string> allowed) =>
            allowed.Count == 0 || entityTypes.Intersect(allowed, StringComparer.Ordinal).Any();
    }

    private Task<IReadOnlyList<string>> TypesOfAsync(string entityIri, CancellationToken cancellationToken) =>
        _context.SelectColumnAsync("t", $"{SparqlTerms.Iri(entityIri)} {SparqlTerms.Iri(SchemaVocabulary.RdfType)} ?t .", cancellationToken);

    private async Task<IReadOnlyList<(string Type, string Other)>> SelectPairsAsync(string pattern, CancellationToken cancellationToken)
    {
        var query = $"SELECT DISTINCT ?type ?other WHERE {{ {DdlContext.Anywhere(pattern)} }}";
        var result = await _context.Connector.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        return [.. result.Rows
            .Where(row => row["type"] is not null && row["other"] is not null && RdfNames.IsAbsoluteIri(row["other"]))
            .Select(row => (row["type"]!, row["other"]!))];
    }
}
