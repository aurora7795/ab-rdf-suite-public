using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Sparql;
using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>
/// Turns EQL syntax trees into the model objects that the Ariadne services take. This is the direct counterpart of
/// <see cref="AriadneXmlReader"/>, which reads the same objects from XML; it follows that reader rule for rule (trimming, quotes,
/// namespaces), so a statement gives the same model, and so the same SPARQL, by either path.
/// </summary>
internal sealed class EqlModelBuilder(string defaultNamespace)
{
    private readonly string _defaultNamespace = defaultNamespace;

    public (string Namespace, string Name) TypeRef(string text) => AriadneXmlReader.Split(text.Trim(), _defaultNamespace);

    /// <summary>The attribute a <c>DESCRIBE ATTRIBUTE</c> statement names: a bare name is looked up in the default namespace, or in the legacy placeholder namespace when there is none.</summary>
    /// <param name="text">The name or IRI as written.</param>
    /// <returns>The namespace and local name.</returns>
    public (string Namespace, string Name) AttributeRef(string text) =>
        AriadneXmlReader.Split(text.Trim(), _defaultNamespace.Length > 0 ? _defaultNamespace : AriadneXmlReader.LegacyDescribeNamespace);

    public AriadneEntityType CreateEntityType(EqlCreateEntityType statement)
    {
        var (ns, name) = TypeRef(statement.Name);
        var entityType = new AriadneEntityType(ns, name);
        var parent = statement.SubClassOf?.Trim() ?? string.Empty;
        if (parent.Length > 0)
        {
            entityType.IsSubclassOf = parent;
        }

        foreach (var attribute in statement.Attributes)
        {
            entityType.EntAttributes.Add(AttributeType(attribute, ns));
        }

        return entityType;
    }

    public AriadneEntityType AlterEntityType(EqlAlterEntityType statement)
    {
        var (ns, name) = TypeRef(statement.Name);
        var entityType = new AriadneEntityType(ns, name);
        var newName = statement.Changes.OfType<EqlRenameEntityType>().Select(r => r.NewName.Trim()).FirstOrDefault() ?? string.Empty;
        if (newName.Length > 0)
        {
            entityType.EntityTypeNewName = newName;
        }

        foreach (var change in statement.Changes)
        {
            switch (change)
            {
                case EqlAddAttributes add:
                    foreach (var attribute in add.Attributes)
                    {
                        entityType.EntAttribsToAdd.Add(AttributeType(attribute, ns));
                    }

                    break;
                case EqlDropAttributes drop:
                    foreach (var attribute in drop.Attributes)
                    {
                        entityType.EntAttribsToRemove.Add(AttributeType(attribute, ns));
                    }

                    break;
                case EqlModifyAttributes modify:
                    foreach (var modification in modify.Modifications)
                    {
                        entityType.EntAttribsToModify.Add(modification switch
                        {
                            EqlRenameAttributeType rename => new AriadneAttributeType { AttributeNamespace = ns, AttributeName = rename.OldName, AttributeNewName = rename.NewName, DataType = string.Empty },
                            EqlChangeAttributeDataType retype => new AriadneAttributeType { AttributeNamespace = ns, AttributeName = retype.Name, DataType = retype.DataType },
                            _ => throw new ArgumentException($"Unknown modification {modification.GetType().Name}.", nameof(statement)),
                        });
                    }

                    break;
            }
        }

        return entityType;
    }

    public AriadneLinkType CreateLinkType(EqlCreateLinkType statement)
    {
        var (ns, name) = TypeRef(statement.Name);

        // As in the XML reader, SubPropertyOf is parsed but not used.
        var linkType = new AriadneLinkType { LinkTypeNamespace = ns, LinkTypeName = name, IsUniDirectional = statement.Directional };
        linkType.Domains.Add(ToUri(statement.From, ns));
        linkType.Ranges.Add(ToUri(statement.To, ns));
        return linkType;
    }

    public AriadneLinkType AlterLinkType(EqlAlterLinkType statement)
    {
        var (ns, name) = TypeRef(statement.Name);
        var linkType = new AriadneLinkType { LinkTypeNamespace = ns, LinkTypeOriginalName = name, LinkTypeName = name };
        var newName = statement.Changes.OfType<EqlRenameLinkType>().Select(r => r.NewName.Trim()).FirstOrDefault() ?? string.Empty;
        if (newName.Length > 0)
        {
            linkType.LinkTypeName = newName;
        }

        var direction = statement.Changes.OfType<EqlModifyDirectionality>().FirstOrDefault();
        if (direction is not null)
        {
            // As in the XML reader, which sets the flag to "not directional" and so reads DIRECTIONAL as false.
            linkType.ChangeDirectionality = true;
            linkType.IsUniDirectional = !direction.Directional;
        }

        foreach (var item in statement.Changes.OfType<EqlAmendDomainRange>().SelectMany(a => a.Items))
        {
            var target = item.Action switch
            {
                EqlDomainRangeAction.AddDomain => linkType.DomainsToAdd,
                EqlDomainRangeAction.DropDomain => linkType.DomainsToRemove,
                EqlDomainRangeAction.AddRange => linkType.RangesToAdd,
                _ => linkType.RangesToRemove,
            };
            target.Add(ToUri(item.EntityType, ns));
        }

        return linkType;
    }

    public AriadneLink Link(string linkType, string from, string to)
    {
        var (ns, name) = TypeRef(linkType);
        var (fromNs, fromUid) = AriadneXmlReader.Split(from.Trim(), ns);
        var (toNs, toUid) = AriadneXmlReader.Split(to.Trim(), ns);
        return new AriadneLink(fromNs, fromUid, toNs, toUid, ns, name);
    }

