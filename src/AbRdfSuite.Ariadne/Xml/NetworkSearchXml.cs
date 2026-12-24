using System.Globalization;
using System.Xml.Linq;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Helpers for network search statements, and the writer of the result XML.
/// </summary>
internal static class NetworkSearchXml
{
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
