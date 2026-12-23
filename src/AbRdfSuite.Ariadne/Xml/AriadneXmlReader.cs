using System.Xml.Linq;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>Reads the Ariadne XML documents (the output of EQL translation) into model objects.</summary>
internal sealed class AriadneXmlReader(string defaultNamespace)
{
    private readonly string _defaultNamespace = defaultNamespace;

    private static readonly string[] EntityNameElements = ["EntityName", "EntityTypeName", "EntityType"];
    private static readonly string[] LinkNameElements = ["LinkName", "LinkDescription"];

    public static string Text(XElement element, string name) => element.Element(name)?.Value.Trim() ?? string.Empty;

    /// <summary>Makes a bare host such as <c>http://morsedata.com</c> usable as a prefix.</summary>
    public static string NormalizeNamespace(string text)
    {
        if (RdfNames.IsAbsoluteIri(text) && !text.EndsWith('/') && !text.EndsWith('#'))
        {
            return text + "/";
        }

        return text;
    }

    /// <summary>Reads a type reference: a <c>*Url</c> element (what EQL produces) or <c>Namespace</c> plus a name element (the older hand-written form).</summary>
    public (string Namespace, string Name) TypeRef(XElement element, string urlElement, string[] nameElements)
    {
        var url = Text(element, urlElement);
        if (url.Length > 0)
        {
            return Split(url, _defaultNamespace);
        }

        var declared = Text(element, "Namespace");
        var ns = declared.Length > 0 ? NormalizeNamespace(declared) : _defaultNamespace;
        foreach (var name in nameElements)
        {
            var value = Text(element, name);
            if (value.Length > 0)
            {
                return Split(value, ns);
            }
        }

        throw new FormatException($"<{element.Name.LocalName}> names no type.");
    }

    /// <summary>Splits an IRI into namespace and name; anything else is a name in <paramref name="defaultNamespace"/>.</summary>
    public static (string Namespace, string Name) Split(string text, string defaultNamespace)
    {
        text = text.Trim().Trim('\'', '"');
        return RdfNames.IsAbsoluteIri(text) ? RdfNames.SplitIri(text) : (defaultNamespace, text);
    }

    /// <summary>The namespace the legacy parser wrote for <c>DESCRIBE ATTRIBUTE</c>, whatever the session namespace was (normalised to end with a slash).</summary>
    internal const string LegacyDescribeNamespace = "http://morsedata.com/";

    /// <summary>
    /// The attribute a <c>DescribeAttribute</c> element names. A bare name written by the legacy parser carries the placeholder namespace
    /// <see cref="LegacyDescribeNamespace"/>; when the session has a default namespace the name is looked up there instead.
    /// </summary>
    /// <param name="element">The operation element.</param>
    /// <returns>The namespace and local name.</returns>
    public (string Namespace, string Name) AttributeRef(XElement element)
    {
        var reference = TypeRef(element, "AttributeTypeUrl", ["AttributeName"]);
        return reference.Namespace == LegacyDescribeNamespace && _defaultNamespace.Length > 0 ? (_defaultNamespace, reference.Name) : reference;
    }

    public (string Namespace, string Name) EntityTypeRef(XElement element) => TypeRef(element, "EntityTypeUrl", EntityNameElements);

    public (string Namespace, string Name) LinkTypeRef(XElement element) => TypeRef(element, "LinkTypeUrl", LinkNameElements);

    public AriadneEntityType ReadCreateEntityType(XElement element)
    {
        var (ns, name) = EntityTypeRef(element);
        var entityType = new AriadneEntityType(ns, name);
        var parent = Text(element, "SubClassOf");
        if (parent.Length == 0)
        {
            parent = Text(element, "IsSubClassOf");
        }

        if (parent.Length > 0)
        {
            entityType.IsSubclassOf = parent;
        }

        foreach (var attribute in element.Descendants("EntityAttribute"))
        {
            entityType.EntAttributes.Add(ReadAttributeType(attribute, ns));
        }

        return entityType;
    }

