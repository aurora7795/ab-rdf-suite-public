using System.Globalization;
using System.Xml.Linq;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Reads network search XML into a <see cref="NetworkSearchQuery"/> and writes the results back.
/// This replaces the legacy <c>EqlToNetworkSearchParser</c>, which went through a second XML form; both forms are read directly.
/// </summary>
internal static class NetworkSearchXml
{
    public static bool IsNetwork(XElement searchQuery) =>
        string.Equals(AriadneXmlReader.Text(searchQuery, "Select"), "NETWORK", StringComparison.OrdinalIgnoreCase)
        || searchQuery.Elements("MorseEntity").Any();

    public static async Task<NetworkSearchQuery> ReadAsync(XElement searchQuery, AriadneXmlReader reader, DdlService schema, CancellationToken cancellationToken)
    {
        var query = new NetworkSearchQuery { Namespace = AriadneXmlReader.NormalizeNamespace(AriadneXmlReader.Text(searchQuery, "SearchNamespace")) };
        if (searchQuery.Elements("MorseEntity").Any())
        {
            ReadMorseForm(searchQuery, query);
            return query;
        }

        await ReadEqlFormAsync(searchQuery, query, reader, schema, cancellationToken).ConfigureAwait(false);
        return query;
    }

    private static void ReadMorseForm(XElement searchQuery, NetworkSearchQuery query)
    {
        foreach (var morse in searchQuery.Elements("MorseEntity"))
        {
            var entity = new NetworkSearchEntity { Alias = AriadneXmlReader.Text(morse, "UID"), EntityType = AriadneXmlReader.Text(morse, "EntityType") };
            foreach (var attribute in morse.Element("EntityAttributes")?.Elements("EntityAttribute") ?? [])
            {
                entity.Conditions.Add(new NetworkSearchCondition((string?)attribute.Attribute("name") ?? "*", Model.AriadneOperator.Equality, (string?)attribute.Attribute("value") ?? string.Empty));
            }

            query.Entities.Add(entity);
        }

        foreach (var fixedLink in searchQuery.Elements("FixedLink"))
        {
            query.Links.Add(new NetworkSearchLink
            {
                FromAlias = (string?)fixedLink.Attribute("FromUID") ?? string.Empty,
                ToAlias = (string?)fixedLink.Attribute("ToUID") ?? string.Empty,
                Description = EmptyToWildcard((string?)fixedLink.Attribute("Description")),
                NonDirectional = string.Equals((string?)fixedLink.Attribute("NonDirectional"), "true", StringComparison.OrdinalIgnoreCase),
            });
        }

        foreach (var elastic in searchQuery.Elements("ElasticLink"))
        {
            query.Links.Add(ElasticLink((string?)elastic.Attribute("FromUID"), (string?)elastic.Attribute("ToUID"), (string?)elastic.Attribute("MaxHops")));
        }
    }

