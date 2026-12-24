using System.Globalization;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Query.Patterns;
using VDS.RDF.Update;
using VDS.RDF.Update.Commands;

namespace AbRdfSuite.AppCore;

/// <summary>What a change set does to one entity or link.</summary>
public enum ChangeState
{
    /// <summary>The entity or link does not exist yet and will be created.</summary>
    Added,

    /// <summary>The entity exists and some of its attributes change.</summary>
    Changed,

    /// <summary>The entity or link exists and will be deleted.</summary>
    Removed,

    /// <summary>The entity is not changed; it is drawn because an added or removed link reaches it.</summary>
    Unchanged,
}

/// <summary>One attribute of an entity in a diff: the value now and the value after approval.</summary>
/// <param name="Name">The attribute name.</param>
/// <param name="Before">The value now, or <see langword="null"/> when the attribute is new.</param>
/// <param name="After">The value after approval, or <see langword="null"/> when the attribute goes away.</param>
public sealed record DiffValue(string Name, string? Before, string? After);

/// <summary>One entity of a diff.</summary>
/// <param name="Id">The entity IRI.</param>
/// <param name="Label">The name to show.</param>
/// <param name="Type">The entity type's name, or <see langword="null"/> when unknown.</param>
/// <param name="State">What happens to it.</param>
/// <param name="Attributes">The attributes that are set, changed or lost.</param>
public sealed record DiffEntity(string Id, string Label, string? Type, ChangeState State, IReadOnlyList<DiffValue> Attributes);

/// <summary>One link of a diff.</summary>
/// <param name="FromId">The IRI of the entity it leaves.</param>
/// <param name="ToId">The IRI of the entity it reaches.</param>
/// <param name="Name">The link type's name.</param>
/// <param name="State">Added or removed.</param>
public sealed record DiffLink(string FromId, string ToId, string Name, ChangeState State);

/// <summary>
/// What approving a <see cref="ChangeSet"/> would do, as entities and links: added, changed and removed, found by reading the generated SPARQL Update
/// (which already names every entity it touches) and the labels and current values from the store. Nothing is changed.
/// </summary>
public sealed class ChangeSetDiff
{
    private const string RdfType = "http://www.w3.org/1999/02/22-rdf-syntax-ns#type";
    private const string RdfsLabel = "http://www.w3.org/2000/01/rdf-schema#label";

    private ChangeSetDiff(IReadOnlyList<DiffEntity> entities, IReadOnlyList<DiffLink> links, IReadOnlyList<string> schemaChanges)
    {
        Entities = entities;
        Links = links;
        SchemaChanges = schemaChanges;
    }

    /// <summary>Gets the entities that are added, changed or removed, and those only linked to.</summary>
    public IReadOnlyList<DiffEntity> Entities { get; }

    /// <summary>Gets the links that are added or removed.</summary>
    public IReadOnlyList<DiffLink> Links { get; }

    /// <summary>Gets the statements that change types (entity types and link types), which have no entity to draw.</summary>
    public IReadOnlyList<string> SchemaChanges { get; }

    /// <summary>Gets the number of entities with the given state.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The count.</returns>
    public int Count(ChangeState state) => Entities.Count(e => e.State == state) + Links.Count(l => l.State == state);