    public AriadneEntityType ReadAlterEntityType(XElement element)
    {
        var (ns, name) = EntityTypeRef(element);
        var entityType = new AriadneEntityType(ns, name);
        var newName = Text(element, "RenameTo");
        if (newName.Length > 0)
        {
            entityType.EntityTypeNewName = newName;
        }

        foreach (var attribute in element.Descendants("AddAttributes").Descendants("EntityAttribute"))
        {
            entityType.EntAttribsToAdd.Add(ReadAttributeType(attribute, ns));
        }

        foreach (var attribute in element.Descendants("DropAttributes").Descendants("EntityAttribute"))
        {
            entityType.EntAttribsToRemove.Add(ReadAttributeType(attribute, ns));
        }

        // The sample documents spell the wrapper both ModifyAttribute and ModifyAttibute, so look at the attributes themselves.
        foreach (var attribute in element.Descendants("ModifyAttributes").Descendants("EntityAttribute"))
        {
            var oldName = (string?)attribute.Attribute("oldName");
            var modify = new AriadneAttributeType { AttributeNamespace = ns };
            if (oldName is not null)
            {
                modify.AttributeName = oldName;
                modify.AttributeNewName = (string?)attribute.Attribute("newName");
            }
            else
            {
                modify.AttributeName = (string?)attribute.Attribute("name") ?? string.Empty;
            }

            modify.DataType = (string?)attribute.Attribute("dataType") ?? string.Empty;
            entityType.EntAttribsToModify.Add(modify);
        }

        return entityType;
    }

    private static AriadneAttributeType ReadAttributeType(XElement attribute, string entityNamespace)
    {
        var name = (string?)attribute.Attribute("name") ?? string.Empty;
        var (ns, local) = Split(name, entityNamespace);
        return new AriadneAttributeType
        {
            AttributeNamespace = ns,
            AttributeName = local,
            DataType = (string?)attribute.Attribute("dataType") ?? string.Empty,
        };
    }

    public AriadneLinkType ReadCreateLinkType(XElement element, bool uniDirectional)
    {
        var (ns, name) = LinkTypeRef(element);
        var linkType = new AriadneLinkType { LinkTypeNamespace = ns, LinkTypeName = name, IsUniDirectional = uniDirectional };
        foreach (var domain in element.Descendants("LinkFrom"))
        {
            linkType.Domains.Add(ToUri(domain.Value, ns));
        }

        foreach (var range in element.Descendants("LinkTo"))
        {
            linkType.Ranges.Add(ToUri(range.Value, ns));
        }

        return linkType;
    }

    public AriadneLinkType ReadAlterLinkType(XElement element)
    {
        var (ns, name) = LinkTypeRef(element);
        var linkType = new AriadneLinkType { LinkTypeNamespace = ns, LinkTypeOriginalName = name, LinkTypeName = name };
        var newName = Text(element, "RenameTo");
        if (newName.Length > 0)
        {
            linkType.LinkTypeName = newName;
        }

        var direction = Text(element, "ModifyDirectionality");
        if (direction.Length > 0)
        {
            // The legacy reader reset this flag straight after reading it, so a directionality change was never applied.
            linkType.ChangeDirectionality = true;
            linkType.IsUniDirectional = !direction.Equals("directional", StringComparison.OrdinalIgnoreCase);
        }

        AddAll(element, "AddDomain", linkType.DomainsToAdd, ns);
        AddAll(element, "DropDomain", linkType.DomainsToRemove, ns);
        AddAll(element, "AddRange", linkType.RangesToAdd, ns);
        AddAll(element, "DropRange", linkType.RangesToRemove, ns);
        return linkType;
    }

    private static void AddAll(XElement element, string tag, IList<SemanticUri> target, string defaultNamespace)
    {
        foreach (var item in element.Descendants(tag))
        {
            target.Add(ToUri((string?)item.Attribute("name") ?? string.Empty, defaultNamespace));
        }
    }

    private static SemanticUri ToUri(string text, string defaultNamespace)
    {
        var (ns, name) = Split(text, defaultNamespace);
        return new SemanticUri(ns, name);
    }

    public AriadneLink ReadLink(XElement element)
    {
        var (ns, name) = LinkTypeRef(element);
        var (fromNs, fromUid) = Split(Text(element, "LinkFrom"), ns);
        var (toNs, toUid) = Split(Text(element, "LinkTo"), ns);
        return new AriadneLink(fromNs, fromUid, toNs, toUid, ns, name);
    }

    internal static string? Clean(string? value) => value?.Trim().Trim('"').Trim('\'');

    public static AriadneSearchAttribute ReadFilter(XElement filter)
    {
        var name = Text(filter, "AttributeName");
        var single = filter.Element("AttributeValue") ?? filter.Element("Value");
        var values = filter.Element("Values")?.Elements().Select(v => Clean(v.Value) ?? string.Empty).ToList() ?? [];
        var token = Text(filter, "Operator").ToUpperInvariant();
        if (token.Length == 0)
        {
            token = "EQUALITY";
        }

        // EQL writes a negation either as "NOT <operator>" or, for lists, as a separate <Not> element.
        var negated = filter.Element("Not") is not null;
        if (token.StartsWith("NOT ", StringComparison.Ordinal))
        {
            negated = true;
            token = token[4..];
        }

        return BuildFilter(name, token, negated, Clean(single?.Value), values);
    }

