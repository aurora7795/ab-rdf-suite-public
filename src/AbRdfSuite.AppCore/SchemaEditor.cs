using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Ariadne.Model;

namespace AbRdfSuite.AppCore;

/// <summary>An attribute of an entity type as the editor shows it.</summary>
/// <param name="Name">The attribute name.</param>
/// <param name="DataType">The XSD local name, for example <c>string</c> or <c>dateTime</c>.</param>
public sealed record AttributeInfo(string Name, string DataType);

/// <summary>An entity type as the editor shows it.</summary>
/// <param name="Namespace">The namespace IRI.</param>
/// <param name="Name">The local name.</param>
/// <param name="Parent">The parent type's local name, or empty.</param>
/// <param name="Attributes">The attributes.</param>
public sealed record EntityTypeInfo(string Namespace, string Name, string Parent, IReadOnlyList<AttributeInfo> Attributes);

/// <summary>A link type as the editor shows it.</summary>
/// <param name="Namespace">The namespace IRI.</param>
/// <param name="Name">The local name.</param>
/// <param name="IsDirectional">Whether the link has a direction.</param>
/// <param name="Domains">The local names of the types a link may start at.</param>
/// <param name="Ranges">The local names of the types a link may end at.</param>
public sealed record LinkTypeInfo(string Namespace, string Name, bool IsDirectional, IReadOnlyList<string> Domains, IReadOnlyList<string> Ranges);

/// <summary>Everything the editor lists.</summary>
/// <param name="EntityTypes">The entity types, sorted by name.</param>
/// <param name="LinkTypes">The link types, sorted by name.</param>
public sealed record SchemaSnapshot(IReadOnlyList<EntityTypeInfo> EntityTypes, IReadOnlyList<LinkTypeInfo> LinkTypes);

/// <summary>An attribute row being edited. <see cref="OriginalName"/> is empty for a new attribute.</summary>
/// <param name="OriginalName">The name the attribute has in the store, or empty.</param>
/// <param name="Name">The name to give it.</param>
/// <param name="DataType">The data type to give it.</param>
public sealed record AttributeDraft(string OriginalName, string Name, string DataType);

/// <summary>
/// Creates, changes, deletes and lists entity types and link types through the Ariadne DDL and describe services. It
/// holds no UI types. Failures surface as Ariadne exceptions, whose messages are fit to show.
/// </summary>
public sealed class SchemaEditor
{
    /// <summary>The data types the editor offers, as XSD local names.</summary>
    public static readonly IReadOnlyList<string> DataTypes = ["string", "integer", "decimal", "float", "double", "boolean", "dateTime"];

    private readonly IStoreConnector connector;
    private readonly DdlService ddl;
    private readonly DescribeService describe;
    private readonly string defaultNamespace;

    /// <summary>Gets the store the editor works on, for exporting type data.</summary>
    public IStoreConnector Connector => connector;

