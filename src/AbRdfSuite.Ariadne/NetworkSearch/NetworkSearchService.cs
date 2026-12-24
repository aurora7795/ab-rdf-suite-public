using System.Globalization;
using System.Text;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Ddl;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.Sparql;

namespace AbRdfSuite.Ariadne.NetworkSearch;

/// <summary>
/// Finds networks of entities and links. This replaces the legacy <c>NetworkSearchEngine</c>, <c>SeElasticProcessor</c> and
/// <c>SeNonDirectionalProcessor</c>, and does not use static state.
/// </summary>
/// <remarks>See ADR 0004 for the decisions and the differences from the legacy engine.</remarks>
public sealed class NetworkSearchService
{
    /// <summary>The most hops one elastic link may span.</summary>
    internal const int MaximumElasticHops = 10;

    /// <summary>The most queries one search may plan: one per combination of hop counts of its elastic links.</summary>
    internal const int MaximumPlans = 1000;

    private readonly IStoreConnector _connector;
    private readonly DdlService _schema;

    /// <summary>Initializes a new instance of the <see cref="NetworkSearchService"/> class.</summary>
    /// <param name="connector">The store to search.</param>
    public NetworkSearchService(IStoreConnector connector)
    {
        ArgumentNullException.ThrowIfNull(connector);
        _connector = connector;
        _schema = new DdlService(connector);
    }

    /// <summary>Builds the SPARQL SELECT queries for a search without running them.</summary>
    /// <param name="query">The search.</param>
    /// <param name="cancellationToken">Cancels the schema lookups.</param>
    /// <returns>One query per combination of hop counts of the elastic links.</returns>
    /// <exception cref="AriadneGeneralException">A link names an alias that no entity has, or a search has no entities.</exception>
    public async Task<IReadOnlyList<string>> BuildQueriesAsync(NetworkSearchQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return [.. (await PlanAsync(query, cancellationToken).ConfigureAwait(false)).Select(plan => plan.Sparql)];
    }

    /// <summary>Runs a network search.</summary>
    /// <param name="query">The search.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The networks found, without duplicates.</returns>
    /// <exception cref="AriadneGeneralException">A link names an alias that no entity has, or a search has no entities.</exception>
    public async Task<IReadOnlyList<NetworkSearchResult>> ExecuteAsync(NetworkSearchQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var results = new List<NetworkSearchResult>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plan in await PlanAsync(query, cancellationToken).ConfigureAwait(false))
        {
            var table = await _connector.QueryAsync(plan.Sparql, cancellationToken).ConfigureAwait(false);
            foreach (var row in table.Rows)
            {
                var result = plan.Read(row);
                if (seen.Add(result.Key))
                {
                    results.Add(result);
                }
            }
        }

