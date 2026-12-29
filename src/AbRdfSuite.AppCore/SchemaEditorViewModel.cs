using System.Collections.ObjectModel;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;

namespace AbRdfSuite.AppCore;

/// <summary>One attribute row in the entity type form.</summary>
public sealed class AttributeRow : ObservableObject
{
    private string name;
    private string dataType;

    /// <summary>Initializes a new instance of the <see cref="AttributeRow"/> class.</summary>
    /// <param name="originalName">The name in the store, or empty for a new attribute.</param>
    /// <param name="name">The name shown.</param>
    /// <param name="dataType">The data type shown.</param>
    public AttributeRow(string originalName, string name, string dataType)
    {
        OriginalName = originalName;
        this.name = name;
        this.dataType = dataType;
    }

    /// <summary>Gets the name the attribute has in the store, or empty for a new one.</summary>
    public string OriginalName { get; }

    /// <summary>Gets or sets the attribute name.</summary>
    public string Name
    {
        get => name;
        set => SetProperty(ref name, value);
    }

    /// <summary>Gets or sets the XSD data type.</summary>
    public string DataType
    {
        get => dataType;
        set => SetProperty(ref dataType, value);
    }

    internal AttributeDraft ToDraft() => new(OriginalName, Name, DataType);
}

/// <summary>State of the Types tab: the lists of entity and link types and the form for the selected one.</summary>
public sealed class SchemaEditorViewModel : ObservableObject
{
    private readonly SchemaEditor editor;
    private EntityTypeInfo? selectedEntityType;
    private LinkTypeInfo? selectedLinkType;
    private string entityName = string.Empty;
    private string entityParent = string.Empty;
    private string linkName = string.Empty;
    private bool linkIsDirectional = true;
    private string linkDomains = string.Empty;
    private string linkRanges = string.Empty;
    private string status = "Press Refresh to load the types.";
    private bool isBusy;

    /// <summary>Initializes a new instance of the <see cref="SchemaEditorViewModel"/> class.</summary>
    /// <param name="editor">Reads and changes the types.</param>
    public SchemaEditorViewModel(SchemaEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        this.editor = editor;
    }

    /// <summary>Gets the entity types.</summary>
    public ObservableCollection<EntityTypeInfo> EntityTypes { get; } = [];

    /// <summary>Gets the link types.</summary>
    public ObservableCollection<LinkTypeInfo> LinkTypes { get; } = [];

    /// <summary>Gets the attribute rows of the entity type form.</summary>
    public ObservableCollection<AttributeRow> Attributes { get; } = [];

    /// <summary>Gets the data types the form offers.</summary>
    public static IReadOnlyList<string> DataTypes => SchemaEditor.DataTypes;

    /// <summary>Gets or sets the selected entity type; <see langword="null"/> means the form is for a new one.</summary>
    public EntityTypeInfo? SelectedEntityType
    {
        get => selectedEntityType;
        set
        {
            if (SetProperty(ref selectedEntityType, value) && value is not null)
            {
                FillEntityForm(value);
            }
        }
    }

    /// <summary>Gets or sets the selected link type; <see langword="null"/> means the form is for a new one.</summary>
    public LinkTypeInfo? SelectedLinkType
    {
        get => selectedLinkType;
        set
        {
            if (SetProperty(ref selectedLinkType, value) && value is not null)
            {
                FillLinkForm(value);
            }
        }
    }

    /// <summary>Gets or sets the entity type name in the form.</summary>
    public string EntityName
    {
        get => entityName;
        set => SetProperty(ref entityName, value);
    }

    /// <summary>Gets or sets the parent type name in the form. Only used when creating.</summary>
    public string EntityParent
    {
        get => entityParent;
        set => SetProperty(ref entityParent, value);
    }

    /// <summary>Gets or sets the link type name in the form.</summary>
    public string LinkName
    {
        get => linkName;
        set => SetProperty(ref linkName, value);
    }

    /// <summary>Gets or sets a value indicating whether the link type has a direction.</summary>
    public bool LinkIsDirectional
    {
        get => linkIsDirectional;
        set => SetProperty(ref linkIsDirectional, value);
    }

