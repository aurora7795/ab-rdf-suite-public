using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.NetworkSearch;

namespace AbRdfSuite.AppCore;

/// <summary>A condition on an attribute of one entity in a search.</summary>
public sealed class SearchConditionRow : ObservableObject
{
    private string attribute = string.Empty;
    private string comparison = "=";
    private string value = string.Empty;

    /// <summary>Gets the comparisons the builder offers, in the order they are listed.</summary>
    public static IReadOnlyList<string> Comparisons { get; } = ["=", "≠", ">", "<", "≤", "≥", "like", "not like"];

    /// <summary>Gets or sets the attribute name.</summary>
    public string Attribute
    {
        get => attribute;
        set => SetProperty(ref attribute, value);
    }

    /// <summary>Gets or sets the comparison, one of <see cref="Comparisons"/>.</summary>
    public string Comparison
    {
        get => comparison;
        set => SetProperty(ref comparison, value);
    }

    /// <summary>Gets or sets the value to compare with, as text.</summary>
    public string Value
    {
        get => value;
        set => SetProperty(ref this.value, value);
    }

    /// <inheritdoc/>
    public override string ToString() => $"{(string.IsNullOrWhiteSpace(Attribute) ? "…" : Attribute.Trim())} {Comparison} {Value}".TrimEnd();

    internal AriadneOperator Operator => Comparison switch
    {
        "=" => AriadneOperator.Equality,
        "≠" => AriadneOperator.NotEquality,
        ">" => AriadneOperator.GreaterThan,
        "<" => AriadneOperator.LessThan,
        "≤" => AriadneOperator.LessThanOrEqualTo,
        "≥" => AriadneOperator.GreaterThanOrEqualTo,
        "like" => AriadneOperator.Like,
        "not like" => AriadneOperator.NotLike,
        _ => throw new FormatException("Unknown comparison " + Comparison),
    };

    internal string EqlOperator => Comparison switch
    {
        "=" => "=",
        "≠" => "NOT =",
        ">" => ">",
        "<" => "<",
        "≤" => "NOT >",
        "≥" => "NOT <",
        "like" => "LIKE",
        "not like" => "NOT LIKE",
        _ => throw new FormatException("Unknown comparison " + Comparison),
    };
}

/// <summary>An entity in a search: a name for it, its type (or any type) and conditions.</summary>
public sealed class SearchEntityRow : ObservableObject
{
    private string entityType = "*";
    private double x;
    private double y;

    /// <summary>Initializes a new instance of the <see cref="SearchEntityRow"/> class.</summary>
    /// <param name="alias">The short name that links refer to.</param>
    public SearchEntityRow(string alias)
    {
        Alias = alias;
        Conditions.CollectionChanged += (_, e) =>
        {
            foreach (var added in e.NewItems?.OfType<SearchConditionRow>() ?? [])
            {
                added.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Lines));
            }

            OnPropertyChanged(nameof(Lines));
        };
    }

    /// <summary>Gets the short name that links refer to.</summary>
    public string Alias { get; }

    /// <summary>Gets or sets where the centre of the box is drawn on the pattern canvas, horizontally.</summary>
    public double X
    {
        get => x;
        set => SetProperty(ref x, value);
    }

    /// <summary>Gets or sets where the centre of the box is drawn on the pattern canvas, vertically.</summary>
    public double Y
    {
        get => y;
        set => SetProperty(ref y, value);
    }

    /// <summary>Gets the lines a box on the pattern canvas shows: the alias and type, then each condition.</summary>
    public IReadOnlyList<string> Lines =>
        [Alias + ": " + (string.IsNullOrWhiteSpace(EntityType) || EntityType == "*" ? "any type" : EntityType.Trim()), .. Conditions.Select(c => c.ToString())];

    /// <summary>Gets or sets the entity type name, or <c>*</c> for any.</summary>
    public string EntityType
    {
        get => entityType;
        set
        {
            if (SetProperty(ref entityType, value))
            {
                OnPropertyChanged(nameof(Lines));
            }
        }
    }

    /// <summary>Gets the conditions; an entity matches when all of them hold.</summary>
    public ObservableCollection<SearchConditionRow> Conditions { get; } = [];

    /// <summary>Adds an empty condition.</summary>
    /// <returns>The row.</returns>
    public SearchConditionRow AddCondition()
    {
        var row = new SearchConditionRow();
        Conditions.Add(row);
        return row;
    }
}