        return results;
    }

    private sealed record Plan(string Sparql, Func<IReadOnlyDictionary<string, string?>, NetworkSearchResult> Read);

    private sealed record Hop(string From, string To, string Description, bool NonDirectional, string LinkVariable, string DirectionVariable);

    private async Task<List<Plan>> PlanAsync(NetworkSearchQuery query, CancellationToken cancellationToken)
    {
        if (query.Entities.Count == 0)
        {
            throw new AriadneGeneralException("A network search needs at least one entity");
        }

        var aliases = query.Entities.Select(e => e.Alias).ToHashSet(StringComparer.Ordinal);
        foreach (var link in query.Links)
        {
            if (!aliases.Contains(link.FromAlias))
            {
                throw new AriadneGeneralException($"{(link.IsElastic ? "Elastic" : "Fixed")} Link From ID '{link.FromAlias}' doesn't exist - bad data");
            }

            if (!aliases.Contains(link.ToAlias))
            {
                throw new AriadneGeneralException($"{(link.IsElastic ? "Elastic" : "Fixed")} Link To ID '{link.ToAlias}' doesn't exist - bad data");
            }
        }

        long combinations = 1;
        foreach (var link in query.Links.Where(l => l.IsElastic))
        {
            if (link.MaximumHops > MaximumElasticHops)
            {
                throw new AriadneGeneralException($"An elastic link may span at most {MaximumElasticHops} hops, not {link.MaximumHops}.");
            }

            combinations *= Math.Max(1, link.MaximumHops);
            if (combinations > MaximumPlans)
            {
                throw new AriadneGeneralException($"The elastic links of this search would need more than {MaximumPlans} queries; lower their hop counts.");
            }
        }

        var plans = new List<Plan>();
        foreach (var hopCounts in HopCombinations(query.Links))
        {
            plans.Add(await BuildPlanAsync(query, hopCounts, cancellationToken).ConfigureAwait(false));
        }

        return plans;
    }

    /// <summary>For each elastic link, every hop count from one to its maximum; fixed links count as one.</summary>
    private static IEnumerable<int[]> HopCombinations(IList<NetworkSearchLink> links)
    {
        IEnumerable<int[]> combinations = [[]];
        foreach (var link in links)
        {
            var counts = link.IsElastic ? Enumerable.Range(1, Math.Max(1, link.MaximumHops)).ToArray() : [1];
            combinations = combinations.SelectMany(prefix => counts.Select(count => (int[])[.. prefix, count]));
        }

        return combinations;
    }

    private async Task<Plan> BuildPlanAsync(NetworkSearchQuery query, int[] hopCounts, CancellationToken cancellationToken)
    {
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        var entityVariables = new List<string>();
        for (var i = 0; i < query.Entities.Count; i++)
        {
            variables[query.Entities[i].Alias] = "e" + i.ToString(CultureInfo.InvariantCulture);
            entityVariables.Add("e" + i.ToString(CultureInfo.InvariantCulture));
        }

        var body = new StringBuilder();
        var select = new List<string>();
        var graphCounter = 0;
        var rdfType = SparqlTerms.Iri(SchemaVocabulary.RdfType);
        string Triple(string pattern) => DdlContext.Anywhere(pattern, "g" + (graphCounter++).ToString(CultureInfo.InvariantCulture)) + " ";

        void TypedAnyEntity(string variable, string typeVariable) =>
            body.Append(Triple($"?{variable} {rdfType} ?{typeVariable} .")).Append(Triple($"?{typeVariable} {rdfType} {SparqlTerms.Iri(SchemaVocabulary.OwlClass)} ."));

        for (var i = 0; i < query.Entities.Count; i++)
        {
            var entity = query.Entities[i];
            var variable = entityVariables[i];
            select.Add(variable);
            if (entity.EntityType == "*")
            {
                TypedAnyEntity(variable, "t" + variable);
            }
            else
            {
                var typeIri = DdlContext.Resolve(query.Namespace, entity.EntityType);
                body.Append(Triple($"?{variable} {rdfType} {SparqlTerms.Iri(typeIri)} ."));
            }

            var condition = 0;
            foreach (var attribute in entity.Conditions)
            {
                await AppendConditionAsync(body, query, entity, variable, attribute, condition++, Triple, cancellationToken).ConfigureAwait(false);
            }

            body.Append("OPTIONAL { ").Append(Triple($"?{variable} {SparqlTerms.Iri(SchemaVocabulary.RdfsLabel)} ?lab_{variable} .")).Append("} ");
            select.Add("lab_" + variable);
        }

        var hops = new List<Hop>();
        var hidden = 0;
        for (var i = 0; i < query.Links.Count; i++)
        {
            var link = query.Links[i];
            var from = variables[link.FromAlias];
            var to = variables[link.ToAlias];
            if (!link.IsElastic)
            {
                hops.Add(NewHop(from, to, link.Description, link.NonDirectional, hops.Count));
                continue;
            }

            // A chain of n hops has n - 1 intermediate entities. Elastic links are always non-directional, as in the legacy engine.
            var previous = from;
            for (var hop = 1; hop <= hopCounts[i]; hop++)
            {
                string next;
                if (hop == hopCounts[i])
                {
                    next = to;
                }
                else
                {
                    next = "h" + (hidden++).ToString(CultureInfo.InvariantCulture);
                    entityVariables.Add(next);
                    select.Add(next);
                    TypedAnyEntity(next, "t" + next);
                    body.Append("OPTIONAL { ").Append(Triple($"?{next} {SparqlTerms.Iri(SchemaVocabulary.RdfsLabel)} ?lab_{next} .")).Append("} ");
                    select.Add("lab_" + next);
                }

                hops.Add(NewHop(previous, next, "*", true, hops.Count));
                previous = next;
            }
        }

        foreach (var hop in hops)
        {
            var predicate = hop.Description == "*" ? "?" + hop.LinkVariable : SparqlTerms.Iri(DdlContext.Resolve(query.Namespace, hop.Description));
            select.Add(hop.LinkVariable);
            var property = hop.Description == "*"
                ? Triple($"?{hop.LinkVariable} {rdfType} {SparqlTerms.Iri(SchemaVocabulary.OwlObjectProperty)} .")
                : string.Empty;
            var forward = Triple($"?{hop.From} {predicate} ?{hop.To} .");
            if (hop.NonDirectional)
            {
                select.Add(hop.DirectionVariable);
                var backward = Triple($"?{hop.To} {predicate} ?{hop.From} .");
                body.Append(CultureInfo.InvariantCulture, $"{{ {forward} BIND(true AS ?{hop.DirectionVariable}) }} UNION {{ {backward} BIND(false AS ?{hop.DirectionVariable}) }} ");
            }
            else
            {
                body.Append(forward);
            }

            body.Append(property);
        }

        // Entities of one network are distinct, so a path never turns back on itself.
        for (var i = 0; i < entityVariables.Count; i++)
        {
            for (var j = i + 1; j < entityVariables.Count; j++)
            {
                body.Append(CultureInfo.InvariantCulture, $"FILTER (?{entityVariables[i]} != ?{entityVariables[j]}) ");
            }
        }

        var sparql = $"SELECT DISTINCT {string.Join(' ', select.Distinct().Select(v => "?" + v))} WHERE {{ {body}}}";
        var entityList = entityVariables.ToList();
        var hopList = hops;
        return new Plan(sparql, row => ReadRow(row, entityList, hopList));
    }

    private static Hop NewHop(string from, string to, string description, bool nonDirectional, int index) =>
        new(from, to, description, nonDirectional, "l" + index.ToString(CultureInfo.InvariantCulture), "d" + index.ToString(CultureInfo.InvariantCulture));

    private static NetworkSearchResult ReadRow(IReadOnlyDictionary<string, string?> row, List<string> entityVariables, List<Hop> hops)
    {
        var entities = entityVariables
            .Select(v => new NetworkResultEntity(row[v] ?? string.Empty, row.TryGetValue("lab_" + v, out var label) ? label ?? string.Empty : string.Empty))
            .ToList();
        var links = new List<NetworkResultLink>();
        foreach (var hop in hops)
        {
            var from = row[hop.From] ?? string.Empty;
            var to = row[hop.To] ?? string.Empty;
            if (hop.NonDirectional && string.Equals(row[hop.DirectionVariable], "false", StringComparison.OrdinalIgnoreCase))
            {
                (from, to) = (to, from);
            }

            var description = hop.Description == "*" ? row[hop.LinkVariable] ?? string.Empty : hop.Description;
            links.Add(new NetworkResultLink(from, to, RdfNames.IsAbsoluteIri(description) ? RdfNames.SplitIri(description).LocalName : description));
        }

        return new NetworkSearchResult(entities, links);
    }

    private async Task AppendConditionAsync(
        StringBuilder body,
        NetworkSearchQuery query,
        NetworkSearchEntity entity,
        string variable,
        NetworkSearchCondition condition,
        int index,
        Func<string, string> triple,
        CancellationToken cancellationToken)
    {
        var value = "v_" + variable + "_" + index.ToString(CultureInfo.InvariantCulture);
        var text = condition.Value;
        if (condition.Attribute == "*")
        {
            body.Append(triple($"?{variable} ?p_{value} ?{value} .")).Append(Regex(value, text, condition.Operator));
            return;
        }

        string iri;
        if (RdfNames.IsAbsoluteIri(condition.Attribute))
        {
            iri = condition.Attribute;
        }
        else
        {
            var typeIri = entity.EntityType == "*" ? string.Empty : DdlContext.Resolve(query.Namespace, entity.EntityType);
            var (typeNamespace, typeName) = typeIri.Length == 0 ? (query.Namespace, string.Empty) : RdfNames.SplitIri(typeIri);
            var attributeNamespace = typeName.Length == 0
                ? query.Namespace
                : await _schema.AttributeTypes.GetNamespaceInEntityTypeAsync(typeNamespace, typeName, condition.Attribute, cancellationToken).ConfigureAwait(false);
            iri = attributeNamespace + condition.Attribute;
        }

        var (ns, local) = RdfNames.SplitIri(iri);
        var dataType = iri == SchemaVocabulary.RdfsLabel ? null : await _schema.AttributeTypes.GetDataTypeAsync(ns, local, cancellationToken).ConfigureAwait(false);
        body.Append(triple($"?{variable} {SparqlTerms.Iri(iri)} ?{value} ."));
        body.Append(CompareClause(value, text, condition.Operator, dataType));
    }

    private static string Regex(string variable, string pattern, AriadneOperator op) =>
        (op == AriadneOperator.NotLike ? "FILTER (!" : "FILTER (") + $"regex(str(?{variable}), {SparqlTerms.Literal(pattern)}, \"i\")) ";

    private static string CompareClause(string variable, string text, AriadneOperator op, string? dataType)
    {
        if (dataType is null || dataType == "string")
        {
            return op switch
            {
                AriadneOperator.Equality or AriadneOperator.Like or AriadneOperator.NotLike => Regex(variable, text, op),
                AriadneOperator.NotEquality => Regex(variable, text, AriadneOperator.NotLike),
                _ => Compare(variable, op, SparqlTerms.Literal(text)),
            };
        }

        if (dataType == "dateTime" && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment))
        {
            var hasTime = text.Contains(':', StringComparison.Ordinal);
            string Moment(DateTime value) => SparqlTerms.TypedLiteral(value.ToString("s", CultureInfo.InvariantCulture), SchemaVocabulary.XsdNamespace + "dateTime");
            if (!hasTime && op == AriadneOperator.Equality)
            {
                // A date without a time matches the whole day.
                return $"FILTER (?{variable} >= {Moment(moment.Date)} && ?{variable} < {Moment(moment.Date.AddDays(1))}) ";
            }

            return Compare(variable, op, Moment(moment));
        }

        return Compare(variable, op, SparqlTerms.TypedLiteral(text, SchemaVocabulary.XsdNamespace + dataType));
    }

    private static string Compare(string variable, AriadneOperator op, string literal)
    {
        var symbol = op switch
        {
            AriadneOperator.Equality or AriadneOperator.Like => "=",
            AriadneOperator.NotLike or AriadneOperator.NotEquality => "!=",
            AriadneOperator.GreaterThan => ">",
            AriadneOperator.GreaterThanOrEqualTo => ">=",
            AriadneOperator.LessThan => "<",
            AriadneOperator.LessThanOrEqualTo => "<=",
            _ => throw new NotSupportedException($"The operator {op} is not supported in a network search."),
        };
        return $"FILTER (?{variable} {symbol} {literal}) ";
    }
}