    /// <summary>Gets or sets the link domains as a comma-separated list of entity type names.</summary>
    public string LinkDomains
    {
        get => linkDomains;
        set
        {
            if (SetProperty(ref linkDomains, value))
            {
                Rebuild(DomainChoices, value);
                OnPropertyChanged(nameof(DomainSummary));
            }
        }
    }

    /// <summary>Gets or sets the link ranges as a comma-separated list of entity type names.</summary>
    public string LinkRanges
    {
        get => linkRanges;
        set
        {
            if (SetProperty(ref linkRanges, value))
            {
                Rebuild(RangeChoices, value);
                OnPropertyChanged(nameof(RangeSummary));
            }
        }
    }

    /// <summary>Gets the entity types a link of the selected type may start at, to tick; a stored name with no type is listed too and marked missing.</summary>
    public ObservableCollection<TypeChoice> DomainChoices { get; } = [];

    /// <summary>Gets the entity types a link of the selected type may end at, to tick.</summary>
    public ObservableCollection<TypeChoice> RangeChoices { get; } = [];

    /// <summary>Gets a short text for the ticked "from" types.</summary>
    public string DomainSummary => Summarise(LinkDomains);

    /// <summary>Gets a short text for the ticked "to" types.</summary>
    public string RangeSummary => Summarise(LinkRanges);

    private static string Summarise(string names)
    {
        var list = Split(names);
        return list.Count == 0 ? "Any type" : string.Join(", ", list);
    }

    private void Rebuild(ObservableCollection<TypeChoice> choices, string names)
    {
        var chosen = Split(names).Distinct(StringComparer.Ordinal).ToList();
        foreach (var old in choices)
        {
            old.PropertyChanged -= OnChoiceChanged;
        }

        choices.Clear();
        foreach (var name in EntityTypes.Select(t => t.Name).Concat(chosen.Except(EntityTypes.Select(t => t.Name), StringComparer.Ordinal)))
        {
            var choice = new TypeChoice(name, chosen.Contains(name, StringComparer.Ordinal), isMissing: !EntityTypes.Any(t => t.Name == name));
            choice.PropertyChanged += OnChoiceChanged;
            choices.Add(choice);
        }
    }

