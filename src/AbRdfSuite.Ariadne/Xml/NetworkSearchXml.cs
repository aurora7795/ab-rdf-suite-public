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
        var spec = new NetworkSearchSpec();
        foreach (var from in searchQuery.Descendants("From").Descendants("EntityType"))
        {
            var (ns, name) = reader.TypeRef(from, "EntityTypeUrl", ["EntityName"]);
            spec.EntityTypes.Add(new NetworkEntitySpec(ns, name, AriadneXmlReader.Text(from, "Alias")));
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

            spec.Filters.Add(new NetworkFilterSpec(AriadneXmlReader.Text(filter, "Alias"), AriadneXmlReader.ReadFilter(filter)));
        }

        foreach (var link in searchQuery.Descendants("FixedLink"))
        {
            spec.FixedLinks.Add(new NetworkFixedLinkSpec(
                AriadneXmlReader.Text(link, "LinkFrom"),
                AriadneXmlReader.Text(link, "LinkTo"),
                AriadneXmlReader.Text(link, "LinkName"),
                AriadneXmlReader.Text(link, "Directionality")));
        }

        foreach (var link in searchQuery.Descendants("ElasticLink"))
        {
            spec.ElasticLinks.Add(new NetworkElasticLinkSpec(AriadneXmlReader.Text(link, "LinkFrom"), AriadneXmlReader.Text(link, "LinkTo"), AriadneXmlReader.Text(link, "MaxHops")));
        }

        await NetworkSearchBuilder.BuildAsync(spec, query, schema, cancellationToken).ConfigureAwait(false);
    }

    internal static string EmptyToWildcard(string? text) => string.IsNullOrWhiteSpace(text) ? "*" : text;

    internal static NetworkSearchLink ElasticLink(string? from, string? to, string? maxHops) => new()
    {
        FromAlias = from ?? string.Empty,
        ToAlias = to ?? string.Empty,
        IsElastic = true,
        NonDirectional = true,
        MaximumHops = int.TryParse(maxHops ?? "1", NumberStyles.None, CultureInfo.InvariantCulture, out var hops)
            ? hops
            : throw new AriadneGeneralException($"'{maxHops}' is not a valid number of hops."),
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
