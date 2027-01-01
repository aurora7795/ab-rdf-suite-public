using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace AbRdfSuite.Mcp;

/// <summary>Turns Ariadne's result XML into compact JSON for a model, cutting long results at a row limit.</summary>
internal static class ResultJson
{
    /// <summary>Converts a <c>Results</c> document.</summary>
    /// <param name="resultsXml">The document text.</param>
    /// <param name="maxRows">The most rows or network results to keep.</param>
    /// <param name="truncated">Set when rows were cut off.</param>
    /// <returns>An array with one item per result of the script.</returns>
    public static JsonArray Convert(string resultsXml, int maxRows, out bool truncated)
    {
        var root = XDocument.Parse(resultsXml).Root!;
        var cut = false;
        var output = new JsonArray();
        foreach (var element in root.Elements())
        {
            output.Append(ConvertElement(element, maxRows, ref cut));
        }

        truncated = cut;
        return output;
    }

    private static JsonObject ConvertElement(XElement element, int maxRows, ref bool truncated)
    {
        if (element.Name.LocalName == "QueryResult")
        {
            return ConvertQueryResult(element, maxRows, ref truncated);
        }

        if (element.Name.LocalName == "SearchResults")
        {
            var results = element.Elements("SearchResult").ToList();
            var network = new JsonArray();
            foreach (var result in results.Take(maxRows))
            {
                network.Append(Generic(result));
            }

            if (results.Count > maxRows)
            {
                truncated = true;
            }

            return new JsonObject { ["kind"] = "network", ["results"] = network };
        }

        return Generic(element);
    }

    private static JsonObject ConvertQueryResult(XElement queryResult, int maxRows, ref bool truncated)
    {
        var cells = queryResult.Descendants("Result").ToList();
        var columns = new List<string>();
        var rows = new List<Dictionary<string, string?>>();
        Dictionary<string, string?>? row = null;
        foreach (var cell in cells)
        {
            var name = (string?)cell.Attribute("name") ?? string.Empty;
            if (row is null || row.ContainsKey(name))
            {
                row = [];
                rows.Add(row);
            }

            row[name] = (string?)cell.Attribute("value");
            if (!columns.Contains(name))
            {
                columns.Add(name);
            }
        }

        if (rows.Count > maxRows)
        {
            truncated = true;
        }

        var array = new JsonArray();
        foreach (var r in rows.Take(maxRows))
        {
            var item = new JsonObject();
            foreach (var column in columns)
            {
                item[column] = r.TryGetValue(column, out var value) ? value : null;
            }

            array.Append(item);
        }

        return new JsonObject
        {
            ["kind"] = "table",
            ["columns"] = new JsonArray(columns.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()),
            ["rows"] = array,
        };
    }

    private static JsonObject Generic(XElement element)
    {
        var obj = new JsonObject { ["element"] = element.Name.LocalName };
        foreach (var attribute in element.Attributes())
        {
            obj[attribute.Name.LocalName] = attribute.Value;
        }

        if (!element.HasElements)
        {
            if (element.Value.Length > 0)
            {
                obj["text"] = element.Value;
            }

            return obj;
        }

        var children = new JsonArray();
        foreach (var child in element.Elements())
        {
            children.Append(Generic(child));
        }

        obj["children"] = children;
        return obj;
    }
}