    /// <summary>Initializes a new instance of the <see cref="SchemaEditor"/> class.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="defaultNamespace">The namespace for new types. Must be an absolute IRI ending in <c>/</c> or <c>#</c>.</param>
    public SchemaEditor(IStoreConnector connector, string defaultNamespace)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultNamespace);
        this.connector = connector;
        ddl = new DdlService(connector);
        describe = new DescribeService(connector);
        this.defaultNamespace = defaultNamespace;
    }

    /// <summary>Reads every entity type and link type.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The snapshot.</returns>
    public async Task<SchemaSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        var entityTypes = new List<EntityTypeInfo>();
        foreach (var uri in (await describe.ListEntityTypesAsync(cancellationToken).ConfigureAwait(false)).OrderBy(u => u.FullUri, StringComparer.Ordinal))
        {
            var type = await describe.GetEntityTypeAsync(uri.UriNamespace, uri.UriIdentifier, cancellationToken).ConfigureAwait(false);
            var parent = string.Equals(type.IsSubclassOf, "Thing", StringComparison.Ordinal) ? string.Empty : type.IsSubclassOf ?? string.Empty;
            entityTypes.Add(new EntityTypeInfo(
                uri.UriNamespace,
                uri.UriIdentifier,
                parent,
                [.. type.EntAttributes.Select(a => new AttributeInfo(a.AttributeName, a.DataType))]));
        }

        var linkTypes = new List<LinkTypeInfo>();
        foreach (var uri in (await describe.ListLinkTypesAsync(cancellationToken).ConfigureAwait(false)).OrderBy(u => u.FullUri, StringComparer.Ordinal))
        {
            var type = await describe.GetLinkTypeAsync(uri.UriNamespace, uri.UriIdentifier, cancellationToken).ConfigureAwait(false);
            linkTypes.Add(new LinkTypeInfo(
                uri.UriNamespace,
                uri.UriIdentifier,
                !type.IsUniDirectional,
                [.. type.Domains.Select(d => d.UriIdentifier)],
                [.. type.Ranges.Select(r => r.UriIdentifier)]));
        }

        return new SchemaSnapshot(entityTypes, linkTypes);
    }

    /// <summary>Creates an entity type in the default namespace.</summary>
    /// <param name="name">The type name.</param>
    /// <param name="parent">The parent type's name, or empty for none.</param>
    /// <param name="attributes">The attributes; names must be unique.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the change.</returns>
    public async Task CreateEntityTypeAsync(string name, string parent, IEnumerable<AttributeDraft> attributes, CancellationToken cancellationToken = default)
    {
        var type = new AriadneEntityType(defaultNamespace, RequireName(name)) { IsSubclassOf = string.IsNullOrWhiteSpace(parent) ? null : parent.Trim() };
        foreach (var attribute in Checked(attributes))
        {
            type.EntAttributes.Add(new AriadneAttributeType { AttributeNamespace = defaultNamespace, AttributeName = attribute.Name, DataType = attribute.DataType });
        }

        await ddl.EntityTypes.AddAsync(type, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Changes an existing entity type: renames it, and adds, removes, renames and retypes attributes.</summary>
    /// <param name="original">The type as loaded.</param>
    /// <param name="newName">The name to give it; the same name keeps it.</param>
    /// <param name="attributes">All attributes as they should be afterwards. Rows with an original name that are missing are removed.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the changes.</returns>
    public async Task AlterEntityTypeAsync(EntityTypeInfo original, string newName, IEnumerable<AttributeDraft> attributes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        var rows = Checked(attributes);
        var type = new AriadneEntityType(original.Namespace, original.Name);
        if (!string.Equals(RequireName(newName), original.Name, StringComparison.Ordinal))
        {
            type.EntityTypeNewName = newName.Trim();
        }

        foreach (var row in rows.Where(r => r.OriginalName.Length == 0))
        {
            type.EntAttribsToAdd.Add(new AriadneAttributeType { AttributeNamespace = original.Namespace, AttributeName = row.Name, DataType = row.DataType });
        }

        foreach (var gone in original.Attributes.Where(a => rows.All(r => r.OriginalName != a.Name)))
        {
            type.EntAttribsToRemove.Add(new AriadneAttributeType { AttributeNamespace = original.Namespace, AttributeName = gone.Name });
        }

        foreach (var row in rows.Where(r => r.OriginalName.Length > 0))
        {
            var before = original.Attributes.FirstOrDefault(a => a.Name == row.OriginalName);
            if (before is null)
            {
                continue;
            }

            var renamed = row.Name != before.Name;
            var retyped = !string.Equals(row.DataType, before.DataType, StringComparison.Ordinal);
            if (renamed || retyped)
            {
                type.EntAttribsToModify.Add(new AriadneAttributeType
                {
                    AttributeNamespace = original.Namespace,
                    AttributeName = before.Name,
                    AttributeNewName = renamed ? row.Name : null,
                    DataType = retyped ? row.DataType : string.Empty,
                });
            }
        }

        await ddl.EntityTypes.AlterAsync(type, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes an entity type.</summary>
    /// <param name="type">The type to delete.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the change.</returns>
    public Task DeleteEntityTypeAsync(EntityTypeInfo type, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        return ddl.EntityTypes.DeleteAsync(type.Namespace, type.Name, cancellationToken);
    }

    /// <summary>Counts the entities of a type and the links from or to them.</summary>
    /// <param name="type">The type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The two counts.</returns>
    public Task<(int Entities, int Links)> CountEntityTypeUsageAsync(EntityTypeInfo type, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        return ddl.EntityTypes.CountUsageAsync(type.Namespace, type.Name, cancellationToken);
    }

    /// <summary>Counts the links of a type.</summary>
    /// <param name="type">The type.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The number of links.</returns>
    public Task<int> CountLinkTypeUsageAsync(LinkTypeInfo type, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        return ddl.LinkTypes.CountLinksAsync(type.Namespace, type.Name, cancellationToken);
    }

    /// <summary>Creates a link type in the default namespace.</summary>
    /// <param name="name">The type name.</param>
    /// <param name="isDirectional">Whether links have a direction.</param>
    /// <param name="domains">Entity type names a link may start at.</param>
    /// <param name="ranges">Entity type names a link may end at.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the change.</returns>
    public Task CreateLinkTypeAsync(string name, bool isDirectional, IEnumerable<string> domains, IEnumerable<string> ranges, CancellationToken cancellationToken = default)
    {
        var type = new AriadneLinkType { LinkTypeNamespace = defaultNamespace, LinkTypeName = RequireName(name), IsUniDirectional = !isDirectional };
        foreach (var domain in Names(domains))
        {
            type.Domains.Add(new SemanticUri(defaultNamespace, domain));
        }

        foreach (var range in Names(ranges))
        {
            type.Ranges.Add(new SemanticUri(defaultNamespace, range));
        }

        return ddl.LinkTypes.AddAsync(type, cancellationToken);
    }

    /// <summary>Changes an existing link type: renames it, changes its direction, and changes its domains and ranges.</summary>
    /// <param name="original">The type as loaded.</param>
    /// <param name="newName">The name to give it.</param>
    /// <param name="isDirectional">Whether links should have a direction.</param>
    /// <param name="domains">The domains as they should be afterwards.</param>
    /// <param name="ranges">The ranges as they should be afterwards.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the changes.</returns>
    public Task AlterLinkTypeAsync(LinkTypeInfo original, string newName, bool isDirectional, IEnumerable<string> domains, IEnumerable<string> ranges, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        var type = new AriadneLinkType
        {
            LinkTypeNamespace = original.Namespace,
            LinkTypeName = RequireName(newName),
            LinkTypeOriginalName = original.Name,
            IsUniDirectional = !isDirectional,
            ChangeDirectionality = isDirectional != original.IsDirectional,
        };
        var wantedDomains = Names(domains);
        var wantedRanges = Names(ranges);
        foreach (var domain in wantedDomains.Except(original.Domains, StringComparer.Ordinal))
        {
            type.DomainsToAdd.Add(new SemanticUri(original.Namespace, domain));
        }

        foreach (var domain in original.Domains.Except(wantedDomains, StringComparer.Ordinal))
        {
            type.DomainsToRemove.Add(new SemanticUri(original.Namespace, domain));
        }

        foreach (var range in wantedRanges.Except(original.Ranges, StringComparer.Ordinal))
        {
            type.RangesToAdd.Add(new SemanticUri(original.Namespace, range));
        }

        foreach (var range in original.Ranges.Except(wantedRanges, StringComparer.Ordinal))
        {
            type.RangesToRemove.Add(new SemanticUri(original.Namespace, range));
        }

        return ddl.LinkTypes.AlterAsync(type, cancellationToken);
    }

    /// <summary>Deletes a link type.</summary>
    /// <param name="type">The type to delete.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the store has applied the change.</returns>
    public Task DeleteLinkTypeAsync(LinkTypeInfo type, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        return ddl.LinkTypes.DeleteAsync(type.Namespace, type.Name, cancellationToken);
    }

    private static string RequireName(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || !char.IsAsciiLetter(trimmed[0]) || !trimmed.All(char.IsAsciiLetterOrDigit))
        {
            throw new FormatException("A name must start with a letter and contain only letters and digits.");
        }

        return trimmed;
    }

    private static List<string> Names(IEnumerable<string> names) =>
        [.. names.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];

    private static List<AttributeDraft> Checked(IEnumerable<AttributeDraft> attributes)
    {
        var rows = attributes.Select(a => a with { Name = RequireName(a.Name) }).ToList();
        var duplicate = rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new FormatException($"The attribute name {duplicate.Key} is used twice.");
        }

        var bad = rows.FirstOrDefault(r => !DataTypes.Contains(r.DataType, StringComparer.Ordinal));
        return bad is not null ? throw new FormatException($"The data type '{bad.DataType}' of {bad.Name} is not one of: {string.Join(", ", DataTypes)}.") : rows;
    }
}