/// <summary>A link between two entities in a search.</summary>
public sealed class SearchLinkRow : ObservableObject
{
    private string from = string.Empty;
    private string to = string.Empty;
    private string linkType = "*";
    private string kind = Directional;
    private int hops = 2;

    /// <summary>The kind name for a link with a direction.</summary>
    public const string Directional = "Directional";

    /// <summary>The kind name for a link that may be followed either way.</summary>
    public const string NonDirectional = "Non-directional";

    /// <summary>The kind name for a chain of links of any type, up to a number of hops.</summary>
    public const string Elastic = "Elastic";

    /// <summary>Gets the kinds of link, in the order they are listed.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [Directional, NonDirectional, Elastic];

    /// <summary>Gets or sets the alias the link starts at.</summary>
    public string From
    {
        get => from;
        set => SetProperty(ref from, value);
    }

    /// <summary>Gets or sets the alias the link ends at.</summary>
    public string To
    {
        get => to;
        set => SetProperty(ref to, value);
    }

    /// <summary>Gets or sets the link type name, or <c>*</c> for any. Ignored for an elastic link.</summary>
    public string LinkType
    {
        get => linkType;
        set
        {
            if (SetProperty(ref linkType, value))
            {
                OnPropertyChanged(nameof(Caption));
            }
        }
    }

    /// <summary>Gets or sets the kind, one of <see cref="Kinds"/>.</summary>
    public string Kind
    {
        get => kind;
        set
        {
            if (SetProperty(ref kind, value))
            {
                OnPropertyChanged(nameof(IsElastic));
                OnPropertyChanged(nameof(Caption));
            }
        }
    }

    /// <summary>Gets the text drawn on the arrow.</summary>
    public string Caption => Kind == Elastic
        ? string.Create(CultureInfo.InvariantCulture, $"up to {Hops} links")
        : string.IsNullOrWhiteSpace(LinkType) || LinkType == "*" ? "any link" : LinkType.Trim();

    /// <summary>Gets a value indicating whether the link is elastic, so the number of hops matters.</summary>
    public bool IsElastic => kind == Elastic;

    /// <summary>Gets or sets the most links an elastic link may chain, from 1 to 6.</summary>
    public int Hops
    {
        get => hops;
        set
        {
            if (SetProperty(ref hops, value))
            {
                OnPropertyChanged(nameof(Caption));
            }
        }
    }
}

/// <summary>One network found by a search, as a line of the chooser.</summary>
/// <param name="Number">The position, from 1.</param>
/// <param name="Summary">The labels of its entities.</param>
/// <param name="Result">The network.</param>
public sealed record NetworkItem(int Number, string Summary, NetworkSearchResult Result);

