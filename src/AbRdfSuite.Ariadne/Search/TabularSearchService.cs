using System.Globalization;
using System.Text;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Describe;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.Search;

/// <summary>
/// Runs tabular searches: one row per entity, one column per selected attribute. Port of the legacy <c>AriadneTabularSearchEngine</c>.
/// </summary>
/// <remarks>
/// Differences from the legacy engine: every value is escaped through <see cref="SparqlTerms"/> (filter values were concatenated into the query);
/// comparisons use the attribute type's data type; <c>NOT IN</c> means "none of" (the legacy chain of <c>!=</c> joined with <c>||</c> was always true);
/// <c>NOTLIKE</c> is applied (the legacy engine ignored it); each entity type keeps its own namespace; and a full-IRI attribute is selected under its local name.
/// Or-filters are not evaluated, as in the legacy engine.
/// </remarks>
public sealed class TabularSearchService
{
    private const string UidVariable = "UID";

    private readonly IStoreConnector _connector;
    private readonly DdlService _schema;

    /// <summary>Initializes a new instance of the <see cref="TabularSearchService"/> class.</summary>
    /// <param name="connector">The store to search.</param>
    public TabularSearchService(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _connector = connector;
        _schema = new DdlService(connector);
    }

    /// <summary>Builds the SPARQL SELECT for a search without running it.</summary>
    /// <param name="query">The search.</param>
    /// <param name="cancellationToken">Cancels the schema lookups.</param>
    /// <returns>The query text.</returns>
    /// <exception cref="ArgumentException">The search names no entity type.</exception>
    /// <exception cref="AriadneGeneralException">An attribute alias does not name an entity type of the search, or a short attribute name is unknown or ambiguous.</exception>
    /// <exception cref="AriadneRecordMissingException">A wildcard is used on an entity type without attribute types.</exception>
    public async Task<string> BuildQueryAsync(SimpleSearchQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.EntityTypes.Count == 0)
        {
            throw new ArgumentException("A search needs at least one entity type.", nameof(query));
        }

        foreach (var entityType in query.EntityTypes)
        {
            await RequireEntityTypeAsync(entityType, cancellationToken).ConfigureAwait(false);
        }