    private static async Task ReadEqlFormAsync(XElement searchQuery, NetworkSearchQuery query, AriadneXmlReader reader, DdlService schema, CancellationToken cancellationToken)
    {
        var entityTypes = new List<(NetworkSearchEntity Entity, string Iri)>();
        var unnamed = 0;
        foreach (var from in searchQuery.Descendants("From").Descendants("EntityType"))
        {
            var (ns, name) = reader.TypeRef(from, "EntityTypeUrl", ["EntityName"]);
            if (ns.Length == 0)
            {
                ns = query.Namespace;
            }

            var iri = ns + name;
            var alias = AriadneXmlReader.Text(from, "Alias");
            if (alias.Length == 0)
            {
                alias = iri + (unnamed++).ToString(CultureInfo.InvariantCulture);
            }

            var entity = new NetworkSearchEntity { Alias = alias, EntityType = iri };
            query.Entities.Add(entity);
            entityTypes.Add((entity, iri));
        }

        if (query.Namespace.Length == 0 && entityTypes.Count > 0)
        {
            query.Namespace = RdfNames.SplitIri(entityTypes[0].Iri).Namespace;
        }

        foreach (var filter in searchQuery.Descendants("Where").Descendants("Filter"))
        {
            if (string.Equals(AriadneXmlReader.Text(filter, "Concatenation"), "OR", StringComparison.OrdinalIgnoreCase))
            {
                throw new AriadneGeneralException("OR filters are not supported in network searches");
            }

            if (filter.Element("AttributeName") is null)
            {
                continue;
            }

            var condition = AriadneXmlReader.ReadFilter(filter);
            var target = await FindEntityAsync(filter, condition.AttributeName, entityTypes, query.Namespace, schema, cancellationToken).ConfigureAwait(false);
            target.Conditions.Add(new NetworkSearchCondition(condition.AttributeName, condition.AttributeOperator, condition.AttributeValue ?? string.Empty));
        }

        foreach (var link in searchQuery.Descendants("FixedLink"))
        {
            var directionality = AriadneXmlReader.Text(link, "Directionality");
            query.Links.Add(new NetworkSearchLink
            {
                FromAlias = AriadneXmlReader.Text(link, "LinkFrom"),
                ToAlias = AriadneXmlReader.Text(link, "LinkTo"),
                Description = EmptyToWildcard(AriadneXmlReader.Text(link, "LinkName")),
                NonDirectional = directionality.Replace("_", string.Empty, StringComparison.Ordinal).ToUpperInvariant() switch
                {
                    "DIRECTIONAL" => false,
                    "NONDIRECTIONAL" => true,
                    _ => throw new AriadneGeneralException("illegal Directionality type"),
                },
            });
        }

        foreach (var link in searchQuery.Descendants("ElasticLink"))
        {
            query.Links.Add(ElasticLink(AriadneXmlReader.Text(link, "LinkFrom"), AriadneXmlReader.Text(link, "LinkTo"), AriadneXmlReader.Text(link, "MaxHops")));
        }
    }

    private static async Task<NetworkSearchEntity> FindEntityAsync(
        XElement filter,
        string attributeName,
        List<(NetworkSearchEntity Entity, string Iri)> entityTypes,
        string defaultNamespace,
        DdlService schema,
        CancellationToken cancellationToken)
    {
        var alias = AriadneXmlReader.Text(filter, "Alias");
        if (alias.Length > 0)
        {
            var named = entityTypes.Where(e => e.Entity.Alias == alias).Select(e => e.Entity).FirstOrDefault();
            return named ?? throw new AriadneGeneralException($"Filter refers to alias '{alias}', which is not in the From list");
        }

        // A filter without an alias belongs to the one entity type that has the attribute in its domain.
        var attributeIri = attributeName == "*" || attributeName == "http://www.w3.org/2000/01/rdf-schema#label" ? attributeName : DdlContext.Resolve(defaultNamespace, attributeName);
        var matches = new List<NetworkSearchEntity>();
        foreach (var (entity, iri) in entityTypes)
        {
            if (attributeIri == "*" || attributeIri == "http://www.w3.org/2000/01/rdf-schema#label")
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

        if (matches.Count > 1 && attributeIri is not ("*" or "http://www.w3.org/2000/01/rdf-schema#label"))
        {
            throw new AriadneGeneralException($"Ambiguous refernce found for {attributeIri}");
        }

        return matches.Count > 0 ? matches[0] : throw new AriadneGeneralException($"No entity type in the search has the attribute {attributeIri}");
    }

    private static string EmptyToWildcard(string? text) => string.IsNullOrWhiteSpace(text) ? "*" : text;

    private static NetworkSearchLink ElasticLink(string? from, string? to, string? maxHops) => new()
    {
        FromAlias = from ?? string.Empty,
        ToAlias = to ?? string.Empty,
        IsElastic = true,
        NonDirectional = true,
        MaximumHops = int.Parse(maxHops ?? "1", CultureInfo.InvariantCulture),
    };

    public static XElement Write(IEnumerable<NetworkSearchResult> results)
    {
        var root = new XElement("SearchResults");
        foreach (var result in results)
        {
            var node = new XElement("SearchResult");
            foreach (var entity in result.Entities)
            {
                node.Add(new XElement("SearchEntity", new XAttribute("UID", entity.Iri), new XAttribute("label", entity.Label)));
            }

            foreach (var link in result.Links)
            {
                node.Add(new XElement("SearchLink", new XAttribute("FromUID", link.FromIri), new XAttribute("ToUID", link.ToIri), new XAttribute("Description", link.Description)));
            }

            root.Add(node);
        }

        return root;
    }
}