    private void OnChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TypeChoice.IsSelected))
        {
            return;
        }

        if (sender is TypeChoice changed && DomainChoices.Contains(changed))
        {
            linkDomains = string.Join(", ", DomainChoices.Where(c => c.IsSelected).Select(c => c.Name));
            OnPropertyChanged(nameof(LinkDomains));
            OnPropertyChanged(nameof(DomainSummary));
        }
        else
        {
            linkRanges = string.Join(", ", RangeChoices.Where(c => c.IsSelected).Select(c => c.Name));
            OnPropertyChanged(nameof(LinkRanges));
            OnPropertyChanged(nameof(RangeSummary));
        }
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

    /// <summary>Reloads both lists from the store.</summary>
    /// <returns>A task that completes when the lists are filled.</returns>
    public Task RefreshAsync() => RunAsync("Loaded.", async () =>
    {
        var snapshot = await editor.LoadAsync().ConfigureAwait(true);
        var entityKey = SelectedEntityType?.Name;
        var linkKey = SelectedLinkType?.Name;
        Replace(EntityTypes, snapshot.EntityTypes);
        Replace(LinkTypes, snapshot.LinkTypes);
        Rebuild(DomainChoices, LinkDomains);
        Rebuild(RangeChoices, LinkRanges);
        SelectedEntityType = EntityTypes.FirstOrDefault(t => t.Name == entityKey);
        SelectedLinkType = LinkTypes.FirstOrDefault(t => t.Name == linkKey);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{EntityTypes.Count} entity type(s), {LinkTypes.Count} link type(s).");
    });

    /// <summary>Clears the entity type form so a new type can be entered.</summary>
    public void NewEntityType()
    {
        SelectedEntityType = null;
        EntityName = string.Empty;
        EntityParent = string.Empty;
        Attributes.Clear();
        Status = "Fill in the form and press Save.";
    }

    /// <summary>Adds an empty attribute row.</summary>
    public void AddAttribute() => Attributes.Add(new AttributeRow(string.Empty, string.Empty, "string"));

    /// <summary>Removes an attribute row. The attribute leaves the type when the type is saved.</summary>
    /// <param name="row">The row.</param>
    public void RemoveAttribute(AttributeRow row) => Attributes.Remove(row);

    /// <summary>Creates the type in the form, or applies the changes to the selected one.</summary>
    /// <returns>A task that completes when the store has applied the change and the lists are reloaded.</returns>
    public async Task SaveEntityTypeAsync()
    {
        var selected = SelectedEntityType;
        var name = EntityName.Trim();
        var rows = Attributes.Select(a => a.ToDraft()).ToList();
        if (await RunAsync("Saved " + name + ".", async () =>
        {
            if (selected is null)
            {
                await editor.CreateEntityTypeAsync(name, EntityParent, rows).ConfigureAwait(true);
            }
            else
            {
                await editor.AlterEntityTypeAsync(selected, name, rows).ConfigureAwait(true);
            }

            return "Saved " + name + ".";
        }).ConfigureAwait(true))
        {
            await RefreshAsync().ConfigureAwait(true);
            SelectedEntityType = EntityTypes.FirstOrDefault(t => t.Name == name);
            Status = "Saved " + name + ".";
        }
    }

    /// <summary>Words the question to ask before the selected entity type is deleted, saying what goes with it.</summary>
    /// <returns>The question, or <see langword="null"/> (with the reason in <see cref="Status"/>) when there is nothing to delete.</returns>
    public async Task<string?> DescribeEntityTypeDeletionAsync()
    {
        if (SelectedEntityType is not { } selected)
        {
            Status = "Select an entity type first.";
            return null;
        }

        string? question = null;
        var before = Status;
        await RunAsync(before, async () =>
        {
            var (entities, links) = await editor.CountEntityTypeUsageAsync(selected).ConfigureAwait(true);
            question = entities == 0
                ? $"Delete the type {selected.Name}? It has no entities."
                : $"Delete the type {selected.Name}? This also deletes {Count(entities, "entity", "entities")} and {Count(links, "link", "links")}. It cannot be undone.";
            return before;
        }).ConfigureAwait(true);
        return question;
    }

    /// <summary>Words the question to ask before the selected link type is deleted, saying how many links go with it.</summary>
    /// <returns>The question, or <see langword="null"/> (with the reason in <see cref="Status"/>) when there is nothing to delete.</returns>
    public async Task<string?> DescribeLinkTypeDeletionAsync()
    {
        if (SelectedLinkType is not { } selected)
        {
            Status = "Select a link type first.";
            return null;
        }

        string? question = null;
        var before = Status;
        await RunAsync(before, async () =>
        {
            var links = await editor.CountLinkTypeUsageAsync(selected).ConfigureAwait(true);
            question = links == 0
                ? $"Delete the link type {selected.Name}? It has no links."
                : $"Delete the link type {selected.Name}? This also deletes {Count(links, "link", "links")}. It cannot be undone.";
            return before;
        }).ConfigureAwait(true);
        return question;
    }

    private static string Count(int number, string one, string many) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{number} {(number == 1 ? one : many)}");

    /// <summary>Deletes the selected entity type.</summary>
    /// <returns>A task that completes when the store has applied the change and the lists are reloaded.</returns>
    public async Task DeleteEntityTypeAsync()
    {
        if (SelectedEntityType is not { } selected)
        {
            Status = "Select an entity type first.";
            return;
        }

        if (await RunAsync("Deleted " + selected.Name + ".", async () =>
        {
            await editor.DeleteEntityTypeAsync(selected).ConfigureAwait(true);
            return "Deleted " + selected.Name + ".";
        }).ConfigureAwait(true))
        {
            NewEntityType();
            await RefreshAsync().ConfigureAwait(true);
            Status = "Deleted " + selected.Name + ".";
        }
    }

    /// <summary>Clears the link type form so a new type can be entered.</summary>
    public void NewLinkType()
    {
        SelectedLinkType = null;
        LinkName = string.Empty;
        LinkIsDirectional = true;
        LinkDomains = string.Empty;
        LinkRanges = string.Empty;
        Status = "Fill in the form and press Save.";
    }

    /// <summary>Creates the link type in the form, or applies the changes to the selected one.</summary>
    /// <returns>A task that completes when the store has applied the change and the lists are reloaded.</returns>
    public async Task SaveLinkTypeAsync()
    {
        var selected = SelectedLinkType;
        var name = LinkName.Trim();
        var domains = Split(LinkDomains);
        var ranges = Split(LinkRanges);
        var directional = LinkIsDirectional;
        if (await RunAsync("Saved " + name + ".", async () =>
        {
            if (selected is null)
            {
                await editor.CreateLinkTypeAsync(name, directional, domains, ranges).ConfigureAwait(true);
            }
            else
            {
                await editor.AlterLinkTypeAsync(selected, name, directional, domains, ranges).ConfigureAwait(true);
            }

            return "Saved " + name + ".";
        }).ConfigureAwait(true))
        {
            await RefreshAsync().ConfigureAwait(true);
            SelectedLinkType = LinkTypes.FirstOrDefault(t => t.Name == name);
            Status = "Saved " + name + ".";
        }
    }

    /// <summary>Deletes the selected link type.</summary>
    /// <returns>A task that completes when the store has applied the change and the lists are reloaded.</returns>
    public async Task DeleteLinkTypeAsync()
    {
        if (SelectedLinkType is not { } selected)
        {
            Status = "Select a link type first.";
            return;
        }

        if (await RunAsync("Deleted " + selected.Name + ".", async () =>
        {
            await editor.DeleteLinkTypeAsync(selected).ConfigureAwait(true);
            return "Deleted " + selected.Name + ".";
        }).ConfigureAwait(true))
        {
            NewLinkType();
            await RefreshAsync().ConfigureAwait(true);
            Status = "Deleted " + selected.Name + ".";
        }
    }

    private static List<string> Split(string text) =>
        [.. text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private void FillEntityForm(EntityTypeInfo type)
    {
        EntityName = type.Name;
        EntityParent = type.Parent;
        Replace(Attributes, type.Attributes.Select(a => new AttributeRow(a.Name, a.Name, a.DataType)));
    }

    private void FillLinkForm(LinkTypeInfo type)
    {
        LinkName = type.Name;
        LinkIsDirectional = type.IsDirectional;
        LinkDomains = string.Join(", ", type.Domains);
        LinkRanges = string.Join(", ", type.Ranges);
    }

    /// <summary>Writes the data of the selected entity type to a file (Turtle, N-Quads or JSON-LD by extension) and shows the outcome in <see cref="Status"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="graph">The graph IRI to read, or blank for every graph.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public async Task ExportSelectedTypeAsync(string path, string? graph)
    {
        if (SelectedEntityType is not { } selected)
        {
            Status = "Select an entity type first.";
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Status = "Working…";
        try
        {
            var outcome = await RdfFileTransfer.ExportEntityTypeAsync(editor.Connector, path, selected.Namespace, selected.Name, graph).ConfigureAwait(true);
            Status = outcome.Succeeded ? outcome.Message : "Error: " + outcome.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Runs an action, shows its message on success or the error text on failure, and says whether it worked.</summary>
    private async Task<bool> RunAsync(string pending, Func<Task<string>> action)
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
            // An HTTP timeout surfaces as a cancellation that nobody asked for.
            Status = "Error: the store did not answer in time.";
            return false;
        }
        finally
        {
            IsBusy = false;
            _ = pending;
        }
    }
}

/// <summary>An entity type that can be ticked as a "from" or "to" type of a link type.</summary>
public sealed class TypeChoice : ObservableObject
{
    private bool isSelected;

    /// <summary>Initializes a new instance of the <see cref="TypeChoice"/> class.</summary>
    /// <param name="name">The entity type name.</param>
    /// <param name="isSelected">Whether it is ticked.</param>
    /// <param name="isMissing">Whether the link type names it but no such entity type exists.</param>
    public TypeChoice(string name, bool isSelected, bool isMissing)
    {
        Name = name;
        this.isSelected = isSelected;
        IsMissing = isMissing;
    }

    /// <summary>Gets the entity type name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the link type names a type that no longer exists.</summary>
    public bool IsMissing { get; }

    /// <summary>Gets the text shown beside the tick box.</summary>
    public string Display => IsMissing ? Name + " (no longer exists)" : Name;

    /// <summary>Gets or sets a value indicating whether the type is ticked.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
