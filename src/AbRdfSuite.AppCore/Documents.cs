using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbRdfSuite.AppCore;

/// <summary>The kinds of document that can be open as a tab of the shell.</summary>
public enum DocumentKind
{
    /// <summary>The connection summary.</summary>
    Overview,

    /// <summary>An entity canvas, which can hold a saved view.</summary>
    Canvas,

    /// <summary>A search pattern.</summary>
    Search,

    /// <summary>Ownership reports on the entity selected on a canvas.</summary>
    Reports,

    /// <summary>An EQL console.</summary>
    Eql,

    /// <summary>The type editor.</summary>
    Types,

    /// <summary>The review of change sets that an AI client has proposed.</summary>
    Changes,
}

/// <summary>One open tab of the shell: a kind, a title and the state behind it.</summary>
public sealed class DocumentTab : ObservableObject
{
    private string title;
    private bool canClose;

    /// <summary>Initializes a new instance of the <see cref="DocumentTab"/> class.</summary>
    /// <param name="kind">What kind of document it is.</param>
    /// <param name="title">The tab's title.</param>
    /// <param name="content">The view-model behind it, or <see langword="null"/> when the connection has no Ariadne namespace.</param>
    public DocumentTab(DocumentKind kind, string title, object? content)
    {
        Kind = kind;
        this.title = title;
        Content = content;
    }

    /// <summary>Gets what kind of document it is.</summary>
    public DocumentKind Kind { get; }

    /// <summary>Gets or sets the title shown on the tab.</summary>
    public string Title
    {
        get => title;
        set => SetProperty(ref title, value);
    }

    /// <summary>Gets the view-model behind the tab, or <see langword="null"/> when it is not available.</summary>
    public object? Content { get; }

    /// <summary>Gets a value indicating whether the tab may be closed: only while another tab of its kind is open.</summary>
    public bool CanClose
    {
        get => canClose;
        internal set => SetProperty(ref canClose, value);
    }
}

/// <summary>A condition of a saved search pattern.</summary>
/// <param name="Attribute">The attribute name.</param>
/// <param name="Comparison">The comparison.</param>
/// <param name="Value">The value compared with.</param>
public sealed record SavedCondition(string Attribute, string Comparison, string Value);

/// <summary>An entity of a saved search pattern.</summary>
/// <param name="Alias">The short name links refer to.</param>
/// <param name="EntityType">The type name, or <c>*</c>.</param>
/// <param name="X">Where the box is, horizontally.</param>
/// <param name="Y">Where the box is, vertically.</param>
/// <param name="Conditions">The conditions on it.</param>
public sealed record SavedPatternEntity(string Alias, string EntityType, double X, double Y, IReadOnlyList<SavedCondition> Conditions);

/// <summary>A link of a saved search pattern.</summary>
/// <param name="From">The alias it starts at.</param>
/// <param name="To">The alias it ends at.</param>
/// <param name="Kind">Directional, Non-directional or Elastic.</param>
/// <param name="LinkType">The link type, or <c>*</c>.</param>
/// <param name="Hops">The most links an elastic link may span.</param>
public sealed record SavedPatternLink(string From, string To, string Kind, string LinkType, int Hops);

/// <summary>A search pattern as it is kept between runs.</summary>
/// <param name="Entities">The boxes.</param>
/// <param name="Links">The arrows.</param>
public sealed record SavedPattern(IReadOnlyList<SavedPatternEntity> Entities, IReadOnlyList<SavedPatternLink> Links);

/// <summary>A document as it is kept between runs.</summary>
/// <param name="Kind">What kind it is.</param>
/// <param name="Title">The tab title.</param>
/// <param name="ViewPath">For a canvas: the view file it had open.</param>
/// <param name="Pattern">For a search: the pattern.</param>
/// <param name="CanvasIndex">For reports: which canvas (counting canvases in tab order) they follow.</param>
public sealed record SavedDocument(DocumentKind Kind, string Title, string? ViewPath, SavedPattern? Pattern, int CanvasIndex);

/// <summary>The open tabs of a connection, in order, and which was in front.</summary>
/// <param name="Documents">The tabs.</param>
/// <param name="Active">The index of the tab in front.</param>
public sealed record SavedLayout(IReadOnlyList<SavedDocument> Documents, int Active);

/// <summary>Reads and writes the open tabs of each connection as a JSON file, keyed by connection name.</summary>
public sealed class LayoutStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly string path;

    /// <summary>Initializes a new instance of the <see cref="LayoutStore"/> class.</summary>
    /// <param name="path">The file to use; its folder is created on the first save.</param>
    public LayoutStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    /// <summary>Gets the per-user default location of the layout file.</summary>
    /// <returns>A path under the user's application data folder.</returns>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "layout.json");

    /// <summary>Loads the layout of a connection.</summary>
    /// <param name="connection">The connection's name.</param>
    /// <returns>The layout, or <see langword="null"/> when none was kept or the file cannot be read.</returns>
    public SavedLayout? Load(string connection) => Read().GetValueOrDefault(connection);

    /// <summary>Keeps the layout of a connection, leaving the others as they were.</summary>
    /// <param name="connection">The connection's name.</param>
    /// <param name="layout">The layout.</param>
    public void Save(string connection, SavedLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var all = Read();
        all[connection] = layout;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(all, Options));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The layout is a convenience; failing to keep it must not fail anything else.
        }
    }

    private Dictionary<string, SavedLayout> Read()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, SavedLayout>>(File.ReadAllText(path), Options) ?? []
                : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }
}
