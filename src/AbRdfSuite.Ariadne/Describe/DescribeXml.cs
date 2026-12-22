using System.Xml.Linq;
using AbRdfSuite.Ariadne.Model;

namespace AbRdfSuite.Ariadne.Describe;

/// <summary>Renders described schema objects in the XML shapes the legacy engine returned, so existing clients keep working.</summary>
public static class DescribeXml
{
    /// <summary>Renders an attribute type as <c>DescribeAttributeResult</c>.</summary>
    /// <param name="attributeType">The attribute type.</param>
    /// <returns>The element.</returns>
    public static XElement AttributeType(AriadneAttributeType attributeType)
    {
        ArgumentNullException.ThrowIfNull(attributeType);
        return new XElement(
            "DescribeAttributeResult",
            new XElement("Namespace", attributeType.AttributeNamespace),
            new XElement("AttributeName", attributeType.AttributeName),
            new XElement("DataType", attributeType.DataType),
            new XElement("IsUsedBy", attributeType.Domains.Select(d => new XElement("EntityType", d.FullUri))));
    }

    /// <summary>Renders an entity type as <c>EntityDefinition/DescribeEntityTypeResult</c>.</summary>
    /// <param name="entityType">The entity type.</param>
    /// <param name="children">The names of the direct subclasses. The <c>Children</c> element is left out when there are none.</param>
    /// <returns>The element.</returns>
    public static XElement EntityType(AriadneEntityType entityType, IReadOnlyCollection<string> children)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentNullException.ThrowIfNull(children);
        var result = new XElement(
            "DescribeEntityTypeResult",
            new XElement("Namespace", entityType.EntityNamespace),
            new XElement("EntityName", entityType.EntityName),
            new XElement(
                "EntityAttributes",
                entityType.EntAttributes.Select(a => new XElement(
                    "EntityAttribute",
                    new XAttribute("namespace", a.AttributeNamespace),
                    new XAttribute("name", a.AttributeName),
                    new XAttribute("dataType", a.DataType)))),
            new XElement("Parent", entityType.IsSubclassOf));
        if (children.Count > 0)
        {
            result.Add(new XElement("Children", children.Select(c => new XElement("Child", c))));
        }

        return new XElement("EntityDefinition", result);
    }

    /// <summary>Renders a link type as <c>LinkDefinition/DescribeLinkTypeResult</c>.</summary>
    /// <param name="linkType">The link type.</param>
    /// <returns>The element.</returns>
    public static XElement LinkType(AriadneLinkType linkType)
    {
        ArgumentNullException.ThrowIfNull(linkType);
        return new XElement(
            "LinkDefinition",
            new XElement(
                "DescribeLinkTypeResult",
                new XElement("Namespace", linkType.LinkTypeNamespace),
                new XElement("LinkDescription", linkType.LinkTypeName),
                new XElement("Directionality", linkType.IsUniDirectional ? "NonDirectional" : "Directional"),
                new XElement("Ranges", linkType.Ranges.Select(r => new XElement("Range", r.FullUri))),
                new XElement("Domains", linkType.Domains.Select(d => new XElement("Domain", d.FullUri)))));
    }

    /// <summary>Renders the list of entity types as <c>EntityDefinition</c>.</summary>
    /// <param name="entityTypes">The entity types.</param>
    /// <returns>The element.</returns>
    public static XElement EntityTypeList(IEnumerable<SemanticUri> entityTypes)
    {
        ArgumentNullException.ThrowIfNull(entityTypes);
        return new XElement("EntityDefinition", entityTypes.Select(t => new XElement("EntityType", t.FullUri)));
    }

    /// <summary>Renders the list of link types as <c>LinkDefinition</c>.</summary>
    /// <param name="linkTypes">The link types.</param>
    /// <returns>The element.</returns>
    public static XElement LinkTypeList(IEnumerable<SemanticUri> linkTypes)
    {
        ArgumentNullException.ThrowIfNull(linkTypes);
        return new XElement("LinkDefinition", linkTypes.Select(t => new XElement("LinkType", t.FullUri)));
    }
}