        var rdfType = SparqlTerms.Iri(SchemaVocabulary.RdfType);
        var select = new List<string>();
        var required = new StringBuilder();
        var optional = new StringBuilder();
        var bound = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entityType in query.EntityTypes)
        {
            required.Append(CultureInfo.InvariantCulture, $"?{UidVariable} {rdfType} {SparqlTerms.Iri(entityType.EntityNamespace + entityType.EntityName)} . ");
        }

        if (query.Attributes.Count == 0)
        {
            select.Add(UidVariable);
        }

        foreach (var attribute in query.Attributes)
        {
            var scope = ResolveScope(query, attribute.Alias);
            if (attribute.UsedForWildcardSearch)
            {
                AddOnce(select, UidVariable);
                foreach (var entityType in scope)
                {
                    var attributes = await _schema.AttributeTypes.GetForEntityTypeAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false);
                    if (attributes.Count == 0)
                    {
                        throw new AriadneRecordMissingException("Tabular Search", entityType.EntityName, string.Empty);
                    }

                    foreach (var attributeType in attributes.OrderBy(a => a.AttributeNamespace + a.AttributeName, StringComparer.Ordinal))
                    {
                        var variable = Sanitize((attribute.Alias ?? entityType.EntityName) + "__" + attributeType.AttributeName);
                        AddOnce(select, variable);
                        if (bound.Add(variable))
                        {
                            optional.Append(CultureInfo.InvariantCulture, $"OPTIONAL {{ ?{UidVariable} {SparqlTerms.Iri(attributeType.AttributeNamespace + attributeType.AttributeName)} ?{variable} }} ");
                        }
                    }
                }

                continue;
            }

            if (attribute.AttributeName == UidVariable)
            {
                AddOnce(select, UidVariable);
                continue;
            }

            var resolved = await ResolveAttributeAsync(scope[0], attribute.AttributeName, cancellationToken).ConfigureAwait(false);
            AddOnce(select, resolved.Variable);
            if (bound.Add(resolved.Variable))
            {
                if (RdfNames.IsAbsoluteIri(attribute.AttributeName))
                {
                    required.Append(CultureInfo.InvariantCulture, $"?{UidVariable} {SparqlTerms.Iri(resolved.Iri)} ?{resolved.Variable} . ");
                }
                else
                {
                    optional.Append(CultureInfo.InvariantCulture, $"OPTIONAL {{ ?{UidVariable} {SparqlTerms.Iri(resolved.Iri)} ?{resolved.Variable} . }} ");
                }
            }
        }

        var filters = new StringBuilder();
        foreach (var searchEntity in query.AndFilters)
        {
            foreach (var condition in searchEntity.Attributes)
            {
                await AppendConditionAsync(query, condition, bound, required, filters, cancellationToken).ConfigureAwait(false);
            }
        }

        var pattern = required.ToString() + optional + filters;
        return $"SELECT {string.Join(' ', select.Select(v => "?" + v))} WHERE {{ {DdlContext.Anywhere(pattern)} }}";
    }

    /// <summary>Says which type is unknown, because the later "no such attribute" message does not (#159). A type that is not declared but has instances is allowed.</summary>
    private async Task RequireEntityTypeAsync(AriadneEntityType entityType, CancellationToken cancellationToken)
    {
        if (await _schema.EntityTypes.ExistsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false)
            || (await _schema.EntityTypes.GetUidsAsync(entityType.EntityNamespace, entityType.EntityName, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return;
        }

        var known = (await new DescribeService(_connector).ListEntityTypesAsync(cancellationToken).ConfigureAwait(false))
            .Where(t => t.UriNamespace == entityType.EntityNamespace)
            .Select(t => t.UriIdentifier)
            .ToList();
        var other = known.FirstOrDefault(name => name.Equals(entityType.EntityName, StringComparison.OrdinalIgnoreCase));
        var hint = other is not null
            ? $" Type names are case-sensitive: did you mean '{other}'?"
            : known.Count > 0 ? " Known types: " + string.Join(", ", known) + "." : string.Empty;
        throw new AriadneGeneralException($"Entity type '{entityType.EntityName}' does not exist.{hint}");
    }

    /// <summary>Runs a tabular search.</summary>
    /// <param name="query">The search.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>One row per matching entity. Columns follow the select list; <c>UID</c> holds the entity IRI.</returns>
    /// <exception cref="ArgumentException">The search names no entity type.</exception>
    /// <exception cref="AriadneGeneralException">An attribute alias does not name an entity type of the search, or a short attribute name is unknown or ambiguous.</exception>
    public async Task<QueryResult> ExecuteAsync(SimpleSearchQuery query, CancellationToken cancellationToken = default)
    {
        var sparql = await BuildQueryAsync(query, cancellationToken).ConfigureAwait(false);
        return await _connector.QueryAsync(sparql, cancellationToken).ConfigureAwait(false);
    }

    private static void AddOnce(List<string> list, string item)
    {
        if (!list.Contains(item, StringComparer.Ordinal))
        {
            list.Add(item);
        }
    }

    private static string Sanitize(string name)
    {
        var chars = name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
        return chars.Length > 0 && char.IsAsciiDigit(chars[0]) ? "_" + new string(chars) : new string(chars);
    }

    private static List<AriadneEntityType> ResolveScope(SimpleSearchQuery query, string? alias)
    {
        if (alias is null)
        {
            return [.. query.EntityTypes];
        }

        var match = query.EntityTypes.Where(t => t.EntityAlias == alias || t.EntityName == alias).ToList();
        return match.Count > 0
            ? match
            : throw new AriadneGeneralException($"attribute alias {alias} does not exist in from part of query");
    }

    private async Task<(string Iri, string Variable, string? DataType)> ResolveAttributeAsync(AriadneEntityType entityType, string attributeName, CancellationToken cancellationToken)
    {
        string ns;
        string local;
        if (RdfNames.IsAbsoluteIri(attributeName))
        {
            (ns, local) = RdfNames.SplitIri(attributeName);
        }
        else
        {
            local = attributeName;
            ns = await _schema.AttributeTypes.GetNamespaceInEntityTypeAsync(entityType.EntityNamespace, entityType.EntityName, attributeName, cancellationToken).ConfigureAwait(false);
        }

        var dataType = await _schema.AttributeTypes.GetDataTypeAsync(ns, local, cancellationToken).ConfigureAwait(false);
        return (ns + local, Sanitize(local), dataType);
    }

    private async Task AppendConditionAsync(
        SimpleSearchQuery query,
        AriadneSearchAttribute condition,
        HashSet<string> bound,
        StringBuilder required,
        StringBuilder filters,
        CancellationToken cancellationToken)
    {
        if (condition.AttributeName == UidVariable)
        {
            if (condition.AttributeOperator != AriadneOperator.Equality)
            {
                throw new AriadneGeneralException("UID can only be compared with equality.");
            }

            var entityType = query.EntityTypes[0];
            filters.Append(CultureInfo.InvariantCulture, $"FILTER (?{UidVariable} = {SparqlTerms.Iri(DdlContext.Resolve(entityType.EntityNamespace, condition.AttributeValue ?? string.Empty))}) . ");
            return;
        }

        var (iri, variable, dataType) = await ResolveAttributeAsync(query.EntityTypes[0], condition.AttributeName, cancellationToken).ConfigureAwait(false);
        string Value(string? text) => dataType is null
            ? SparqlTerms.Literal(text ?? string.Empty)
            : SparqlTerms.TypedLiteral(text ?? string.Empty, SchemaVocabulary.XsdNamespace + dataType);

        if (condition.AttributeOperator == AriadneOperator.Equality)
        {
            required.Append(CultureInfo.InvariantCulture, $"?{UidVariable} {SparqlTerms.Iri(iri)} {Value(condition.AttributeValue)} . ");
            return;
        }

        if (bound.Add(variable))
        {
            required.Append(CultureInfo.InvariantCulture, $"?{UidVariable} {SparqlTerms.Iri(iri)} ?{variable} . ");
        }

        var v = "?" + variable;
        switch (condition.AttributeOperator)
        {
            case AriadneOperator.NotEquality:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} != {Value(condition.AttributeValue)}) . ");
                break;
            case AriadneOperator.GreaterThan:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} > {Value(condition.AttributeValue)}) . ");
                break;
            case AriadneOperator.GreaterThanOrEqualTo:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} >= {Value(condition.AttributeValue)}) . ");
                break;
            case AriadneOperator.LessThan:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} < {Value(condition.AttributeValue)}) . ");
                break;
            case AriadneOperator.LessThanOrEqualTo:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} <= {Value(condition.AttributeValue)}) . ");
                break;
            case AriadneOperator.Like:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER regex(str({v}), {SparqlTerms.Literal(condition.AttributeValue ?? string.Empty)}, \"i\") . ");
                break;
            case AriadneOperator.NotLike:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER (!regex(str({v}), {SparqlTerms.Literal(condition.AttributeValue ?? string.Empty)}, \"i\")) . ");
                break;
            case AriadneOperator.Between:
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} >= {Value(condition.AttributeValue)}) . ");
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} <= {Value(condition.TopAttributeValue)}) . ");
                break;
            case AriadneOperator.In:
            case AriadneOperator.NotIn:
                if (condition.InFilter.Count == 0)
                {
                    throw new AriadneGeneralException($"{condition.AttributeOperator} needs at least one value.");
                }

                var list = string.Join(", ", condition.InFilter.Select(Value));
                var keyword = condition.AttributeOperator == AriadneOperator.In ? "IN" : "NOT IN";
                filters.Append(CultureInfo.InvariantCulture, $"FILTER ({v} {keyword} ({list})) . ");
                break;
            default:
                throw new AriadneGeneralException($"Operator {condition.AttributeOperator} is not supported in a tabular search.");
        }
    }
}
