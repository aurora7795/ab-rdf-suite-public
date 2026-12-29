using System.Collections.ObjectModel;
using System.Globalization;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Dml;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.Model;
using AbRdfSuite.Ariadne.NetworkSearch;

namespace AbRdfSuite.AppCore;

/// <summary>An entity on the canvas.</summary>
public sealed class CanvasNode : ObservableObject
{
    private string label = string.Empty;
    private double x;
    private double y;
    private IReadOnlyList<(string Name, string Value)> attributes = [];

    /// <summary>Initializes a new instance of the <see cref="CanvasNode"/> class.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <param name="typeName">The local name of its entity type.</param>
    public CanvasNode(string entityNamespace, string uid, string typeName)
    {
        Namespace = entityNamespace;
        Uid = uid;
        TypeName = typeName;
    }

    /// <summary>Gets the namespace of the entity.</summary>
    public string Namespace { get; }

    /// <summary>Gets the entity identifier.</summary>
    public string Uid { get; }

    /// <summary>Gets the full IRI, which is also the key on the canvas.</summary>
    public string Id => Namespace + Uid;

    /// <summary>Gets the local name of the entity type.</summary>
    public string TypeName { get; }

    /// <summary>Gets or sets the text shown on the node.</summary>
    public string Label
    {
        get => label;
        set => SetProperty(ref label, value);
    }

    /// <summary>Gets or sets the centre, horizontally.</summary>
    public double X
    {
        get => x;
        set => SetProperty(ref x, value);
    }

    /// <summary>Gets or sets the centre, vertically.</summary>
    public double Y
    {
        get => y;
        set => SetProperty(ref y, value);
    }

    /// <summary>Gets or sets the attribute values, without the label.</summary>
    public IReadOnlyList<(string Name, string Value)> Attributes
    {
        get => attributes;
        set => SetProperty(ref attributes, value);
    }
}

/// <summary>A link on the canvas.</summary>
/// <param name="FromId">The IRI of the entity it starts at.</param>
/// <param name="ToId">The IRI of the entity it ends at.</param>
/// <param name="LinkNamespace">The namespace of the link type.</param>
/// <param name="LinkName">The local name of the link type.</param>
public sealed record CanvasEdge(string FromId, string ToId, string LinkNamespace, string LinkName);

/// <summary>
/// State of the Morse canvas: the entities and links being looked at, a palette of the types in the store, and the
/// operations that change the store (add, edit, delete, link, expand). It holds no UI types.
/// </summary>
public sealed class EntityCanvasViewModel : ObservableObject
{
    private readonly HashSet<CanvasNode> marked = [];
    private readonly IStoreConnector connector;
    private readonly DmlService dml;
    private readonly SchemaEditor schema;
    private readonly string defaultNamespace;
    private SchemaSnapshot snapshot = new([], []);
    private CanvasNode? selectedNode;
    private CanvasEdge? selectedEdge;
    private EntityTypeInfo? selectedType;
    private string status = "Press Refresh to load the types, then pick one to add an entity.";
    private bool isBusy;
    private string? currentViewPath;