    /// <summary>Builds the search that finds the entities a DELETE ENTITY or UPDATE ENTITY statement acts on.</summary>
    public SimpleSearchQuery EntitySearch(string entityType, EqlWhere? where)
    {
        var result = new SimpleSearchQuery();
        var (ns, name) = TypeRef(entityType);
        result.EntityTypes.Add(new AriadneEntityType(ns, name));
        foreach (var filter in where?.Filters ?? [])
        {
            var holder = new AriadneSearchEntity();
            holder.Attributes.Add(Filter(filter));
            result.AndFilters.Add(holder);
        }

        return result;
    }

    public SimpleSearchQuery SimpleSearch(EqlTabularQuery query)
    {
        var result = new SimpleSearchQuery { QueryAs = query.QueryAs is null ? null : "%" + query.QueryAs };
        var (ns, name) = TypeRef(query.EntityType);
        result.EntityTypes.Add(new AriadneEntityType(ns, name));
        var selectNamespace = result.EntityTypes[0].EntityNamespace;
        if (query.SelectAll)
        {
            result.Attributes.Add(new AriadneEntityAttribute(true));
        }

        foreach (var column in query.Attributes)
        {
            var columnName = column.Name.Trim();
            AriadneEntityAttribute selected;
            if (columnName == "*")
            {
                selected = new AriadneEntityAttribute(true);
            }
            else if (RdfNames.IsAbsoluteIri(columnName))
            {
                selected = new AriadneEntityAttribute(RdfNames.SplitIri(columnName).Namespace, columnName, null);
            }
            else
            {
                selected = new AriadneEntityAttribute(selectNamespace, columnName, null);
            }

            var alias = column.Alias?.Trim() ?? string.Empty;
            selected.Alias = alias.Length > 0 ? alias : null;
            result.Attributes.Add(selected);
        }

        foreach (var filter in query.Where?.Filters ?? [])
        {
            var holder = new AriadneSearchEntity();
            holder.Attributes.Add(Filter(filter));
            result.AndFilters.Add(holder);
        }

        return result;
    }

    public NetworkSearchSpec NetworkSearch(EqlNetworkQuery query, out string searchNamespace)
    {
        searchNamespace = AriadneXmlReader.NormalizeNamespace(query.Namespace.Trim());
        var spec = new NetworkSearchSpec();
        foreach (var entity in query.EntityTypes)
        {
            var (ns, name) = TypeRef(entity.EntityType);
            spec.EntityTypes.Add(new NetworkEntitySpec(ns, name, entity.Alias?.Trim() ?? string.Empty));
        }

        foreach (var filter in query.Where?.Filters ?? [])
        {
            spec.Filters.Add(new NetworkFilterSpec(filter.Alias?.Trim() ?? string.Empty, Filter(filter)));
        }

        // Fixed links are added before elastic ones, as the XML reader does.
        foreach (var link in query.Where?.Links ?? [])
        {
            if (link.Kind != EqlLinkKind.Elastic)
            {
                spec.FixedLinks.Add(new NetworkFixedLinkSpec(link.From.Trim(), link.To.Trim(), link.LinkName?.Trim() ?? string.Empty, link.Kind == EqlLinkKind.Directional ? "Directional" : "Non_Directional"));
            }
        }

        foreach (var link in query.Where?.Links ?? [])
        {
            if (link.Kind == EqlLinkKind.Elastic)
            {
                spec.ElasticLinks.Add(new NetworkElasticLinkSpec(link.From.Trim(), link.To.Trim(), link.MaxHops?.Trim() ?? string.Empty));
            }
        }

        return spec;
    }

    private static AriadneSearchAttribute Filter(EqlFilter filter)
    {
        var name = filter.Attribute.Trim();
        switch (filter.Operator)
        {
            case EqlOperator.Between:
                // The XML form wraps these in double quotes before they are cleaned, so do the same.
                return AriadneXmlReader.BuildFilter(name, "BETWEEN", false, null, filter.Values.Select(v => AriadneXmlReader.Clean("\"" + v + "\"") ?? string.Empty).ToList());
            case EqlOperator.In:
                return AriadneXmlReader.BuildFilter(name, "IN", filter.Negated, null, filter.Values.Select(v => AriadneXmlReader.Clean("\"" + v + "\"") ?? string.Empty).ToList());
            default:
                var token = filter.Operator switch
                {
                    EqlOperator.Equality => "EQUALITY",
                    EqlOperator.GreaterThan => "GREATERTHAN",
                    EqlOperator.LessThan => "LESSTHAN",
                    EqlOperator.Like => "LIKE",
                    _ => "SOUNDSLIKE",
                };
                return AriadneXmlReader.BuildFilter(name, token, filter.Negated, AriadneXmlReader.Clean(filter.Values[0]), []);
        }
    }

    private static AriadneAttributeType AttributeType(EqlAttributeDefinition attribute, string entityNamespace)
    {
        var (ns, local) = AriadneXmlReader.Split(attribute.Name, entityNamespace);
        return new AriadneAttributeType { AttributeNamespace = ns, AttributeName = local, DataType = attribute.DataType };
    }

    private static SemanticUri ToUri(string text, string defaultNamespace)
    {
        var (ns, name) = AriadneXmlReader.Split(text, defaultNamespace);
        return new SemanticUri(ns, name);
    }
}