    /// <summary>Makes a search condition from an operator token (<c>EQUALITY</c>, <c>LIKE</c>, <c>GREATERTHAN</c>, ...) and already cleaned values.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="token">The operator, in upper case, without <c>NOT</c>.</param>
    /// <param name="negated">Whether the condition is negated.</param>
    /// <param name="value">The single value.</param>
    /// <param name="values">The values of <c>BETWEEN</c> and <c>IN</c>.</param>
    /// <returns>The condition.</returns>
    internal static AriadneSearchAttribute BuildFilter(string name, string token, bool negated, string? value, IReadOnlyList<string> values)
    {
        if (negated)
        {
            return token switch
            {
                "EQUALITY" => new AriadneSearchAttribute(name, AriadneOperator.NotEquality, value),
                "LIKE" => new AriadneSearchAttribute(name, AriadneOperator.NotLike, value),
                "GREATERTHAN" => new AriadneSearchAttribute(name, AriadneOperator.LessThanOrEqualTo, value),
                "LESSTHAN" => new AriadneSearchAttribute(name, AriadneOperator.GreaterThanOrEqualTo, value),
                "IN" => new AriadneSearchAttribute(name, AriadneOperator.NotIn, values),
                _ => throw new FormatException($"NOT {token} is not supported in a search filter."),
            };
        }

        return token switch
        {
            "EQUALITY" => new AriadneSearchAttribute(name, AriadneOperator.Equality, value),
            "LIKE" => new AriadneSearchAttribute(name, AriadneOperator.Like, value),
            "NOTLIKE" => new AriadneSearchAttribute(name, AriadneOperator.NotLike, value),
            "GREATERTHAN" => new AriadneSearchAttribute(name, AriadneOperator.GreaterThan, value),
            "LESSTHAN" => new AriadneSearchAttribute(name, AriadneOperator.LessThan, value),
            "GREATERTHANOREQUALTO" => new AriadneSearchAttribute(name, AriadneOperator.GreaterThanOrEqualTo, value),
            "LESSTHANOREQUALTO" => new AriadneSearchAttribute(name, AriadneOperator.LessThanOrEqualTo, value),
            "BETWEEN" when values.Count == 2 => new AriadneSearchAttribute(name, AriadneOperator.Between, values[0], values[1]),
            "IN" => new AriadneSearchAttribute(name, AriadneOperator.In, values),
            "NOTIN" => new AriadneSearchAttribute(name, AriadneOperator.NotIn, values),
            _ => throw new FormatException($"Unsupported operator '{token}' in a search filter."),
        };
    }

    /// <summary>Reads the conditions of a <c>Where</c> element: <c>Filters/Filter</c> (EQL output) or <c>EntityAttributes/EntityAttribute</c> (older samples).</summary>
    public static List<AriadneSearchAttribute> ReadWhere(XElement? where)
    {
        var conditions = new List<AriadneSearchAttribute>();
        if (where is null)
        {
            return conditions;
        }

        var filters = where.Element("Filters")?.Elements("Filter") ?? where.Element("EntityAttributes")?.Elements("EntityAttribute") ?? [];
        conditions.AddRange(filters.Select(ReadFilter));
        return conditions;
    }

    public SimpleSearchQuery ReadSimpleSearch(XElement element)
    {
        var query = new SimpleSearchQuery { QueryAs = (string?)element.Attribute("queryAs") };
        foreach (var from in element.Elements("From"))
        {
            var (ns, name) = EntityTypeRef(from);
            query.EntityTypes.Add(new AriadneEntityType(ns, name));
        }

        var defaultNamespace = query.EntityTypes.Count > 0 ? query.EntityTypes[0].EntityNamespace : "urn:ariadne:";
        var select = element.Element("Select");
        foreach (var attribute in select?.Descendants("EntityAttribute") ?? [])
        {
            var name = Text(attribute, "AttributeName");
            AriadneEntityAttribute selected;
            if (name == "*")
            {
                selected = new AriadneEntityAttribute(true);
            }
            else if (RdfNames.IsAbsoluteIri(name))
            {
                selected = new AriadneEntityAttribute(RdfNames.SplitIri(name).Namespace, name, null);
            }
            else
            {
                selected = new AriadneEntityAttribute(defaultNamespace, name, null);
            }

            var alias = Text(attribute, "Alias");
            selected.Alias = alias.Length > 0 ? alias : null;
            query.Attributes.Add(selected);
        }

        foreach (var condition in ReadWhere(element.Element("Where")))
        {
            var holder = new AriadneSearchEntity();
            holder.Attributes.Add(condition);
            query.AndFilters.Add(holder);
        }

        return query;
    }
}