    /// <summary>Works out the diff of a change set.</summary>
    /// <param name="set">The change set.</param>
    /// <param name="store">The store it would be applied to; read, never written.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The diff.</returns>
    public static async Task<ChangeSetDiff> BuildAsync(ChangeSet set, IStoreConnector store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(store);
        var inserts = new List<Triple>();
        var deletes = new List<Triple>();
        foreach (var update in set.Updates)
        {
            Collect(update, inserts, deletes);
        }

        var schemaChanges = set.Statements
            .Where(s => s.Kind is Ariadne.ChangeSets.ChangeKind.CreateEntityType or Ariadne.ChangeSets.ChangeKind.AlterEntityType or Ariadne.ChangeSets.ChangeKind.DeleteEntityType
                or Ariadne.ChangeSets.ChangeKind.CreateLinkType or Ariadne.ChangeSets.ChangeKind.AlterLinkType or Ariadne.ChangeSets.ChangeKind.DeleteLinkType)
            .Select(s => s.Eql)
            .ToList();

        // Type definitions (attributes, entity types, link types) are described with OWL and RDFS terms; they are listed as schema changes, not drawn.
        static bool IsSchema(Triple t) => t.Predicate == RdfType && t.Object is not null && (t.Object.StartsWith("http://www.w3.org/2002/07/owl#", StringComparison.Ordinal) || t.Object.StartsWith("http://www.w3.org/2000/01/rdf-schema#", StringComparison.Ordinal));
        var schemaSubjects = inserts.Concat(deletes).Where(IsSchema).Select(t => t.Subject!).ToHashSet(StringComparer.Ordinal);
        inserts.RemoveAll(t => t.Subject is not null && schemaSubjects.Contains(t.Subject));
        deletes.RemoveAll(t => t.Subject is not null && schemaSubjects.Contains(t.Subject));

        var added = inserts.Where(t => t.Predicate == RdfType && t.Object is not null).Where(t => t.Subject is not null).GroupBy(t => t.Subject!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Object!, StringComparer.Ordinal);
        var removed = new HashSet<string>(
            deletes.Where(t => t.Subject is not null && t.Object is null && (t.Predicate is null || t.Predicate == RdfType)).Select(t => t.Subject!),
            StringComparer.Ordinal);
        removed.ExceptWith(added.Keys);

        // Everything the change set mentions as an entity: read its current state once.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        ids.UnionWith(added.Keys);
        ids.UnionWith(removed);
        ids.UnionWith(inserts.Where(t => t.Subject is not null).Select(t => t.Subject!));
        ids.UnionWith(deletes.Where(t => t.Subject is not null).Select(t => t.Subject!));
        foreach (var triple in inserts.Concat(deletes).Where(t => t.ObjectIsIri && t.Predicate != RdfType && t.Subject is not null && t.Object is not null))
        {
            ids.Add(triple.Object!);
        }

        var current = await ReadAsync(store, ids, outgoing: true, cancellationToken).ConfigureAwait(false);
        var incoming = await ReadAsync(store, removed, outgoing: false, cancellationToken).ConfigureAwait(false);

        var links = new List<DiffLink>();
        void AddLink(string from, string to, string predicate, ChangeState state)
        {
            if (!links.Any(l => l.FromId == from && l.ToId == to && l.Name == predicate && l.State == state))
            {
                links.Add(new DiffLink(from, to, predicate, state));
            }
        }

        foreach (var triple in inserts.Where(t => t.Subject is not null && t.Object is not null && t.ObjectIsIri && t.Predicate != RdfType && t.Predicate is not null))
        {
            AddLink(triple.Subject!, triple.Object!, triple.Predicate!, ChangeState.Added);
        }

        foreach (var triple in deletes.Where(t => t.Subject is not null && t.Object is not null && t.ObjectIsIri && t.Predicate is not null && t.Predicate != RdfType))
        {
            AddLink(triple.Subject!, triple.Object!, triple.Predicate!, ChangeState.Removed);
        }

        foreach (var id in removed)
        {
            foreach (var triple in current.Where(t => t.Subject == id && t.ObjectIsIri && t.Predicate != RdfType))
            {
                AddLink(triple.Subject!, triple.Object!, triple.Predicate!, ChangeState.Removed);
            }

            foreach (var triple in incoming.Where(t => t.Object == id && t.Predicate != RdfType))
            {
                AddLink(triple.Subject!, triple.Object!, triple.Predicate!, ChangeState.Removed);
            }
        }

        // Entities that only a link reaches need a label too.
        var linkEnds = links.SelectMany(l => new[] { l.FromId, l.ToId }).ToHashSet(StringComparer.Ordinal);
        current.AddRange(await ReadAsync(store, linkEnds.Except(ids, StringComparer.Ordinal), outgoing: true, cancellationToken).ConfigureAwait(false));
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in ids.Concat(linkEnds).Distinct(StringComparer.Ordinal))
        {
            var triples = current.Where(t => t.Subject == id).Concat(inserts.Where(t => t.Subject == id)).ToList();
            labels[id] = LabelOf(id, triples);
            if (added.TryGetValue(id, out var addedType))
            {
                types[id] = Local(addedType);
            }
            else if (triples.FirstOrDefault(t => t.Predicate == RdfType && t.Object is not null) is { } typed)
            {
                types[id] = Local(typed.Object!);
            }
        }

        var entities = new List<DiffEntity>();
        foreach (var id in added.Keys.OrderBy(i => labels[i], StringComparer.Ordinal))
        {
            var attributes = inserts.Where(t => t.Subject == id && t.Predicate != RdfType && !t.ObjectIsIri && t.Predicate is not null)
                .Select(t => new DiffValue(Local(t.Predicate!), null, t.Object)).ToList();
            entities.Add(new DiffEntity(id, labels[id], types.GetValueOrDefault(id), ChangeState.Added, attributes));
        }

        foreach (var id in removed.OrderBy(i => labels[i], StringComparer.Ordinal))
        {
            var attributes = current.Where(t => t.Subject == id && t.Predicate != RdfType && !t.ObjectIsIri && t.Predicate is not null)
                .Select(t => new DiffValue(Local(t.Predicate!), t.Object, null)).ToList();
            entities.Add(new DiffEntity(id, labels[id], types.GetValueOrDefault(id), ChangeState.Removed, attributes));
        }

