using System.Globalization;
using System.Text;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>
/// Writes an EQL syntax tree as the one-line Ariadne XML of the legacy parser, byte for byte (the golden files in
/// <c>tests/golden</c> are the specification). The XML is no longer needed to run EQL: <see cref="EqlExecutor"/> runs the tree.
/// This writer keeps the XML form for <see cref="Xml.AriadneXmlExecutor"/>, for tools that read it, and as the reference
/// that the direct path is compared with.
/// </summary>
public static class EqlXmlWriter
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\" ?>";

    /// <summary>Writes a statement as XML.</summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The XML document, on one line, with the legacy declaration.</returns>
    public static string Write(EqlStatement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return Declaration + Body(statement);
    }

    private static string Text(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static string Attr(string value) => Text(value).Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string Wrap(string wrapper, string body) => $"<{wrapper}>{body}</{wrapper}>";

    private static string EntityTypeName(string name) => $"<EntityTypeUrl>{Text(name)}</EntityTypeUrl>";

    private static string LinkTypeName(string name) => $"<LinkTypeUrl>{Text(name)}</LinkTypeUrl>";

    private static string Body(EqlStatement statement) => statement switch
    {
        EqlBeginTransaction begin => $"<Transactions><BeginTransaction>{Text(begin.Url)}</BeginTransaction></Transactions>",
        EqlEndTransaction => "<Transactions><EndTransaction></EndTransaction></Transactions>",
        EqlEntityTypeStatement entityType => Wrap("EntityDefinition", EntityDefinition(entityType)),
        EqlLinkTypeStatement linkType => Wrap("LinkDefinition", LinkDefinition(linkType)),
        EqlCreateEntity or EqlUpdateEntity or EqlDeleteEntity => Wrap("EntityManipulation", EntityManipulation(statement)),
        EqlManipulationStatement => Wrap("LinkManipulation", LinkManipulation(statement)),
        EqlSearch search => Wrap("SearchQueries", Queries(search)),
        _ => throw new ArgumentException($"Unknown statement {statement.GetType().Name}.", nameof(statement)),
    };

    // ----- entity type DDL -----

    private static string EntityDefinition(EqlEntityTypeStatement statement) => statement switch
    {
        EqlCreateEntityType create => Wrap("CreateEntityType", EntityTypeName(create.Name) + (create.SubClassOf is null ? string.Empty : $"<SubClassOf>{Text(create.SubClassOf)}</SubClassOf>") + Wrap("EntityAttributes", AttributeDefinitions(create.Attributes))),
        EqlAlterEntityType alter => Wrap("AlterEntityType", EntityTypeName(alter.Name) + string.Concat(alter.Changes.Select(EntityTypeChange))),
        EqlDeleteEntityType delete => Wrap("DeleteEntityType", EntityTypeName(delete.Name)),
        EqlDescribeEntityType describe => Wrap("DescribeEntityType", EntityTypeName(describe.Name)),

        // The legacy parser always wrote this namespace; see docs/eql-grammar.md.
        EqlDescribeAttributeType attribute => $"<DescribeAttribute><Namespace>http://morsedata.com</Namespace><AttributeName>{Text(attribute.Name)}</AttributeName></DescribeAttribute>",
        EqlListEntityTypes => "<ListEntityTypes/>",
        _ => throw new ArgumentException($"Unknown statement {statement.GetType().Name}.", nameof(statement)),
    };

    private static string AttributeDefinitions(IEnumerable<EqlAttributeDefinition> attributes) =>
        string.Concat(attributes.Select(a => $"<EntityAttribute name=\"{Attr(a.Name)}\" dataType=\"{a.DataType}\"/>"));

    private static string EntityTypeChange(EqlEntityTypeChange change) => change switch
    {
        EqlRenameEntityType rename => $"<RenameTo>{Text(rename.NewName)}</RenameTo>",
        EqlAddAttributes add => Wrap("AddAttributes", AttributeDefinitions(add.Attributes)),
        EqlDropAttributes drop => Wrap("DropAttributes", AttributeDefinitions(drop.Attributes)),
        EqlModifyAttributes modify => Wrap("ModifyAttributes", string.Concat(modify.Modifications.Select(AttributeModification))),
        _ => throw new ArgumentException($"Unknown change {change.GetType().Name}.", nameof(change)),
    };

    private static string AttributeModification(EqlAttributeModification modification) => modification switch
    {
        EqlRenameAttributeType rename => $"<EntityAttribute oldName=\"{Attr(rename.OldName)}\" newName=\"{Attr(rename.NewName)}\"/>",
        EqlChangeAttributeDataType change => $"<EntityAttribute name=\"{Attr(change.Name)}\" dataType=\"{change.DataType}\"/>",
        _ => throw new ArgumentException($"Unknown modification {modification.GetType().Name}.", nameof(modification)),
    };

    // ----- link type DDL -----

    private static string LinkDefinition(EqlLinkTypeStatement statement) => statement switch
    {
        EqlCreateLinkType create => Wrap(
            create.Directional ? "CreateDirectionalLinkType" : "CreateNonDirectionalLinkType",
            LinkTypeName(create.Name)
            + (create.SubPropertyOf is null ? string.Empty : $"<SubPropertyOf>{Text(create.SubPropertyOf)}</SubPropertyOf>")
            + $"<LinkFrom>{Text(create.From)}</LinkFrom>{(create.SubPropertyOf is null ? " " : string.Empty)}<LinkTo>{Text(create.To)}</LinkTo>"),
        EqlAlterLinkType alter => Wrap("AlterLinkType", LinkTypeName(alter.Name) + string.Concat(alter.Changes.Select(LinkTypeChange))),
        EqlDeleteLinkType delete => Wrap("DeleteLinkType", LinkTypeName(delete.Name)),
        EqlDescribeLinkType describe => Wrap("DescribeLinkType", LinkTypeName(describe.Name)),
        EqlListLinkTypes => "<ListLinkTypes/>",
        _ => throw new ArgumentException($"Unknown statement {statement.GetType().Name}.", nameof(statement)),
    };

    private static string LinkTypeChange(EqlLinkTypeChange change) => change switch
    {
        EqlRenameLinkType rename => $"<RenameTo>{Text(rename.NewName)}</RenameTo>",
        EqlModifyDirectionality direction => $"<ModifyDirectionality>{(direction.Directional ? "DIRECTIONAL" : "NON_DIRECTIONAL")}</ModifyDirectionality>",
        EqlAmendDomainRange amend => Wrap("Amendments", string.Concat(amend.Items.Select(i => $"<{i.Action} name=\"{Attr(i.EntityType)}\"/>"))),
        _ => throw new ArgumentException($"Unknown change {change.GetType().Name}.", nameof(change)),
    };

    // ----- entity and link DML -----

    private static string EntityManipulation(EqlStatement statement) => statement switch
    {
        EqlCreateEntity create => (create.QueryAs is null ? "<CreateEntity>" : $"<CreateEntity queryAs = \"%{Attr(create.QueryAs)}\">") + EntityTypeName(create.EntityType) + Wrap("EntityAttributes", AttributeValues(create.Attributes)) + "</CreateEntity>",
        EqlUpdateEntity update => Wrap("UpdateEntity", EntityTypeName(update.EntityType) + Wrap("EntityAttributes", AttributeValues(update.Attributes)) + Where(update.Where)),
        EqlDeleteEntity delete => Wrap("DeleteEntity", EntityTypeName(delete.EntityType) + Where(delete.Where)),
        _ => throw new ArgumentException($"Unknown statement {statement.GetType().Name}.", nameof(statement)),
    };

    private static string AttributeValues(IEnumerable<EqlAttributeValue> attributes) =>
        string.Concat(attributes.Select(a => $"<EntityAttribute name=\"{Attr(a.Name)}\" value=\"{Attr(a.Value)}\"/>"));

    private static string LinkManipulation(EqlStatement statement) => statement switch
    {
        EqlCreateLink create => Wrap("CreateLink", LinkTypeName(create.LinkType) + LinkEnds(create.From, create.To)),
        EqlDeleteLink delete => Wrap("DeleteLink", LinkTypeName(delete.LinkType) + LinkEnds(delete.From, delete.To)),
        EqlUpdateLink update => Wrap("UpdateLink", LinkTypeName(update.LinkType) + $"<OldLinkFrom>{Text(update.From)}</OldLinkFrom><OldLinkTo>{Text(update.To)}</OldLinkTo><NewLinkFrom>{Text(update.NewFrom)}</NewLinkFrom><NewLinkTo>{Text(update.NewTo)}</NewLinkTo><NewLinkName>{Text(update.NewName)}</NewLinkName>"),
        _ => throw new ArgumentException($"Unknown statement {statement.GetType().Name}.", nameof(statement)),
    };

    private static string LinkEnds(string from, string to) => $"<LinkFrom>{Text(from)}</LinkFrom><LinkTo>{Text(to)}</LinkTo>";

    // ----- queries -----

    private static string Queries(EqlSearch search)
    {
        var builder = new StringBuilder();
        foreach (var query in search.Queries)
        {
            builder.Append(query.QueryAs is null ? "<SearchQuery>" : $"<SearchQuery queryAs = \"%{Attr(query.QueryAs)}\">");
            builder.Append(query switch
            {
                EqlTabularQuery tabular => Tabular(tabular),
                EqlNetworkQuery network => Network(network),
                _ => throw new ArgumentException($"Unknown query {query.GetType().Name}.", nameof(search)),
            });
            builder.Append("</SearchQuery>");
        }

        return builder.ToString();
    }

    private static string Tabular(EqlTabularQuery query)
    {
        var select = query.SelectAll
            ? "<Select><EntityAttributes><EntityAttribute><AttributeName>*</AttributeName></EntityAttribute></EntityAttributes></Select>"
            : Wrap("Select", Wrap("EntityAttributes", string.Concat(query.Attributes.Select(SelectedAttribute))));
        return $"{select}<From>{EntityTypeName(query.EntityType)}</From>{Where(query.Where)}";
    }

    private static string SelectedAttribute(EqlSelectedColumn attribute)
    {
        var parts = (attribute.Namespace is null ? string.Empty : $"<NameSpace>{Text(attribute.Namespace)}</NameSpace>")
            + (attribute.Alias is null ? string.Empty : $"<Alias>{Text(attribute.Alias)}</Alias>")
            + $"<AttributeName>{Text(attribute.Name)}</AttributeName>";
        return Wrap("EntityAttribute", parts);
    }

    private static string Network(EqlNetworkQuery query)
    {
        var entities = string.Concat(query.EntityTypes.Select(e => Wrap("EntityType", EntityTypeName(e.EntityType) + (e.Alias is null ? string.Empty : $"<Alias>{Text(e.Alias)}</Alias>"))));
        return $"<SearchNamespace>{Text(query.Namespace)}</SearchNamespace><Select>Network</Select><From>{entities}</From>{Where(query.Where)}";
    }

    private static string Where(EqlWhere? where)
    {
        if (where is null)
        {
            return string.Empty;
        }

        var criteria = where.All ? "1" : Wrap("Filters", string.Concat(where.Filters.Select(Filter)));
        var links = where.Links.Count > 0 ? Wrap("Links", string.Concat(where.Links.Select(Link))) : string.Empty;
        return Wrap("Where", criteria + links);
    }

    private static string Link(EqlNetworkLink link) => link.Kind == EqlLinkKind.Elastic
        ? $"<ElasticLink><LinkFrom>{Text(link.From)}</LinkFrom><LinkTo>{Text(link.To)}</LinkTo><MaxHops>{link.MaxHops}</MaxHops></ElasticLink>"
        : $"<FixedLink><LinkFrom>{Text(link.From)}</LinkFrom><LinkName>{Text(link.LinkName ?? string.Empty)}</LinkName><LinkTo>{Text(link.To)}</LinkTo><Directionality>{(link.Kind == EqlLinkKind.Directional ? "Directional" : "Non_Directional")}</Directionality></FixedLink>";

    private static string Filter(EqlFilter filter)
    {
        var prefix = (filter.Alias is null ? string.Empty : $"<Alias>{Text(filter.Alias)}</Alias>") + $"<AttributeName>{Text(filter.Attribute)}</AttributeName>";
        switch (filter.Operator)
        {
            case EqlOperator.Between:
                return Wrap("Filter", prefix + $"<Operator>BETWEEN</Operator><Values><AttributeValue>\"{Text(filter.Values[0])}\"</AttributeValue><AttributeValue>\"{Text(filter.Values[1])}\"</AttributeValue></Values>");
            case EqlOperator.In:
                var values = string.Concat(filter.Values.Select(v => string.Create(CultureInfo.InvariantCulture, $"<Value>\"{Text(v)}\"</Value>")));
                return Wrap("Filter", prefix + (filter.Negated ? "<Not>NOT</Not> " : string.Empty) + $"<Operator>IN</Operator><Values>{values}</Values>");
            default:
                var op = filter.Operator switch
                {
                    EqlOperator.Equality => "EQUALITY",
                    EqlOperator.GreaterThan => "GREATERTHAN",
                    EqlOperator.LessThan => "LESSTHAN",
                    EqlOperator.Like => "LIKE",
                    _ => "SOUNDSLIKE",
                };
                return Wrap("Filter", prefix + $"<Operator>{(filter.Negated ? "NOT " : string.Empty)}{op}</Operator><AttributeValue>{Text(filter.Values[0])}</AttributeValue>");
        }
    }
}