/// <summary>
/// State of the search builder: entities and links entered in a form, the query they make, the EQL that says the same,
/// and the networks found, drawn through <see cref="GraphExplorer"/>.
/// </summary>
public sealed partial class SearchBuilderViewModel : ObservableObject
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyz";

    private readonly NetworkSearchService service;
    private readonly SchemaEditor schema;
    private readonly string defaultNamespace;
    private readonly Func<IReadOnlyList<NetworkSearchResult>, Task<string>>? addToCanvas;
    private IReadOnlyList<string> entityTypes = [];
    private IReadOnlyList<string> linkTypes = [];
    private NetworkItem? selectedNetwork;
    private SearchEntityRow? selectedEntity;
    private SearchLinkRow? selectedLink;
    private GraphExplorer? graph;
    private string eql = string.Empty;
    private string status = "Drag entity types onto the pattern, join them with links, and press Search.";
    private bool isBusy;
    private bool isTable;
    private EqlOutcome? table;
    private EqlConsole? console;
    private readonly IStoreConnector connector;

    /// <summary>Initializes a new instance of the <see cref="SearchBuilderViewModel"/> class.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="defaultNamespace">The namespace of types and links.</param>
    /// <param name="addToCanvas">Puts networks on the canvas and returns a status sentence; <see langword="null"/> when there is no canvas.</param>
    public SearchBuilderViewModel(IStoreConnector connector, string defaultNamespace, Func<IReadOnlyList<NetworkSearchResult>, Task<string>>? addToCanvas = null)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultNamespace);
        this.connector = connector;
        service = new NetworkSearchService(connector);
        schema = new SchemaEditor(connector, defaultNamespace);
        this.defaultNamespace = defaultNamespace;
        this.addToCanvas = addToCanvas;
    }

    /// <summary>Gets the entities of the search.</summary>
    public ObservableCollection<SearchEntityRow> Entities { get; } = [];

    /// <summary>Gets the links of the search.</summary>
    public ObservableCollection<SearchLinkRow> Links { get; } = [];

    /// <summary>Gets the networks found.</summary>
    public ObservableCollection<NetworkItem> Networks { get; } = [];

    /// <summary>Gets the entity type names to choose from, <c>*</c> first.</summary>
    public IReadOnlyList<string> EntityTypes
    {
        get => entityTypes;
        private set => SetProperty(ref entityTypes, value);
    }

    /// <summary>Gets the link type names to choose from, <c>*</c> first.</summary>
    public IReadOnlyList<string> LinkTypeNames
    {
        get => linkTypes;
        private set => SetProperty(ref linkTypes, value);
    }

    /// <summary>Gets or sets the network to draw; <see langword="null"/> draws them all together.</summary>
    public NetworkItem? SelectedNetwork
    {
        get => selectedNetwork;
        set
        {
            if (SetProperty(ref selectedNetwork, value))
            {
                ShowGraph();
            }
        }
    }

    /// <summary>Gets the graph of what was found, or <see langword="null"/> before a search.</summary>
    public GraphExplorer? Graph
    {
        get => graph;
        private set => SetProperty(ref graph, value);
    }

    /// <summary>Gets the EQL that says the same as the form, or a sentence saying why it cannot be written.</summary>
    public string Eql
    {
        get => eql;
        private set => SetProperty(ref eql, value);
    }

    /// <summary>Gets or sets a value indicating whether Search makes a table of one entity type instead of networks.</summary>
    public bool IsTable
    {
        get => isTable;
        set
        {
            if (SetProperty(ref isTable, value))
            {
                Eql = string.Empty;
                Status = value
                    ? "Table search: use one entity box with its conditions, then press Search."
                    : "Drag entity types onto the pattern, join them with links, and press Search.";
            }
        }
    }

    /// <summary>Gets the table the last table search made, or <see langword="null"/>.</summary>
    public EqlOutcome? Table
    {
        get => table;
        private set => SetProperty(ref table, value);
    }

    /// <summary>Gets the one-line status.</summary>
    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    /// <summary>Gets a value indicating whether a request is in flight.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set => SetProperty(ref isBusy, value);
    }

    /// <summary>Reads the type names from the store for the choosers.</summary>
    /// <returns>A task that completes when the lists are filled.</returns>
    public async Task RefreshAsync()
    {
        try
        {
            var snapshot = await schema.LoadAsync().ConfigureAwait(true);
            EntityTypes = ["*", .. snapshot.EntityTypes.Select(t => t.Name)];
            LinkTypeNames = ["*", .. snapshot.LinkTypes.Select(t => t.Name)];
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or HttpRequestException or InvalidOperationException)
        {
            Status = "Error: " + ex.Message;
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "Error: the store did not answer in time.";
        }
    }

    /// <summary>Adds an entity to the search with the next free alias.</summary>
    /// <returns>The row.</returns>
    public SearchEntityRow AddEntity() => AddEntityAt(
        "*",
        90 + (160 * (Entities.Count % 4)),
        60 + (110 * (Entities.Count / 4)));

    /// <summary>Adds an entity of a type to the pattern at a position on the pattern canvas, with the next unused alias.</summary>
    /// <param name="entityType">The type name, or <c>*</c> for any.</param>
    /// <param name="x">The centre of the box, horizontally.</param>
    /// <param name="y">The centre of the box, vertically.</param>
    /// <returns>The row.</returns>
    public SearchEntityRow AddEntityAt(string entityType, double x, double y)
    {
        var used = Entities.Select(e => e.Alias).ToHashSet(StringComparer.Ordinal);
        var alias = Letters.Select(c => c.ToString()).FirstOrDefault(a => !used.Contains(a))
            ?? "e" + Entities.Count.ToString(CultureInfo.InvariantCulture);
        var row = new SearchEntityRow(alias) { EntityType = string.IsNullOrWhiteSpace(entityType) ? "*" : entityType, X = x, Y = y };
        Entities.Add(row);
        SelectedEntity = row;
        return row;
    }

    /// <summary>Joins two entities of the pattern with a directional link of any type; the details are edited in the form.</summary>
    /// <param name="from">The entity the link starts at.</param>
    /// <param name="to">The entity it ends at.</param>
    /// <returns>The link, or <see langword="null"/> when it would join an entity to itself.</returns>
    public SearchLinkRow? Connect(SearchEntityRow from, SearchEntityRow to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from == to)
        {
            Status = "A link needs two different entities.";
            return null;
        }

        var row = new SearchLinkRow { From = from.Alias, To = to.Alias };
        Links.Add(row);
        SelectedLink = row;
        return row;
    }

    /// <summary>Gets the pattern as it is kept between runs.</summary>
    /// <returns>The boxes, arrows and conditions.</returns>
    public SavedPattern ToPattern() => new(
        [.. Entities.Select(e => new SavedPatternEntity(e.Alias, e.EntityType, e.X, e.Y, [.. e.Conditions.Select(c => new SavedCondition(c.Attribute, c.Comparison, c.Value))]))],
        [.. Links.Select(l => new SavedPatternLink(l.From, l.To, l.Kind, l.LinkType, l.Hops))]);

    /// <summary>Replaces the pattern with a kept one.</summary>
    /// <param name="pattern">The pattern to draw.</param>
    public void LoadPattern(SavedPattern pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        Links.Clear();
        Entities.Clear();
        SelectedEntity = null;
        SelectedLink = null;
        foreach (var saved in pattern.Entities)
        {
            var row = new SearchEntityRow(saved.Alias) { EntityType = saved.EntityType, X = saved.X, Y = saved.Y };
            foreach (var condition in saved.Conditions)
            {
                var added = row.AddCondition();
                added.Attribute = condition.Attribute;
                added.Comparison = condition.Comparison;
                added.Value = condition.Value;
            }

            Entities.Add(row);
        }

        foreach (var saved in pattern.Links)
        {
            Links.Add(new SearchLinkRow { From = saved.From, To = saved.To, Kind = saved.Kind, LinkType = saved.LinkType, Hops = saved.Hops });
        }
    }

    /// <summary>Removes the selected entity (and its links) or the selected link.</summary>
    /// <returns><see langword="true"/> when something was removed.</returns>
    public bool RemoveSelected()
    {
        if (SelectedLink is { } link)
        {
            Links.Remove(link);
            SelectedLink = null;
            return true;
        }

        if (SelectedEntity is { } entity)
        {
            RemoveEntity(entity);
            return true;
        }

        return false;
    }

    /// <summary>Gets or sets the entity picked on the pattern canvas.</summary>
    public SearchEntityRow? SelectedEntity
    {
        get => selectedEntity;
        set
        {
            if (SetProperty(ref selectedEntity, value) && value is not null)
            {
                SelectedLink = null;
            }
        }
    }

    /// <summary>Gets or sets the link picked on the pattern canvas.</summary>
    public SearchLinkRow? SelectedLink
    {
        get => selectedLink;
        set
        {
            if (SetProperty(ref selectedLink, value) && value is not null)
            {
                SelectedEntity = null;
            }
        }
    }

    /// <summary>Removes an entity and the links that use it.</summary>
    /// <param name="row">The entity.</param>
    public void RemoveEntity(SearchEntityRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        foreach (var link in Links.Where(l => l.From == row.Alias || l.To == row.Alias).ToList())
        {
            Links.Remove(link);
        }

        Entities.Remove(row);
        if (SelectedEntity == row)
        {
            SelectedEntity = null;
        }
    }

    /// <summary>Adds a link between the first two entities, or between the last two when there are more.</summary>
    /// <returns>The row.</returns>
    public SearchLinkRow AddLink()
    {
        var row = new SearchLinkRow
        {
            From = Entities.Count > 1 ? Entities[^2].Alias : Entities.FirstOrDefault()?.Alias ?? string.Empty,
            To = Entities.LastOrDefault()?.Alias ?? string.Empty,
        };
        Links.Add(row);
        return row;
    }

    /// <summary>Removes a link.</summary>
    /// <param name="row">The link.</param>
    public void RemoveLink(SearchLinkRow row) => Links.Remove(row);

    /// <summary>Makes the query the form describes.</summary>
    /// <returns>The query.</returns>
    /// <exception cref="FormatException">The form is incomplete or contradictory.</exception>
    public NetworkSearchQuery BuildQuery()
    {
        if (Entities.Count == 0)
        {
            throw new FormatException("Add at least one entity.");
        }

        var query = new NetworkSearchQuery { Namespace = defaultNamespace };
        foreach (var row in Entities)
        {
            var entity = new NetworkSearchEntity { Alias = row.Alias, EntityType = string.IsNullOrWhiteSpace(row.EntityType) ? "*" : row.EntityType.Trim() };
            foreach (var condition in row.Conditions)
            {
                if (string.IsNullOrWhiteSpace(condition.Attribute))
                {
                    throw new FormatException($"A condition on {row.Alias} has no attribute name.");
                }

                entity.Conditions.Add(new NetworkSearchCondition(condition.Attribute.Trim(), condition.Operator, condition.Value));
            }

            query.Entities.Add(entity);
        }

        foreach (var row in Links)
        {
            if (Entities.All(e => e.Alias != row.From) || Entities.All(e => e.Alias != row.To))
            {
                throw new FormatException("A link joins entities that are not in the search.");
            }

            if (row.From == row.To)
            {
                throw new FormatException($"A link cannot start and end at {row.From}.");
            }

            var elastic = row.Kind == SearchLinkRow.Elastic;
            if (elastic && row.Hops is < 1 or > 6)
            {
                throw new FormatException("An elastic link may chain 1 to 6 links.");
            }

            query.Links.Add(new NetworkSearchLink
            {
                FromAlias = row.From,
                ToAlias = row.To,
                Description = elastic || string.IsNullOrWhiteSpace(row.LinkType) ? "*" : row.LinkType.Trim(),
                NonDirectional = row.Kind == SearchLinkRow.NonDirectional,
                IsElastic = elastic,
                MaximumHops = elastic ? row.Hops : 1,
            });
        }

        return query;
    }

    /// <summary>Writes the form as an EQL <c>SELECT NETWORK</c> statement.</summary>
    /// <returns>The statement, or <see langword="null"/> when a value cannot be written in EQL (it holds a quote) or the form is incomplete.</returns>
    public string? ToEql()
    {
        try
        {
            BuildQuery();
        }
        catch (FormatException)
        {
            return null;
        }

        var builder = new StringBuilder("SELECT NETWORK IN ").Append(defaultNamespace).Append(" FROM ");
        builder.AppendJoin(", ", Entities.Select(e => (e.EntityType is "*" or "" ? "*" : e.EntityType.Trim()) + " " + e.Alias));
        var filters = new List<string>();
        foreach (var entity in Entities)
        {
            foreach (var condition in entity.Conditions)
            {
                var value = condition.Value.Trim();
                if (value.Contains('\'', StringComparison.Ordinal))
                {
                    return null;
                }

                filters.Add($"{entity.Alias}.{condition.Attribute.Trim()} {condition.EqlOperator} {EqlLiteral(value)}");
            }
        }

        builder.Append(" WHERE ").Append(filters.Count == 0 ? "*" : string.Join(", ", filters));
        var links = Links.Select(l => l.Kind switch
        {
            SearchLinkRow.Elastic => $"LINKFROM ELASTIC_LINK {l.From} TO {l.To} WITHIN {l.Hops.ToString(CultureInfo.InvariantCulture)} HOPS",
            SearchLinkRow.NonDirectional => $"LINKFROM NON_DIRECTIONAL_LINK {l.From} TO {l.To} = {(string.IsNullOrWhiteSpace(l.LinkType) ? "*" : l.LinkType.Trim())}",
            _ => $"LINKFROM DIRECTIONAL_LINK {l.From} TO {l.To} = {(string.IsNullOrWhiteSpace(l.LinkType) ? "*" : l.LinkType.Trim())}",
        }).ToList();
        if (links.Count > 0)
        {
            builder.Append(' ').Append(string.Join(" AND ", links));
        }

        return builder.Append(';').ToString();
    }

    /// <summary>Writes the form as an EQL <c>SELECT * FROM type WHERE …</c> statement for a table search.</summary>
    /// <returns>The statement, or <see langword="null"/> when the form is not one entity of a named type with no links, or a value holds a quote.</returns>
    public string? ToTableEql()
    {
        if (Entities.Count != 1 || Links.Count > 0 || Entities[0].EntityType is "*" or "" || string.IsNullOrWhiteSpace(Entities[0].EntityType))
        {
            return null;
        }

        var entity = Entities[0];
        var filters = new List<string>();
        foreach (var condition in entity.Conditions)
        {
            var value = condition.Value.Trim();
            if (string.IsNullOrWhiteSpace(condition.Attribute) || value.Contains('\'', StringComparison.Ordinal))
            {
                return null;
            }

            filters.Add($"{condition.Attribute.Trim()} {condition.EqlOperator} {EqlLiteral(value)}");
        }

        return $"SELECT * FROM {entity.EntityType.Trim()}" + (filters.Count == 0 ? string.Empty : " WHERE " + string.Join(", ", filters)) + ";";
    }

    /// <summary>Writes a value as EQL: unquoted only when it is a plain number the EQL lexer reads as one (a comma would end the filter), quoted otherwise.</summary>
    private static string EqlLiteral(string value) =>
        PlainNumber().IsMatch(value) ? value : "'" + value + "'";

    [GeneratedRegex(@"^-?[0-9]+(\.[0-9]+)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainNumber();

    /// <summary>Puts the entities of chosen table rows on the canvas.</summary>
    /// <param name="rows">Rows of <see cref="Table"/>.</param>
    /// <returns><see langword="true"/> when something was added.</returns>
    public async Task<bool> AddRowsToCanvasAsync(IEnumerable<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (addToCanvas is null || Table is null)
        {
            Status = Table is null ? "Search first." : "There is no canvas to add to.";
            return false;
        }

        var iriColumn = Table.Columns.ToList().FindIndex(c => string.Equals(c, "UID", StringComparison.OrdinalIgnoreCase));
        var labelColumn = Table.Columns.ToList().FindIndex(c => !string.Equals(c, "UID", StringComparison.OrdinalIgnoreCase));
        var entities = rows
            .Where(r => iriColumn >= 0 && iriColumn < r.Count && r[iriColumn].Length > 0)
            .Select(r => new NetworkResultEntity(r[iriColumn], labelColumn >= 0 && labelColumn < r.Count ? r[labelColumn] : string.Empty))
            .DistinctBy(e => e.Iri, StringComparer.Ordinal)
            .ToList();
        if (entities.Count == 0)
        {
            Status = "Select one or more rows first.";
            return false;
        }

        Status = await addToCanvas([new NetworkSearchResult(entities, [])]).ConfigureAwait(true);
        return true;
    }

    private async Task<bool> SearchTableAsync()
    {
        IsBusy = true;
        Status = "Searching…";
        try
        {
            var statement = ToTableEql() ?? throw new FormatException("A table search needs one entity box with a named type, no links, and no quote in a value.");
            Eql = statement;
            console ??= new EqlConsole(connector, defaultNamespace);
            var outcome = (await console.RunAsync(statement).ConfigureAwait(true)).Single();
            if (outcome.Kind != EqlOutcomeKind.Table)
            {
                throw new FormatException(outcome.Message);
            }

            Table = outcome;
            Networks.Clear();
            Graph = null;
            Status = string.Create(CultureInfo.InvariantCulture, $"{outcome.Rows.Count} row(s) found.");
            return true;
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or FormatException or HttpRequestException or InvalidOperationException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "Error: the store did not answer in time.";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Runs the search and fills <see cref="Networks"/> and <see cref="Graph"/>, or <see cref="Table"/> in table mode.</summary>
    /// <returns><see langword="true"/> when the search ran.</returns>
    public async Task<bool> SearchAsync()
    {
        if (IsBusy)
        {
            return false;
        }

        if (IsTable)
        {
            return await SearchTableAsync().ConfigureAwait(true);
        }

        IsBusy = true;
        Status = "Searching…";
        try
        {
            var query = BuildQuery();
            Eql = ToEql() ?? "This search cannot be written as EQL (a value contains a quote).";
            var found = await service.ExecuteAsync(query).ConfigureAwait(true);
            Networks.Clear();
            var number = 0;
            foreach (var network in found)
            {
                Networks.Add(new NetworkItem(++number, string.Join(", ", network.Entities.Select(e => string.IsNullOrEmpty(e.Label) ? e.Iri : e.Label)), network));
            }

            selectedNetwork = null;
            OnPropertyChanged(nameof(SelectedNetwork));
            ShowGraph();
            Status = string.Create(CultureInfo.InvariantCulture, $"{found.Count} network(s) found.");
            return true;
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or FormatException or HttpRequestException or InvalidOperationException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "Error: the store did not answer in time.";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Puts the chosen network, or all of them, on the canvas.</summary>
    /// <returns><see langword="true"/> when something was added.</returns>
    public async Task<bool> AddToCanvasAsync()
    {
        if (addToCanvas is null || Networks.Count == 0)
        {
            Status = Networks.Count == 0 ? "Search first." : "There is no canvas to add to.";
            return false;
        }

        IReadOnlyList<NetworkSearchResult> chosen = SelectedNetwork is { } one ? [one.Result] : [.. Networks.Select(n => n.Result)];
        Status = await addToCanvas(chosen).ConfigureAwait(true);
        return true;
    }

    private void ShowGraph() =>
        Graph = Networks.Count == 0 ? null : new GraphExplorer(SelectedNetwork is { } one ? [one.Result] : Networks.Select(n => n.Result));
}