        var touched = inserts.Concat(deletes).Where(t => t.Subject is not null && !t.ObjectIsIri && t.Predicate is not null && t.Predicate != RdfType).Select(t => t.Subject!)
            .Where(id => !added.ContainsKey(id) && !removed.Contains(id)).Distinct(StringComparer.Ordinal).OrderBy(i => labels[i], StringComparer.Ordinal).ToList();
        foreach (var id in touched)
        {
            var predicates = inserts.Concat(deletes).Where(t => t.Subject == id && !t.ObjectIsIri && t.Predicate is not null && t.Predicate != RdfType).Select(t => t.Predicate!).Distinct(StringComparer.Ordinal);
            var attributes = predicates.Select(p => new DiffValue(
                Local(p),
                current.FirstOrDefault(t => t.Subject == id && t.Predicate == p)?.Object,
                inserts.FirstOrDefault(t => t.Subject == id && t.Predicate == p)?.Object)).ToList();
            entities.Add(new DiffEntity(id, labels[id], types.GetValueOrDefault(id), ChangeState.Changed, attributes));
        }

        var drawn = entities.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in linkEnds.Where(id => !drawn.Contains(id)).OrderBy(i => labels[i], StringComparer.Ordinal))
        {
            entities.Add(new DiffEntity(id, labels[id], types.GetValueOrDefault(id), ChangeState.Unchanged, []));
        }

        return new ChangeSetDiff(entities, [.. links.Select(l => l with { Name = Local(l.Name) })], schemaChanges);
    }

    private static string LabelOf(string id, List<Triple> triples)
    {
        string? Find(Func<Triple, bool> match) => triples.FirstOrDefault(t => !t.ObjectIsIri && t.Object is { Length: > 0 } && match(t))?.Object;
        return Find(t => t.Predicate == RdfsLabel)
            ?? Find(t => t.Predicate is not null && Local(t.Predicate) == "name")
            ?? Find(t => t.Predicate != RdfType)
            ?? Local(id);
    }

    private static string Local(string iri)
    {
        var cut = iri.LastIndexOfAny(['#', '/']);
        return cut >= 0 && cut < iri.Length - 1 ? iri[(cut + 1)..] : iri;
    }

    private static async Task<List<Triple>> ReadAsync(IStoreConnector store, IEnumerable<string> ids, bool outgoing, CancellationToken cancellationToken)
    {
        var values = string.Join(' ', ids.Where(i => Uri.IsWellFormedUriString(i, UriKind.Absolute)).Select(i => "<" + i + ">"));
        if (values.Length == 0)
        {
            return [];
        }

        var anchor = outgoing ? "?s" : "?o";
        var pattern = $"VALUES {anchor} {{ {values} }} ?s ?p ?o .";
        var query = $"SELECT ?s ?p ?o WHERE {{ {{ {pattern} }} UNION {{ GRAPH ?g {{ {pattern} }} }} }}";
        var result = await store.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        return [.. result.Rows.Select(r => new Triple(r["s"], r["p"], r["o"], IsIri(r["o"]))).DistinctBy(t => (t.Subject, t.Predicate, t.Object))];
    }

    private static bool IsIri(string? text) => text is not null && Uri.IsWellFormedUriString(text, UriKind.Absolute) && text.Contains("://", StringComparison.Ordinal);

    private static void Collect(string update, List<Triple> inserts, List<Triple> deletes)
    {
        foreach (var command in new SparqlUpdateParser().ParseFromString(update).Commands)
        {
            switch (command)
            {
                case InsertDataCommand insert:
                    inserts.AddRange(Triples(insert.DataPattern));
                    break;
                case DeleteDataCommand delete:
                    deletes.AddRange(Triples(delete.DataPattern));
                    break;
                case DeleteCommand delete:
                    deletes.AddRange(Triples(delete.DeletePattern));
                    break;
                case ModifyCommand modify:
                    deletes.AddRange(Triples(modify.DeletePattern));
                    inserts.AddRange(Triples(modify.InsertPattern));
                    break;
            }
        }
    }

    private static IEnumerable<Triple> Triples(GraphPattern pattern)
    {
        foreach (var triple in pattern.TriplePatterns.OfType<TriplePattern>())
        {
            yield return new Triple(Constant(triple.Subject), Constant(triple.Predicate), Constant(triple.Object), triple.Object is NodeMatchPattern { Node: IUriNode });
        }

        foreach (var child in pattern.ChildGraphPatterns)
        {
            foreach (var triple in Triples(child))
            {
                yield return triple;
            }
        }
    }

    private static string? Constant(PatternItem item) => item is NodeMatchPattern match
        ? match.Node switch
        {
            IUriNode uri => uri.Uri.AbsoluteUri,
            ILiteralNode literal => literal.Value,
            _ => null,
        }
        : null;

    /// <summary>A triple pattern whose parts are constants, or <see langword="null"/> for a variable.</summary>
    private sealed record Triple(string? Subject, string? Predicate, string? Object, bool ObjectIsIri);
}
