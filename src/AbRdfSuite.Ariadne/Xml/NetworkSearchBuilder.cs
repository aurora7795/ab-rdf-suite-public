using System.Globalization;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>An entity type in the FROM list of a network search, with its type reference already split.</summary>
/// <param name="Namespace">The namespace, empty when the name was not an IRI and there is no default.</param>
/// <param name="Name">The local name.</param>
/// <param name="Alias">The alias, or an empty string.</param>
internal sealed record NetworkEntitySpec(string Namespace, string Name, string Alias);

/// <summary>A filter of a network search.</summary>
/// <param name="Alias">The entity alias, or an empty string.</param>
/// <param name="Condition">The condition.</param>
internal sealed record NetworkFilterSpec(string Alias, Model.AriadneSearchAttribute Condition);

/// <summary>A fixed link: <paramref name="Directionality"/> is <c>Directional</c> or <c>Non_Directional</c>, in any case.</summary>
internal sealed record NetworkFixedLinkSpec(string From, string To, string Name, string Directionality);

/// <summary>An elastic link.</summary>
internal sealed record NetworkElasticLinkSpec(string From, string To, string MaxHops);

/// <summary>What a network search says, read from either front end (XML or the EQL tree) before it meets the schema.</summary>
internal sealed class NetworkSearchSpec
{
    public List<NetworkEntitySpec> EntityTypes { get; } = [];

    public List<NetworkFilterSpec> Filters { get; } = [];

    public List<NetworkFixedLinkSpec> FixedLinks { get; } = [];

    public List<NetworkElasticLinkSpec> ElasticLinks { get; } = [];
}

/// <summary>Turns a <see cref="NetworkSearchSpec"/> into a <see cref="NetworkSearchQuery"/>; shared by the XML and the direct EQL paths.</summary>
internal static class NetworkSearchBuilder
{
    private const string Label = "http://www.w3.org/2000/01/rdf-schema#label";

    public static async Task BuildAsync(NetworkSearchSpec spec, NetworkSearchQuery query, DdlService schema, CancellationToken cancellationToken)
    {
        var entityTypes = new List<(NetworkSearchEntity Entity, string Iri)>();
        var unnamed = 0;
        foreach (var from in spec.EntityTypes)
        {
            var ns = from.Namespace.Length == 0 ? query.Namespace : from.Namespace;
            var iri = ns + from.Name;
            var alias = from.Alias.Length == 0 ? iri + (unnamed++).ToString(CultureInfo.InvariantCulture) : from.Alias;
            var entity = new NetworkSearchEntity { Alias = alias, EntityType = iri };
            query.Entities.Add(entity);
            entityTypes.Add((entity, iri));
        }

        if (query.Namespace.Length == 0 && entityTypes.Count > 0)
        {
            query.Namespace = RdfNames.SplitIri(entityTypes[0].Iri).Namespace;
        }

        foreach (var filter in spec.Filters)
        {
            var condition = filter.Condition;
            var target = await FindEntityAsync(filter.Alias, condition.AttributeName, entityTypes, query.Namespace, schema, cancellationToken).ConfigureAwait(false);
            target.Conditions.Add(new NetworkSearchCondition(condition.AttributeName, condition.AttributeOperator, condition.AttributeValue ?? string.Empty));
        }

        foreach (var link in spec.FixedLinks)
        {
            query.Links.Add(new NetworkSearchLink
            {
                FromAlias = link.From,
                ToAlias = link.To,
                Description = NetworkSearchXml.EmptyToWildcard(link.Name),
                NonDirectional = link.Directionality.Replace("_", string.Empty, StringComparison.Ordinal).ToUpperInvariant() switch
                {
                    "DIRECTIONAL" => false,
                    "NONDIRECTIONAL" => true,
                    _ => throw new AriadneGeneralException("illegal Directionality type"),
                },
            });
        }

        foreach (var link in spec.ElasticLinks)
        {
            query.Links.Add(NetworkSearchXml.ElasticLink(link.From, link.To, link.MaxHops));
        }
    }

    private static async Task<NetworkSearchEntity> FindEntityAsync(
        string alias,
        string attributeName,
        List<(NetworkSearchEntity Entity, string Iri)> entityTypes,
        string defaultNamespace,
        DdlService schema,
        CancellationToken cancellationToken)
    {
        if (alias.Length > 0)
        {
            var named = entityTypes.Where(e => e.Entity.Alias == alias).Select(e => e.Entity).FirstOrDefault();
            return named ?? throw new AriadneGeneralException($"Filter refers to alias '{alias}', which is not in the From list");
        }

        // A filter without an alias belongs to the one entity type that has the attribute in its domain.
        var attributeIri = attributeName == "*" || attributeName == Label ? attributeName : DdlContext.Resolve(defaultNamespace, attributeName);
        var matches = new List<NetworkSearchEntity>();
        foreach (var (entity, iri) in entityTypes)
        {
            if (attributeIri is "*" or Label)
            {
                matches.Add(entity);
                continue;
            }

            var (typeNamespace, typeName) = RdfNames.SplitIri(iri);
            var (attributeNamespace, attributeLocal) = RdfNames.SplitIri(attributeIri);
            if (await schema.AttributeTypes.IsEntityTypeInDomainAsync(typeNamespace, typeName, attributeNamespace, attributeLocal, cancellationToken).ConfigureAwait(false))
            {
                matches.Add(entity);
            }
        }

        if (matches.Count > 1 && attributeIri is not ("*" or Label))
        {
            throw new AriadneGeneralException($"Ambiguous refernce found for {attributeIri}");
        }

        return matches.Count > 0 ? matches[0] : throw new AriadneGeneralException($"No entity type in the search has the attribute {attributeIri}");
    }
}