    /// <summary>Initializes a new instance of the <see cref="EntityCanvasViewModel"/> class.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="defaultNamespace">The namespace of new entities and types. An absolute IRI ending in <c>/</c> or <c>#</c>.</param>
    /// <param name="images">The pictures of entity types, or <see langword="null"/> for none.</param>
    /// <param name="recents">The list of recently used view files, or <see langword="null"/> for none.</param>
    public EntityCanvasViewModel(IStoreConnector connector, string defaultNamespace, TypeImageStore? images = null, RecentFiles? recents = null)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultNamespace);
        this.connector = connector;
        dml = new DmlService(connector);
        schema = new SchemaEditor(connector, defaultNamespace);
        this.defaultNamespace = defaultNamespace;
        Images = images;
        Recents = recents;
    }

    /// <summary>Gets the recently used view files, or <see langword="null"/>.</summary>
    public RecentFiles? Recents { get; }

    /// <summary>Gets the file of the view on the canvas, or <see langword="null"/> when it has not been saved or opened.</summary>
    public string? CurrentViewPath
    {
        get => currentViewPath;
        private set => SetProperty(ref currentViewPath, value);
    }

    /// <summary>Gets the pictures of entity types, or <see langword="null"/>.</summary>
    public TypeImageStore? Images { get; }

    /// <summary>Gets the entity types, for the palette.</summary>
    public ObservableCollection<EntityTypeInfo> Palette { get; } = [];

    /// <summary>Gets the entities on the canvas.</summary>
    public ObservableCollection<CanvasNode> Nodes { get; } = [];

    /// <summary>Gets the links on the canvas.</summary>
    public ObservableCollection<CanvasEdge> Edges { get; } = [];

    /// <summary>Gets the link types in the store.</summary>
    public IReadOnlyList<LinkTypeInfo> LinkTypes => snapshot.LinkTypes;

    /// <summary>Gets or sets the type picked in the palette.</summary>
    public EntityTypeInfo? SelectedType
    {
        get => selectedType;
        set => SetProperty(ref selectedType, value);
    }

    /// <summary>Gets the selected entity.</summary>
    public CanvasNode? SelectedNode
    {
        get => selectedNode;
        private set => SetProperty(ref selectedNode, value);
    }

    /// <summary>Gets the entities marked together, for example with a rectangle, which move as a group.</summary>
    public IReadOnlyCollection<CanvasNode> Marked => marked;

    /// <summary>Gets the selected link.</summary>
    public CanvasEdge? SelectedEdge
    {
        get => selectedEdge;
        private set => SetProperty(ref selectedEdge, value);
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

    /// <summary>Finds the type of a node in the palette.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The type, or <see langword="null"/> when the type has been deleted.</returns>
    public EntityTypeInfo? TypeOf(CanvasNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Palette.FirstOrDefault(t => t.Name == node.TypeName);
    }

    /// <summary>Reads the entity types and link types from the store.</summary>
    /// <returns>A task that completes when the palette is filled.</returns>
    public async Task RefreshAsync()
    {
        await LoadSchemaAsync().ConfigureAwait(true);
        await SyncPicturesAsync().ConfigureAwait(true);
    }

    /// <summary>Raised when pictures fetched from the store changed what is on this computer, so the client can draw them.</summary>
    public event EventHandler? PicturesChanged;

    private Task<bool> LoadSchemaAsync() => RunAsync(async () =>
    {
        snapshot = await schema.LoadAsync().ConfigureAwait(true);
        var keep = SelectedType?.Name;
        Palette.Clear();
        foreach (var type in snapshot.EntityTypes)
        {
            Palette.Add(type);
        }

        SelectedType = Palette.FirstOrDefault(t => t.Name == keep);
        OnPropertyChanged(nameof(LinkTypes));
        return string.Create(CultureInfo.InvariantCulture, $"{Palette.Count} entity type(s), {snapshot.LinkTypes.Count} link type(s).");
    });

    /// <summary>Gives an entity type a picture, on this computer and in the store.</summary>
    /// <param name="type">The entity type.</param>
    /// <param name="picturePath">The picture file.</param>
    /// <returns><see langword="true"/> when the picture was set; the store may refuse a large one, in which case the picture is not set anywhere.</returns>
    public async Task<bool> SetTypeImageAsync(EntityTypeInfo type, string picturePath)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (Images is not { } images)
        {
            return false;
        }

        try
        {
            await TypeImageSync.PushAsync(connector, type.Namespace + type.Name, picturePath).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or StoreException or HttpRequestException or OperationCanceledException)
        {
            Status = "Error: " + (ex is OperationCanceledException ? "the store did not answer in time." : ex.Message);
            return false;
        }

        images.Set(type.Namespace + type.Name, picturePath);
        Status = $"Picture set for {type.Name}, and kept in the store.";
        return true;
    }

    /// <summary>Removes the picture of an entity type, on this computer and in the store.</summary>
    /// <param name="type">The entity type.</param>
    /// <returns>A task that completes when the picture is gone.</returns>
    public async Task ClearTypeImageAsync(EntityTypeInfo type)
    {
        ArgumentNullException.ThrowIfNull(type);
        Images?.Remove(type.Namespace + type.Name);
        try
        {
            await TypeImageSync.RemoveAsync(connector, type.Namespace + type.Name).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is StoreException or HttpRequestException or OperationCanceledException)
        {
            Status = "The picture was removed here, but the store did not answer: " + (ex is OperationCanceledException ? "timed out." : ex.Message);
        }
    }

    private async Task SyncPicturesAsync()
    {
        if (Images is not { } images)
        {
            return;
        }

        try
        {
            var (fetched, sent) = await TypeImageSync.SyncAsync(connector, images, Palette.Select(t => t.Namespace + t.Name)).ConfigureAwait(true);
            if (fetched + sent > 0)
            {
                Status += string.Create(CultureInfo.InvariantCulture, $" Pictures: {fetched} fetched from the store, {sent} sent to it.");
            }

            if (fetched > 0)
            {
                PicturesChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex) when (ex is StoreException or HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Status += " Pictures were not synchronised: " + (ex is OperationCanceledException ? "the store did not answer in time." : ex.Message);
        }
    }

    /// <summary>Creates an entity in the store and puts it on the canvas.</summary>
    /// <param name="form">The filled-in form.</param>
    /// <param name="x">The centre of the node, horizontally; <see langword="null"/> picks a free place.</param>
    /// <param name="y">The centre of the node, vertically.</param>
    /// <returns><see langword="true"/> when the entity was created.</returns>
    public Task<bool> AddEntityAsync(EntityFormViewModel form, double? x = null, double? y = null)
    {
        ArgumentNullException.ThrowIfNull(form);
        return RunAsync(async () =>
        {
            Check(form);
            var entity = new AriadneEntity { NamespaceParam = defaultNamespace, EntityTypeName = form.Type.Name, EntityLabel = DefaultLabel(form) };
            foreach (var field in form.Fields.Where(f => !string.IsNullOrWhiteSpace(f.Text)))
            {
                entity.Attributes.Add(new AriadneEntityAttribute(defaultNamespace, field.Name, field.Text.Trim()));
            }

            var uid = await dml.Entities.AddAsync(entity).ConfigureAwait(true);
            var node = await LoadNodeAsync(defaultNamespace, uid).ConfigureAwait(true);
            Place(node, x, y);
            Nodes.Add(node);
            Select(node);
            return "Added " + node.Label + ".";
        });
    }

    /// <summary>Changes the values of an entity in the store and on the canvas.</summary>
    /// <param name="form">The form, made from the node being edited.</param>
    /// <returns><see langword="true"/> when the entity was changed.</returns>
    public Task<bool> UpdateEntityAsync(EntityFormViewModel form)
    {
        ArgumentNullException.ThrowIfNull(form);
        var node = form.Existing ?? throw new InvalidOperationException("The form is not for an existing entity.");
        return RunAsync(async () =>
        {
            Check(form);
            foreach (var field in form.Fields.Where(f => f.Text.Trim() != f.Original))
            {
                if (string.IsNullOrWhiteSpace(field.Text))
                {
                    await dml.Attributes.DeleteAsync(node.Namespace, node.Uid, field.Name).ConfigureAwait(true);
                }
                else
                {
                    await dml.Attributes.SetAsync(node.Namespace, node.Uid, new AriadneEntityAttribute(defaultNamespace, field.Name, field.Text.Trim())).ConfigureAwait(true);
                }
            }

            var labelEdited = form.Label.Trim() != form.OriginalLabel;
            var labelWasAutomatic = form.OriginalLabel == DerivedLabel(form.Type.Name, form.Fields.Select(f => (f.DataType, f.Original)));
            if (labelEdited)
            {
                await dml.Attributes.SetLabelAsync(node.Namespace, node.Uid, DefaultLabel(form)).ConfigureAwait(true);
            }
            else if (labelWasAutomatic)
            {
                // The label was made from the values, so it follows them when they change.
                var derived = DerivedLabel(form.Type.Name, form.Fields.Select(f => (f.DataType, f.Text)));
                if (derived != form.OriginalLabel)
                {
                    await dml.Attributes.SetLabelAsync(node.Namespace, node.Uid, derived).ConfigureAwait(true);
                }
            }

            var fresh = await LoadNodeAsync(node.Namespace, node.Uid).ConfigureAwait(true);
            node.Label = fresh.Label;
            node.Attributes = fresh.Attributes;
            OnPropertyChanged(nameof(SelectedNode));
            return "Saved " + node.Label + ".";
        });
    }

    /// <summary>Deletes the selected entity or link from the store and the canvas.</summary>
    /// <returns><see langword="true"/> when something was deleted.</returns>
    public async Task<bool> DeleteSelectedAsync()
    {
        if (SelectedNode is { } node)
        {
            return await RunAsync(async () =>
            {
                await dml.Entities.DeleteAsync(node.Namespace, node.Uid).ConfigureAwait(true);
                foreach (var edge in Edges.Where(e => e.FromId == node.Id || e.ToId == node.Id).ToList())
                {
                    Edges.Remove(edge);
                }

                Nodes.Remove(node);
                Select((CanvasNode?)null);
                return "Deleted " + node.Label + " and its links.";
            }).ConfigureAwait(true);
        }

        if (SelectedEdge is { } edge)
        {
            return await RunAsync(async () =>
            {
                await dml.Links.DeleteAsync(ToLink(edge)).ConfigureAwait(true);
                Edges.Remove(edge);
                Select((CanvasNode?)null);
                return "Deleted the " + edge.LinkName + " link.";
            }).ConfigureAwait(true);
        }

        Status = "Select an entity or a link first.";
        return false;
    }

    /// <summary>Gives the link types that may join two entities, in the order they are listed.</summary>
    /// <param name="from">The entity the link would start at.</param>
    /// <param name="to">The entity it would end at.</param>
    /// <returns>The link types whose domain and range allow it; direction is ignored for two-way types.</returns>
    public IReadOnlyList<LinkTypeInfo> LinkChoices(CanvasNode from, CanvasNode to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        static bool Fits(IReadOnlyList<string> allowed, string type) => allowed.Count == 0 || allowed.Contains(type);
        return [.. snapshot.LinkTypes.Where(l =>
            (Fits(l.Domains, from.TypeName) && Fits(l.Ranges, to.TypeName))
            || (!l.IsDirectional && Fits(l.Domains, to.TypeName) && Fits(l.Ranges, from.TypeName)))];
    }

    /// <summary>Shows a message in the status line.</summary>
    /// <param name="message">The message.</param>
    public void Tell(string message) => Status = message;

    /// <summary>Says in the status line why two entities cannot be linked.</summary>
    /// <param name="from">The entity the link would start at.</param>
    /// <param name="to">The entity it would end at.</param>
    public void ReportNoLink(CanvasNode from, CanvasNode to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        Status = $"No link type joins a {from.TypeName} to a {to.TypeName}. Add one in the Types tab.";
    }

    /// <summary>Creates a link in the store and draws it.</summary>
    /// <param name="from">The entity it starts at.</param>
    /// <param name="to">The entity it ends at.</param>
    /// <param name="linkType">The link type.</param>
    /// <returns><see langword="true"/> when the link was created.</returns>
    public Task<bool> LinkAsync(CanvasNode from, CanvasNode to, LinkTypeInfo linkType)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(linkType);
        return RunAsync(async () =>
        {
            var edge = new CanvasEdge(from.Id, to.Id, linkType.Namespace, linkType.Name);
            await dml.Links.AddAsync(ToLink(edge)).ConfigureAwait(true);
            Edges.Add(edge);
            SelectEdge(edge);
            return $"Linked {from.Label} {linkType.Name} {to.Label}.";
        });
    }

    /// <summary>Shows the neighbours of an entity: reads its links from the store and adds the entities and links not yet on the canvas.</summary>
    /// <param name="node">The entity to expand.</param>
    /// <returns><see langword="true"/> when the store was read; the status says how many entities were added.</returns>
    public Task<bool> ExpandAsync(CanvasNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return RunAsync(async () =>
        {
            var links = (await dml.Links.GetFromLinksAsync(node.Namespace, node.Uid).ConfigureAwait(true))
                .Concat(await dml.Links.GetToLinksAsync(node.Namespace, node.Uid).ConfigureAwait(true))
                .ToList();
            var added = 0;
            foreach (var link in links)
            {
                var edge = new CanvasEdge(link.FromNamespace + link.FromUid, link.ToNamespace + link.ToUid, link.NamespaceParam, link.LinkDescription);
                var otherId = edge.FromId == node.Id ? edge.ToId : edge.FromId;
                if (Nodes.All(n => n.Id != otherId))
                {
                    var otherNamespace = edge.FromId == node.Id ? link.ToNamespace : link.FromNamespace;
                    var otherUid = edge.FromId == node.Id ? link.ToUid : link.FromUid;
                    CanvasNode other;
                    try
                    {
                        other = await LoadNodeAsync(otherNamespace, otherUid).ConfigureAwait(true);
                    }
                    catch (AriadneRecordMissingException)
                    {
                        continue;
                    }

                    var angle = 2 * Math.PI * added / Math.Max(links.Count, 1);
                    other.X = node.X + (190 * Math.Cos(angle));
                    other.Y = node.Y + (130 * Math.Sin(angle));
                    Nodes.Add(other);
                    added++;
                }

                if (!Edges.Contains(edge))
                {
                    Edges.Add(edge);
                }
            }

            return string.Create(CultureInfo.InvariantCulture, $"Added {added} entities around {node.Label}.");
        });
    }

    /// <summary>Writes the canvas as an SVG picture.</summary>
    /// <param name="path">The file.</param>
    /// <returns><see langword="true"/> when the file was written.</returns>
    public bool ExportSvg(string path)
    {
        try
        {
            File.WriteAllText(path, CanvasExport.ToSvg([.. Nodes], [.. Edges]));
            Status = "Exported the canvas to " + Path.GetFileName(path) + ".";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }
    }

    /// <summary>Writes the statements of the entities on the canvas, as N-Triples or CSV by the file's extension (<c>.csv</c> is CSV).</summary>
    /// <param name="path">The file.</param>
    /// <returns><see langword="true"/> when the file was written.</returns>
    public async Task<bool> ExportTriplesAsync(string path)
    {
        try
        {
            var triples = await CanvasExport.ReadTriplesAsync(connector, [.. Nodes]).ConfigureAwait(true);
            var csv = string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase);
            await File.WriteAllTextAsync(path, csv ? CanvasExport.ToCsv(triples) : CanvasExport.ToNTriples(triples), new System.Text.UTF8Encoding(false)).ConfigureAwait(true);
            Status = string.Create(CultureInfo.InvariantCulture, $"Exported {triples.Count} statements to {Path.GetFileName(path)}.");
            return true;
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or HttpRequestException or IOException or UnauthorizedAccessException)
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
    }

    /// <summary>Puts the entities of network search results on the canvas, with the links between them.</summary>
    /// <param name="networks">The networks.</param>
    /// <returns>A sentence saying what was added. Failures are returned in the same sentence and shown in the status line.</returns>
    public async Task<string> AddNetworksAsync(IReadOnlyList<NetworkSearchResult> networks)
    {
        ArgumentNullException.ThrowIfNull(networks);
        var before = Nodes.Count;
        await RunAsync(async () =>
        {
            foreach (var entity in networks.SelectMany(n => n.Entities).DistinctBy(e => e.Iri))
            {
                if (Nodes.Any(n => n.Id == entity.Iri))
                {
                    continue;
                }

                var (entityNamespace, uid) = Split(entity.Iri);
                try
                {
                    var node = await LoadNodeAsync(entityNamespace, uid).ConfigureAwait(true);
                    Place(node, null, null);
                    Nodes.Add(node);
                }
                catch (AriadneRecordMissingException)
                {
                    // Deleted since the search; the rest is still worth showing.
                }
            }

            foreach (var link in networks.SelectMany(n => n.Links).Distinct())
            {
                var edge = new CanvasEdge(link.FromIri, link.ToIri, defaultNamespace, link.Description);
                if (Nodes.Any(n => n.Id == edge.FromId) && Nodes.Any(n => n.Id == edge.ToId) && !Edges.Contains(edge))
                {
                    Edges.Add(edge);
                }
            }

            if (before == 0)
            {
                Layout();
            }

            return string.Create(CultureInfo.InvariantCulture, $"Added {Nodes.Count - before} entities to the canvas.");
        }).ConfigureAwait(true);
        return Status;
    }

    /// <summary>Puts an entity that is already in the store on the canvas.</summary>
    /// <param name="entityNamespace">The namespace of the entity.</param>
    /// <param name="uid">The entity identifier.</param>
    /// <returns><see langword="true"/> when it was found and added or was already there.</returns>
    public Task<bool> AddExistingAsync(string entityNamespace, string uid) => RunAsync(async () =>
    {
        var id = entityNamespace + uid;
        if (Nodes.FirstOrDefault(n => n.Id == id) is { } there)
        {
            Select(there);
            return "Already on the canvas.";
        }

        var node = await LoadNodeAsync(entityNamespace, uid).ConfigureAwait(true);
        Place(node, null, null);
        Nodes.Add(node);
        Select(node);
        return "Added " + node.Label + ".";
    });

    /// <summary>Writes the entities on the canvas and their places to a view file.</summary>
    /// <param name="path">The file.</param>
    /// <returns><see langword="true"/> when the file was written.</returns>
    public bool SaveView(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            var name = Path.GetFileNameWithoutExtension(path);
            ViewFile.Save(path, new SavedView(name, [.. Nodes.Select(n => new ViewEntity(n.Id, Math.Round(n.X, 1), Math.Round(n.Y, 1)))]));
            CurrentViewPath = path;
            Recents?.Add(path);
            Status = string.Create(CultureInfo.InvariantCulture, $"Saved {Nodes.Count} entities to {Path.GetFileName(path)}.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }
    }

    /// <summary>Replaces the canvas with a saved view: reads each entity and the links between them from the store.</summary>
    /// <param name="path">The view file.</param>
    /// <returns><see langword="true"/> when the file was read; entities that no longer exist are skipped and counted in the status.</returns>
    public async Task<bool> OpenViewAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        SavedView view;
        bool legacy;
        try
        {
            legacy = ViewFile.IsLegacy(path);
            view = ViewFile.Load(path);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }

        return await RunAsync(async () =>
        {
            Clear();
            var missing = 0;
            foreach (var entry in view.Entities)
            {
                var (entityNamespace, uid) = Split(entry.Id);
                try
                {
                    var node = await LoadNodeAsync(entityNamespace, uid).ConfigureAwait(true);
                    node.X = entry.X;
                    node.Y = entry.Y;
                    Nodes.Add(node);
                }
                catch (Exception ex) when (ex is AriadneRecordMissingException or ArgumentException)
                {
                    missing++;
                }
            }

            foreach (var node in Nodes.ToList())
            {
                foreach (var link in await dml.Links.GetFromLinksAsync(node.Namespace, node.Uid).ConfigureAwait(true))
                {
                    var edge = new CanvasEdge(link.FromNamespace + link.FromUid, link.ToNamespace + link.ToUid, link.NamespaceParam, link.LinkDescription);
                    if (Nodes.Any(n => n.Id == edge.ToId) && !Edges.Contains(edge))
                    {
                        Edges.Add(edge);
                    }
                }
            }

            CurrentViewPath = legacy ? null : path;
            Recents?.Add(path);
            var note = missing > 0 ? string.Create(CultureInfo.InvariantCulture, $" {missing} no longer exist in the store.") : string.Empty;
            note += legacy ? " This is a view from the first Morse; Save view asks for a new file." : string.Empty;
            return string.Create(CultureInfo.InvariantCulture, $"Opened {Path.GetFileName(path)}: {Nodes.Count} entities, {Edges.Count} links.") + note;
        }).ConfigureAwait(true);
    }

    /// <summary>Empties the canvas. The store is not touched.</summary>
    public void Clear()
    {
        Edges.Clear();
        Nodes.Clear();
        CurrentViewPath = null;
        Select((CanvasNode?)null);
        Status = "Canvas cleared.";
    }

    /// <summary>Moves the nodes into a tidy layout (MSAGL).</summary>
    public void Layout()
    {
        foreach (var (node, x, y) in PlanLayout())
        {
            node.X = x;
            node.Y = y;
        }
    }

    /// <summary>Works out a tidy layout without moving anything, so that the move can be animated.</summary>
    /// <returns>Each node with the place the layout gives it; empty when the canvas is empty.</returns>
    public IReadOnlyList<(CanvasNode Node, double X, double Y)> PlanLayout()
    {
        if (Nodes.Count == 0)
        {
            return [];
        }

        var entities = Nodes.Select(n => new NetworkResultEntity(n.Id, n.Label)).ToList();
        var links = Edges.Select(e => new NetworkResultLink(e.FromId, e.ToId, e.LinkName)).ToList();
        var drawing = GraphLayout.Layout([new NetworkSearchResult(entities, links)], GraphLayout.Options.Canvas);
        var plan = drawing.Nodes.Select(placed => (Nodes.First(n => n.Id == placed.Id), placed.X + 70, placed.Y + 40)).ToList();
        Status = "Laid out " + Nodes.Count.ToString(CultureInfo.InvariantCulture) + " entities.";
        return plan;
    }

    /// <summary>Selects an entity.</summary>
    /// <param name="node">The entity, or <see langword="null"/> to clear.</param>
    public void Select(CanvasNode? node)
    {
        ClearMarks();
        SelectedEdge = null;
        SelectedNode = node;
    }

    /// <summary>Finds the entities whose boxes touch a rectangle.</summary>
    /// <param name="x1">One corner, horizontally.</param>
    /// <param name="y1">One corner, vertically.</param>
    /// <param name="x2">The opposite corner, horizontally.</param>
    /// <param name="y2">The opposite corner, vertically.</param>
    /// <returns>The entities inside or touched by the rectangle.</returns>
    public IReadOnlyList<CanvasNode> NodesIn(double x1, double y1, double x2, double y2)
    {
        var (left, right) = (Math.Min(x1, x2), Math.Max(x1, x2));
        var (top, bottom) = (Math.Min(y1, y2), Math.Max(y1, y2));
        return
        [
            .. Nodes.Where(n => n.X + (EdgeGeometry.WidthOf(n) / 2) >= left && n.X - (EdgeGeometry.WidthOf(n) / 2) <= right
                && n.Y + (EdgeGeometry.BoxHeight / 2) >= top && n.Y - (EdgeGeometry.BoxHeight / 2) <= bottom),
        ];
    }

    /// <summary>Marks entities as a group, replacing any earlier marks and clearing the selection.</summary>
    /// <param name="nodes">The entities to mark.</param>
    public void Mark(IEnumerable<CanvasNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var next = nodes.Where(Nodes.Contains).ToList();
        SelectedEdge = null;
        SelectedNode = null;
        marked.Clear();
        marked.UnionWith(next);
        OnPropertyChanged(nameof(Marked));
        Status = next.Count == 0 ? "Nothing in the rectangle." : next.Count.ToString(CultureInfo.InvariantCulture) + " marked. Drag one to move them together.";
    }

    /// <summary>Clears the marks.</summary>
    public void ClearMarks()
    {
        if (marked.Count > 0)
        {
            marked.Clear();
            OnPropertyChanged(nameof(Marked));
        }
    }

    /// <summary>Moves every marked entity by the same amount, stopping at the top and left edges of the canvas.</summary>
    /// <param name="dx">The move, horizontally.</param>
    /// <param name="dy">The move, vertically.</param>
    public void MoveMarked(double dx, double dy)
    {
        if (marked.Count == 0)
        {
            return;
        }

        dx = Math.Max(dx, -marked.Min(n => n.X - (EdgeGeometry.WidthOf(n) / 2)));
        dy = Math.Max(dy, -marked.Min(n => n.Y - (EdgeGeometry.BoxHeight / 2)));
        foreach (var node in marked)
        {
            node.X += dx;
            node.Y += dy;
        }
    }

    /// <summary>Selects a link.</summary>
    /// <param name="edge">The link, or <see langword="null"/> to clear.</param>
    public void SelectEdge(CanvasEdge? edge)
    {
        SelectedNode = null;
        SelectedEdge = edge;
    }

    private static string DefaultLabel(EntityFormViewModel form)
    {
        if (!string.IsNullOrWhiteSpace(form.Label))
        {
            return form.Label.Trim();
        }

        return DerivedLabel(form.Type.Name, form.Fields.Select(f => (f.DataType, f.Text)));
    }

    private static string DerivedLabel(string typeName, IEnumerable<(string DataType, string Text)> values)
    {
        var filled = values.Where(f => !string.IsNullOrWhiteSpace(f.Text)).ToList();
        var first = filled.FirstOrDefault(f => f.DataType == "string");
        if (first.Text is null)
        {
            first = filled.FirstOrDefault();
        }

        return first.Text is null ? typeName : first.Text.Trim();
    }

    private static void Check(EntityFormViewModel form)
    {
        if (form.Validate() is { } problem)
        {
            throw new FormatException(problem);
        }
    }

    private static AriadneLink ToLink(CanvasEdge edge)
    {
        var (fromNamespace, fromUid) = Split(edge.FromId);
        var (toNamespace, toUid) = Split(edge.ToId);
        return new AriadneLink(fromNamespace, fromUid, toNamespace, toUid, edge.LinkNamespace, edge.LinkName);
    }

    private static (string Namespace, string Uid) Split(string iri) => EntityIris.Split(iri);

    private async Task<CanvasNode> LoadNodeAsync(string entityNamespace, string uid)
    {
        var entity = await dml.Entities.GetByIdAsync(entityNamespace, uid).ConfigureAwait(true);
        var values = entity.Attributes.Select(a => (a.AttributeName, a.Value ?? string.Empty)).OrderBy(a => a.AttributeName, StringComparer.Ordinal).ToList();
        return new CanvasNode(entityNamespace, uid, entity.EntityTypeName)
        {
            Label = !string.IsNullOrEmpty(entity.EntityLabel) ? entity.EntityLabel : (values.Count > 0 ? values[0].Item2 : entity.EntityTypeName),
            Attributes = values,
        };
    }

    private void Place(CanvasNode node, double? x, double? y)
    {
        if (x is not null && y is not null)
        {
            node.X = x.Value;
            node.Y = y.Value;
            return;
        }

        var slot = Nodes.Count;
        node.X = 90 + (170 * (slot % 5));
        node.Y = 60 + (100 * (slot / 5));
    }

    private async Task<bool> RunAsync(Func<Task<string>> action)
    {
        if (IsBusy)
        {
            return false;
        }

        IsBusy = true;
        Status = "Working…";
        try
        {
            Status = await action().ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is AriadneGeneralException or StoreException or FormatException or HttpRequestException or InvalidOperationException)
        {
            Status = "Error: " + ex.Message;
            return false;
        }
        catch (OperationCanceledException)
        {
            // An HTTP timeout surfaces as a cancellation; say so instead of letting it escape an event handler.
            Status = "Error: the store did not answer in time.";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
