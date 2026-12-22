using System.Collections.ObjectModel;
using AbRdfSuite.Ariadne.NetworkSearch;

namespace AbRdfSuite.AppCore;

/// <summary>A link type in the graph's filter list.</summary>
public sealed class LinkFilter : ObservableObject
{
    private bool isEnabled = true;

    /// <summary>Initializes a new instance of the <see cref="LinkFilter"/> class.</summary>
    /// <param name="name">The link description.</param>
    public LinkFilter(string name) => Name = name;

    /// <summary>Gets the link description.</summary>
    public string Name { get; }

    /// <summary>Gets or sets a value indicating whether links of this type are drawn and followed.</summary>
    public bool IsEnabled
    {
        get => isEnabled;
        set => SetProperty(ref isEnabled, value);
    }
}

/// <summary>
/// State of the graph view of network search results: which nodes are shown, which link types are on, and the laid-out
/// drawing. A large result starts with one node; expanding a node reveals its neighbours.
/// </summary>
public sealed class GraphExplorer : ObservableObject
{
    /// <summary>The number of entities up to which everything is shown at once.</summary>
    public const int ShowAllUpTo = 40;

    private readonly Dictionary<string, string> labels = new(StringComparer.Ordinal);
    private readonly List<NetworkResultLink> links = [];
    private readonly HashSet<string> visible = new(StringComparer.Ordinal);
    private GraphDrawing drawing = new([], [], 0, 0);
    private string? selected;

    /// <summary>Initializes a new instance of the <see cref="GraphExplorer"/> class.</summary>
    /// <param name="networks">The networks of a search; they are merged by entity identifier.</param>
    public GraphExplorer(IEnumerable<NetworkSearchResult> networks)
    {
        ArgumentNullException.ThrowIfNull(networks);
        foreach (var network in networks)
        {
            foreach (var entity in network.Entities)
            {
                labels[entity.Iri] = string.IsNullOrEmpty(entity.Label) ? Tail(entity.Iri) : entity.Label;
            }

            foreach (var link in network.Links)
            {
                if (!links.Contains(link))
                {
                    links.Add(link);
                }
            }
        }

        foreach (var name in links.Select(l => l.Description).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var filter = new LinkFilter(name);
            filter.PropertyChanged += (_, _) => Rebuild();
            LinkTypes.Add(filter);
        }

        Reset();
    }

    /// <summary>Gets the link types and whether each is on.</summary>
    public ObservableCollection<LinkFilter> LinkTypes { get; } = [];

    /// <summary>Gets the laid-out graph of what is visible.</summary>
    public GraphDrawing Drawing
    {
        get => drawing;
        private set => SetProperty(ref drawing, value);
    }

    /// <summary>Gets the selected node's identifier.</summary>
    public string? Selected
    {
        get => selected;
        private set => SetProperty(ref selected, value);
    }

    /// <summary>Gets the number of entities in the whole result.</summary>
    public int TotalEntities => labels.Count;

    /// <summary>Gets the number of entities shown.</summary>
    public int VisibleEntities => visible.Count;

    /// <summary>Gets the label of an entity.</summary>
    /// <param name="id">The entity identifier.</param>
    /// <returns>The label, or the identifier when unknown.</returns>
    public string LabelOf(string id) => labels.GetValueOrDefault(id, id);

    /// <summary>Selects a node, or clears the selection.</summary>
    /// <param name="id">The node, or <see langword="null"/>.</param>
    public void Select(string? id) => Selected = id is not null && visible.Contains(id) ? id : null;

    /// <summary>Shows the neighbours of a node over the link types that are on.</summary>
    /// <param name="id">The node to expand.</param>
    /// <returns>The number of nodes that were added.</returns>
    public int Expand(string id)
    {
        var before = visible.Count;
        foreach (var link in EnabledLinks())
        {
            if (link.FromIri == id)
            {
                AddIfKnown(link.ToIri);
            }
            else if (link.ToIri == id)
            {
                AddIfKnown(link.FromIri);
            }
        }

        Rebuild();
        return visible.Count - before;
    }

    /// <summary>Shows every entity.</summary>
    public void ShowAll()
    {
        visible.UnionWith(labels.Keys);
        Rebuild();
    }

    /// <summary>Goes back to the first view: everything for a small result, otherwise the best-connected node.</summary>
    public void Reset()
    {
        visible.Clear();
        if (labels.Count <= ShowAllUpTo)
        {
            visible.UnionWith(labels.Keys);
        }
        else
        {
            var start = labels.Keys.OrderByDescending(k => links.Count(l => l.FromIri == k || l.ToIri == k)).ThenBy(k => k, StringComparer.Ordinal).First();
            visible.Add(start);
        }

        Selected = null;
        Rebuild();
    }

    private static string Tail(string iri)
    {
        var cut = iri.LastIndexOfAny(['/', '#']);
        return cut >= 0 && cut < iri.Length - 1 ? iri[(cut + 1)..] : iri;
    }

    private IEnumerable<NetworkResultLink> EnabledLinks()
    {
        var on = LinkTypes.Where(f => f.IsEnabled).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        return links.Where(l => on.Contains(l.Description));
    }

    private void AddIfKnown(string id)
    {
        if (labels.ContainsKey(id))
        {
            visible.Add(id);
        }
    }

    private void Rebuild()
    {
        var shown = EnabledLinks().Where(l => visible.Contains(l.FromIri) && visible.Contains(l.ToIri)).ToList();
        var entities = visible.Select(id => new NetworkResultEntity(id, labels[id])).ToList();
        Drawing = GraphLayout.Layout([new NetworkSearchResult(entities, shown)]);
        if (Selected is not null && !visible.Contains(Selected))
        {
            Selected = null;
        }

        OnPropertyChanged(nameof(VisibleEntities));
    }
}
