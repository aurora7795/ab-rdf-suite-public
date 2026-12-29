using System.Collections.Specialized;
using System.ComponentModel;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ui;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using IoPath = System.IO.Path;

namespace AbRdfSuite.Morse;

/// <summary>
/// The Canvas tab: entities as boxes, links as arrows, a palette of entity types, and a properties panel. It draws
/// <see cref="EntityCanvasViewModel"/> and turns mouse and button input into calls on it.
/// </summary>
public sealed partial class CanvasView : UserControl
{
    private const double NodeHeight = 46;

    private readonly List<CanvasNode> watched = [];
    private EntityCanvasViewModel? model;
    private CanvasNode? dragging;
    private Point dragOffset;
    private CanvasNode? linkFrom;
    private Line? rubber;
    private bool refreshingRecent;
    private readonly Dictionary<int, GridLength> paneWidths = [];
    private double zoom = 1;
    private Point? panFrom;
    private bool draggingGroup;
    private Point lastDrag;
    private Point bandStart;
    private Avalonia.Controls.Shapes.Rectangle? band;
    private PointerPressedEventArgs? dragStart;
    private Point dragOrigin;

    /// <summary>The data format that carries an entity type name from the palette to the canvas.</summary>
    internal static readonly DataFormat<string> TypeFormat = DataFormat.CreateStringApplicationFormat("abrdf-entity-type");

    /// <summary>Initializes a new instance of the <see cref="CanvasView"/> class.</summary>
    public CanvasView()
    {
        InitializeComponent();
        RefreshButton.Click += async (_, _) => await Run(m => m.RefreshAsync());
        AddButton.Click += async (_, _) => await AddEntityAsync();
        EditButton.Click += async (_, _) => await EditSelectedAsync();
        ExpandButton.Click += async (_, _) => await ExpandSelectedAsync();
        DeleteButton.Click += async (_, _) => await DeleteSelectedWithConfirmationAsync();
        LayoutButton.Click += (_, _) => StartLayoutAnimation();
        ClearButton.Click += (_, _) => { StopLayoutAnimation(); model?.Clear(); };
        var layoutItem = new MenuItem { Name = "LayoutMenuItem", Header = "Layout" };
        layoutItem.Click += (_, _) => StartLayoutAnimation();
        Scroller.ContextMenu = new ContextMenu { ItemsSource = new[] { layoutItem } };
        var hidden = PaneStore?.LoadHidden() ?? new HashSet<string>();
        TypesPaneButton.IsChecked = !hidden.Contains("Types");
        PropertiesPaneButton.IsChecked = !hidden.Contains("Properties");
        ShowPane(0, TypesPane, TypesSplitter, TypesPaneButton.IsChecked == true);
        ShowPane(4, PropertiesPane, PropertiesSplitter, PropertiesPaneButton.IsChecked == true);
        TypesPaneButton.IsCheckedChanged += (_, _) => { ShowPane(0, TypesPane, TypesSplitter, TypesPaneButton.IsChecked == true); RememberPanes(); };
        PropertiesPaneButton.IsCheckedChanged += (_, _) => { ShowPane(4, PropertiesPane, PropertiesSplitter, PropertiesPaneButton.IsChecked == true); RememberPanes(); };
        Scroller.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        Scroller.AddHandler(PointerPressedEvent, OnPanPressed, RoutingStrategies.Tunnel);
        Scroller.AddHandler(PointerMovedEvent, OnPanMoved, RoutingStrategies.Tunnel);
        Scroller.AddHandler(PointerReleasedEvent, (_, _) => panFrom = null, RoutingStrategies.Tunnel);
        ZoomResetButton.Click += (_, _) => SetZoom(1);
        BuildColourRow();
        ActualThemeVariantChanged += (_, _) => PaintColourRow();
        ResetColourButton.Click += (_, _) => ChooseColour(null);
        SetImageButton.Click += async (_, _) => await ChooseImageAsync();
        ClearImageButton.Click += async (_, _) => await ClearImageAsync();
        OpenViewButton.Click += async (_, _) => await ChooseViewToOpenAsync();
        SaveViewButton.Click += async (_, _) => await SaveViewAsync(askForFile: false);
        SaveViewAsButton.Click += async (_, _) => await SaveViewAsync(askForFile: true);
        RecentBox.SelectionChanged += async (_, _) =>
        {
            if (!refreshingRecent && RecentBox.SelectedItem is RecentView { Path: var path })
            {
                await OpenViewFileAsync(path);
            }
        };
        ExportPngItem.Click += async (_, _) => await ExportAsync("Export picture", "canvas.png", "png", "PNG picture", "*.png", ExportPng);
        ExportSvgItem.Click += async (_, _) => await ExportAsync("Export picture", "canvas.svg", "svg", "SVG picture", "*.svg", path => model?.ExportSvg(path) ?? false);
        ExportTriplesItem.Click += async (_, _) => await ExportTriplesAsync();
        PaletteList.DoubleTapped += async (_, _) => await AddEntityAsync();
        PaletteList.AddHandler(PointerPressedEvent, OnPalettePressed, RoutingStrategies.Tunnel);
        PaletteList.AddHandler(PointerMovedEvent, OnPaletteMoved, RoutingStrategies.Tunnel);
        PaletteList.AddHandler(PointerReleasedEvent, (_, _) => dragStart = null, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(Scroller, true);
        DragDrop.AddDragOverHandler(Scroller, OnDragOver);
        DragDrop.AddDropHandler(Scroller, OnDrop);
        Surface.PointerPressed += (_, e) =>
        {
            if (e.Source == Surface)
            {
                model?.Select((CanvasNode?)null);
                if (model is not null && LinkModeButton.IsChecked != true && e.GetCurrentPoint(Surface).Properties.IsLeftButtonPressed)
                {
                    bandStart = e.GetPosition(Surface);
                    band = new Avalonia.Controls.Shapes.Rectangle
                    {
                        Stroke = Brushes.DodgerBlue,
                        StrokeThickness = 1,
                        StrokeDashArray = [4, 3],
                        Fill = new SolidColorBrush(Color.FromArgb(30, 30, 144, 255)),
                        IsHitTestVisible = false,
                        Width = 0,
                        Height = 0,
                    };
                    Canvas.SetLeft(band, bandStart.X);
                    Canvas.SetTop(band, bandStart.Y);
                    Surface.Children.Add(band);
                    e.Pointer.Capture(Surface);
                }
            }

            Surface.Focus();
        };
        Surface.PointerMoved += OnPointerMoved;
        Surface.PointerReleased += OnPointerReleased;
        Surface.KeyDown += async (_, e) =>
        {
            if (e.Key is Key.Delete or Key.Back)
            {
                await DeleteSelectedWithConfirmationAsync();
            }
        };
        DetachedFromVisualTree += (_, _) => StopLayoutAnimation();
        DataContextChanged += async (_, _) =>
        {
            StopLayoutAnimation();
            Attach(DataContext as EntityCanvasViewModel);
            if (model is not null && model.Palette.Count == 0)
            {
                await model.RefreshAsync();
            }
        };
    }

    internal Canvas Drawing => Surface;

    /// <summary>Gets the zoom, where 1 is full size.</summary>
    internal double Zoom => zoom;

    /// <summary>Sets the zoom, keeping it between a quarter and four times full size.</summary>
    /// <param name="value">The zoom, where 1 is full size.</param>
    internal void SetZoom(double value)
    {
        zoom = Math.Clamp(value, 0.25, 4);
        ZoomHost.LayoutTransform = new ScaleTransform(zoom, zoom);
        ZoomResetButton.Content = Math.Round(zoom * 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
        {
            return;
        }

        SetZoom(zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1));
        e.Handled = true;
    }

    private void OnPanPressed(object? sender, PointerPressedEventArgs e)
    {
        StopLayoutAnimation();
        if (e.GetCurrentPoint(Scroller).Properties.IsMiddleButtonPressed)
        {
            panFrom = e.GetPosition(Scroller);
            e.Handled = true;
        }
    }

    private void OnPanMoved(object? sender, PointerEventArgs e)
    {
        if (panFrom is not { } from)
        {
            return;
        }

        var now = e.GetPosition(Scroller);
        Scroller.Offset = new Vector(Math.Max(0, Scroller.Offset.X - (now.X - from.X)), Math.Max(0, Scroller.Offset.Y - (now.Y - from.Y)));
        panFrom = now;
    }

    /// <summary>Gets or sets where the hidden panes are remembered; the app sets it, and tests set their own.</summary>
    internal static PaneStateStore? PaneStore { get; set; }

    private void RememberPanes()
    {
        var hidden = new List<string>();
        if (!TypesPane.IsVisible)
        {
            hidden.Add("Types");
        }

        if (!PropertiesPane.IsVisible)
        {
            hidden.Add("Properties");
        }

        try
        {
            PaneStore?.SaveHidden(hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A pane preference that cannot be saved is not worth interrupting the work.
        }
    }

    internal bool IsPaneShown(string name) => name switch
    {
        "Types" => TypesPane.IsVisible,
        "Properties" => PropertiesPane.IsVisible,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private void ShowPane(int column, Control pane, Control splitter, bool show)
    {
        var definition = Panes.ColumnDefinitions[column];
        var splitterDefinition = Panes.ColumnDefinitions[column == 0 ? 1 : 3];
        if (!show)
        {
            paneWidths[column] = definition.Width;
            definition.Width = new GridLength(0);
            splitterDefinition.Width = new GridLength(0);
        }
        else
        {
            definition.Width = paneWidths.TryGetValue(column, out var width) && width.Value > 0 ? width : new GridLength(column == 0 ? 200 : 230);
            splitterDefinition.Width = new GridLength(6);
        }

        pane.IsVisible = show;
        splitter.IsVisible = show;
    }

    /// <summary>Gets or sets what shows the dialogs opened from the canvas; tests set it, because a real modal dialog blocks the test host.</summary>
    internal Func<Window, Task<bool>>? DialogRunner { get; set; }

    private async Task<bool> ShowAsync(Window dialog)
    {
        if (DialogRunner is { } runner)
        {
            return await runner(dialog);
        }

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            return await dialog.ShowDialog<bool>(owner);
        }

        return false;
    }

    private void OnPalettePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(PaletteList).Properties.IsLeftButtonPressed)
        {
            dragStart = e;
            dragOrigin = e.GetPosition(PaletteList);
        }
    }

    private async void OnPaletteMoved(object? sender, PointerEventArgs e)
    {
        if (dragStart is not { } pressed || !e.GetCurrentPoint(PaletteList).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var now = e.GetPosition(PaletteList);
        if (Math.Abs(now.X - dragOrigin.X) + Math.Abs(now.Y - dragOrigin.Y) < 8)
        {
            return;
        }

        dragStart = null;
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>();
        if (item?.DataContext is not EntityTypeInfo type)
        {
            return;
        }

        model!.SelectedType = type;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(TypeFormat, type.Name));
        await GuardedAsync(() => DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy));
    }

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(TypeFormat) ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(TypeFormat) is { } name)
        {
            var at = e.GetPosition(Surface);
            await GuardedAsync(() => DropTypeAsync(name, Math.Max(40, at.X), Math.Max(30, at.Y)));
        }
    }

    /// <summary>Runs work started from an <c>async void</c> event handler so that a failure is shown in the status line instead of ending the app.</summary>
    /// <param name="work">The work.</param>
    /// <returns>A task that completes when the work has finished or failed.</returns>
    private async Task GuardedAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            model?.Tell("Error: " + ex.Message);
        }
    }

    /// <summary>Asks for the values of a new entity of the named type and creates it where it was dropped.</summary>
    /// <param name="typeName">The entity type name.</param>
    /// <param name="x">The drop position on the canvas, horizontally.</param>
    /// <param name="y">The drop position on the canvas, vertically.</param>
    /// <param name="runner">Shows the dialog; tests pass their own.</param>
    /// <returns>A task that completes when the dialog is closed and the store has answered.</returns>
    internal async Task DropTypeAsync(string typeName, double x, double y, Func<Window, Task<bool>>? runner = null)
    {
        if (model?.Palette.FirstOrDefault(t => t.Name == typeName) is not { } type)
        {
            return;
        }

        model.SelectedType = type;
        await AddEntityAsync(runner, x, y);
    }

    /// <summary>Asks for the values of an entity of the type picked in the palette and creates it.</summary>
    /// <returns>A task that completes when the dialog is closed and the store has answered.</returns>
    internal async Task AddEntityAsync(Func<Window, Task<bool>>? runner = null, double? x = null, double? y = null)
    {
        if (model is null)
        {
            return;
        }

        if (model.SelectedType is not { } type)
        {
            model.Tell("Pick an entity type in the palette first.");
            return;
        }

        var dialog = new EntityDialog(new EntityFormViewModel(type));
        if (await (runner ?? ShowAsync)(dialog))
        {
            await model.AddEntityAsync(dialog.Form, x, y);
        }
    }

    /// <summary>Asks for new values of the selected entity and saves them.</summary>
    /// <returns>A task that completes when the dialog is closed and the store has answered.</returns>
    /// <summary>Asks before deleting the selected entity or link from the store, because there is no undo.</summary>
    /// <param name="runner">Shows the question; tests pass their own, because a real modal dialog blocks the test host.</param>
    /// <returns>A task that completes when the question is answered and, when confirmed, the delete has finished.</returns>
    internal async Task DeleteSelectedWithConfirmationAsync(Func<Window, Task<bool>>? runner = null)
    {
        if (model is null)
        {
            return;
        }

        string? question = null;
        if (model.SelectedNode is { } node)
        {
            question = $"Delete {node.Label} ({node.TypeName}) and every link to or from it from the store? This cannot be undone.";
        }
        else if (model.SelectedEdge is { } edge)
        {
            var from = model.Nodes.FirstOrDefault(n => n.Id == edge.FromId)?.Label ?? edge.FromId;
            var to = model.Nodes.FirstOrDefault(n => n.Id == edge.ToId)?.Label ?? edge.ToId;
            question = $"Delete the {edge.LinkName} link from {from} to {to} from the store? This cannot be undone.";
        }

        // With nothing selected the view model explains what to do; there is nothing to ask about.
        if (question is null || await (runner ?? ShowAsync)(new ConfirmDialog(question, "Delete")))
        {
            await model.DeleteSelectedAsync();
        }
    }

    internal async Task EditSelectedAsync(Func<Window, Task<bool>>? runner = null)
    {
        if (model?.SelectedNode is not { } node || model.TypeOf(node) is not { } type)
        {
            return;
        }

        var dialog = new EntityDialog(new EntityFormViewModel(type, node));
        if (await (runner ?? ShowAsync)(dialog))
        {
            await model.UpdateEntityAsync(dialog.Form);
        }
    }

    /// <summary>Asks which link type joins two entities and creates the link.</summary>
    /// <param name="from">The entity the link starts at.</param>
    /// <param name="to">The entity it ends at.</param>
    /// <param name="runner">Shows the dialog; defaults to a real modal dialog.</param>
    /// <returns>A task that completes when the dialog is closed and the store has answered.</returns>
    internal async Task LinkWithDialogAsync(CanvasNode from, CanvasNode to, Func<Window, Task<bool>>? runner = null)
    {
        if (model is null)
        {
            return;
        }

        var options = model.LinkChoices(from, to);
        if (options.Count == 0)
        {
            model.ReportNoLink(from, to);
            return;
        }

        var dialog = new LinkDialog(from, to, options);
        if (await (runner ?? ShowAsync)(dialog) && dialog.Chosen is { } chosen)
        {
            await model.LinkAsync(from, to, chosen);
        }
    }

    /// <summary>Opens a view file on the canvas and refreshes the recent list.</summary>
    /// <param name="path">The view file.</param>
    /// <returns>A task that completes when the canvas is filled.</returns>
    internal async Task OpenViewFileAsync(string path)
    {
        if (model is not null)
        {
            await model.OpenViewAsync(path);
            ShowViewState();
        }
    }

    private async Task ChooseViewToOpenAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open view",
            AllowMultiple = false,
            FileTypeFilter = [OpenViewFileType, ViewFileType],
        });
        if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
        {
            await OpenViewFileAsync(path);
        }
    }

    private async Task SaveViewAsync(bool askForFile)
    {
        if (model is null)
        {
            return;
        }

        var path = askForFile ? null : model.CurrentViewPath;
        if (path is null)
        {
            if (TopLevel.GetTopLevel(this) is not { } top)
            {
                return;
            }

            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save view",
                SuggestedFileName = "view.morseview.json",
                DefaultExtension = "json",
                FileTypeChoices = [ViewFileType],
            });
            path = file?.TryGetLocalPath();
        }

        if (path is not null)
        {
            model.SaveView(path);
            ShowViewState();
        }
    }

    /// <summary>Draws the canvas into a PNG file.</summary>
    /// <param name="path">The file.</param>
    /// <returns><see langword="true"/> when the file was written.</returns>
    internal bool ExportPng(string path)
    {
        try
        {
            var width = Math.Max(1, (int)Math.Ceiling(Drawing.Bounds.Width));
            var height = Math.Max(1, (int)Math.Ceiling(Drawing.Bounds.Height));
            Drawing.Measure(new Size(width, height));
            Drawing.Arrange(new Rect(0, 0, width, height));
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, height));
            bitmap.Render(Drawing);
            bitmap.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            model?.Tell("Exported the canvas to " + IoPath.GetFileName(path) + ".");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            model?.Tell("Error: " + ex.Message);
            return false;
        }
    }

    private async Task ExportAsync(string title, string suggested, string extension, string typeName, string pattern, Func<string, bool> write)
    {
        if (model is null || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggested,
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(typeName) { Patterns = [pattern] }],
        });
        if (file?.TryGetLocalPath() is { } path)
        {
            write(path);
        }
    }

    private async Task ExportTriplesAsync()
    {
        if (model is null || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export statements",
            SuggestedFileName = "canvas.nt",
            DefaultExtension = "nt",
            FileTypeChoices = [new FilePickerFileType("N-Triples") { Patterns = ["*.nt"] }, new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        if (file?.TryGetLocalPath() is { } path)
        {
            await model.ExportTriplesAsync(path);
        }
    }

    private static FilePickerFileType ViewFileType { get; } = new("Morse views") { Patterns = ["*.json"] };

    private static FilePickerFileType OpenViewFileType { get; } = new("Morse views, including the first Morse's XML") { Patterns = ["*.json", "*.xml"] };

    private void ShowViewState()
    {
        refreshingRecent = true;
        RecentBox.ItemsSource = model?.Recents?.Items.Select(f => new RecentView(f)).ToList();
        refreshingRecent = false;
        ViewNameText.Text = model?.CurrentViewPath is { } path ? IoPath.GetFileName(path) : string.Empty;
    }

    private async Task ExpandSelectedAsync()
    {
        if (model?.SelectedNode is { } node)
        {
            await model.ExpandAsync(node);
        }
    }

    private async Task Run(Func<EntityCanvasViewModel, Task> action)
    {
        if (model is not null)
        {
            await action(model);
        }
    }

    private async Task ChooseImageAsync()
    {
        if (model?.Images is not { } store || model.SelectedType is not { } type || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Picture for " + type.Name,
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll],
        });
        if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
        {
            if (await model.SetTypeImageAsync(type, path))
            {
                RefreshPictures();
            }
        }
    }

    private async Task ClearImageAsync()
    {
        if (model?.Images is not null && model.SelectedType is { } type)
        {
            await model.ClearTypeImageAsync(type);
            RefreshPictures();
        }
    }

    private void BuildColourRow()
    {
        for (var i = 0; i < EntityPalette.Count; i++)
        {
            var hue = i;
            var swatch = new Button { Name = "Colour" + hue, Width = 22, Height = 22, MinHeight = 22, Padding = new Avalonia.Thickness(0), Margin = new Avalonia.Thickness(0, 0, 4, 4) };
            ToolTip.SetTip(swatch, "Use this colour for the selected type");
            swatch.Click += (_, _) => ChooseColour(hue);
            ColourRow.Children.Add(swatch);
        }

        PaintColourRow();
    }

    private void PaintColourRow()
    {
        for (var i = 0; i < ColourRow.Children.Count; i++)
        {
            ((Button)ColourRow.Children[i]).Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(EntityPalette.Hue(i, CanvasConverters.IsDark)));
        }
    }

    private void ChooseColour(int? hue)
    {
        if (model?.SelectedType is { } type)
        {
            EntityPalette.Choose(type.Name, hue);
            PaintColourRow();
            RefreshPictures();
        }
    }

    private void RefreshPictures()
    {
        var keep = model?.SelectedType;
        PaletteList.ItemsSource = null;
        PaletteList.ItemsSource = model?.Palette;
        if (model is not null && keep is not null)
        {
            model.SelectedType = keep;
        }

        Redraw();
    }

    private void Attach(EntityCanvasViewModel? next)
    {
        if (model is not null)
        {
            model.Nodes.CollectionChanged -= OnNodesChanged;
            model.Edges.CollectionChanged -= OnEdgesChanged;
            model.PropertyChanged -= OnModelChanged;
            model.PicturesChanged -= OnPicturesChanged;
        }

        model = next;
        CanvasConverters.Store = model?.Images;
        if (model is not null)
        {
            model.Nodes.CollectionChanged += OnNodesChanged;
            model.Edges.CollectionChanged += OnEdgesChanged;
            model.PropertyChanged += OnModelChanged;
            model.PicturesChanged += OnPicturesChanged;
        }

        Watch();
        Redraw();
        ShowViewState();
    }

    private void OnPicturesChanged(object? sender, EventArgs e) => RefreshPictures();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EntityCanvasViewModel.SelectedNode) or nameof(EntityCanvasViewModel.SelectedEdge) or nameof(EntityCanvasViewModel.Marked))
        {
            Redraw();
        }
        else if (e.PropertyName == nameof(EntityCanvasViewModel.CurrentViewPath))
        {
            ShowViewState();
        }
    }

    private void OnNodesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Watch();
        Redraw();
    }

    private void OnEdgesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Redraw();

    private void Watch()
    {
        foreach (var node in watched)
        {
            node.PropertyChanged -= OnNodeChanged;
        }

        watched.Clear();
        if (model is null)
        {
            return;
        }

        foreach (var node in model.Nodes)
        {
            node.PropertyChanged += OnNodeChanged;
            watched.Add(node);
        }
    }

    private void OnNodeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!redrawSuspended)
        {
            Redraw();
        }
    }

    private LayoutAnimation? layoutAnimation;
    private DispatcherTimer? layoutTimer;
    private System.Diagnostics.Stopwatch? layoutClock;
    private bool redrawSuspended;

    /// <summary>Gets a value indicating whether the boxes are moving to a new layout.</summary>
    internal bool IsAnimatingLayout => layoutAnimation is not null;

    /// <summary>Lays the boxes out, moving them to their new places over a moment instead of at once.</summary>
    internal void StartLayoutAnimation()
    {
        if (model is null)
        {
            return;
        }

        StopLayoutAnimation();
        var plan = model.PlanLayout();
        if (plan.Count == 0)
        {
            return;
        }

        if (plan.Count > MaxAnimatedBoxes)
        {
            foreach (var (node, x, y) in plan)
            {
                node.X = x;
                node.Y = y;
            }

            return;
        }

        layoutAnimation = new LayoutAnimation(plan);
        layoutClock = System.Diagnostics.Stopwatch.StartNew();
        layoutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        layoutTimer.Tick += (_, _) => StepLayoutAnimation(layoutClock.Elapsed);
        layoutTimer.Start();
    }

    /// <summary>Moves the animation on to a time, as the timer does on every tick; tests call it with chosen times.</summary>
    /// <param name="elapsed">The time since the animation began.</param>
    internal void StepLayoutAnimation(TimeSpan elapsed)
    {
        if (layoutAnimation is not { } animation)
        {
            return;
        }

        redrawSuspended = true;
        try
        {
            animation.Advance(elapsed);
        }
        finally
        {
            redrawSuspended = false;
        }

        Redraw();
        if (animation.IsFinished)
        {
            StopLayoutAnimation();
        }
    }

    /// <summary>Stops an animation where it is, as when a person grabs a box or clears the canvas; nothing jumps.</summary>
    internal void StopLayoutAnimation()
    {
        layoutTimer?.Stop();
        layoutTimer = null;
        layoutAnimation = null;
        layoutClock = null;
    }

    private const int MaxAnimatedBoxes = 300;

    private static double WidthOf(CanvasNode node) => EdgeGeometry.WidthOf(node);

    private void Redraw()
    {
        Surface.Children.Clear();
        rubber = null;
        EmptyHint.IsVisible = model is null || model.Nodes.Count == 0;
        if (model is null)
        {
            ShowProperties();
            return;
        }

        var right = 400.0;
        var bottom = 300.0;
        foreach (var node in model.Nodes)
        {
            right = Math.Max(right, node.X + (WidthOf(node) / 2) + 40);
            bottom = Math.Max(bottom, node.Y + (NodeHeight / 2) + 40);
        }

        Surface.Width = right;
        Surface.Height = bottom;
        var offsets = EdgeGeometry.Offsets(model.Edges);
        for (var i = 0; i < model.Edges.Count; i++)
        {
            DrawEdge(model.Edges[i], offsets[i]);
        }

        foreach (var node in model.Nodes)
        {
            DrawNode(node);
        }

        ShowProperties();
    }

    private void DrawEdge(CanvasEdge edge, double offset)
    {
        var from = model!.Nodes.FirstOrDefault(n => n.Id == edge.FromId);
        var to = model.Nodes.FirstOrDefault(n => n.Id == edge.ToId);
        if (from is null || to is null)
        {
            return;
        }

        var segment = EdgeGeometry.Segment(from, to, offset);
        var start = new Point(segment.X1, segment.Y1);
        var end = new Point(segment.X2, segment.Y2);
        var selected = edge == model.SelectedEdge;
        var brush = selected ? Brushes.DodgerBlue : Brushes.Gray;
        var line = new Line { StartPoint = start, EndPoint = end, Stroke = brush, StrokeThickness = selected ? 3 : 1.5 };
        var hit = new Line { StartPoint = start, EndPoint = end, Stroke = Brushes.Transparent, StrokeThickness = 12, Tag = edge };
        hit.PointerPressed += (_, e) =>
        {
            model.SelectEdge(edge);
            Surface.Focus();
            e.Handled = true;
        };
        var angle = Math.Atan2(end.Y - start.Y, end.X - start.X);
        var head = new Polygon
        {
            Fill = brush,
            Points =
            [
                end,
                new Point(end.X - (10 * Math.Cos(angle - 0.4)), end.Y - (10 * Math.Sin(angle - 0.4))),
                new Point(end.X - (10 * Math.Cos(angle + 0.4)), end.Y - (10 * Math.Sin(angle + 0.4))),
            ],
        };
        var text = new TextBlock { Text = edge.LinkName, FontSize = 11, Foreground = brush, IsHitTestVisible = false };
        Canvas.SetLeft(text, ((start.X + end.X) / 2) + 4);
        Canvas.SetTop(text, ((start.Y + end.Y) / 2) - 16);
        Surface.Children.Add(line);
        Surface.Children.Add(head);
        Surface.Children.Add(text);
        Surface.Children.Add(hit);
    }

    private void DrawNode(CanvasNode node)
    {
        var width = WidthOf(node);
        var selected = node == model!.SelectedNode || model.Marked.Contains(node);
        var colour = CanvasConverters.TypeColour(node.TypeName);
        var picture = CanvasConverters.LoadPicture(NodeTypeIri(node));
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = node.Label, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = node.TypeName, FontSize = 10, Opacity = 0.7 },
            },
        };
        var inner = new DockPanel { LastChildFill = true };
        if (picture is not null)
        {
            var image = new Image { Source = picture, Width = 28, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(image, Dock.Left);
            inner.Children.Add(image);
        }

        inner.Children.Add(text);
        var box = new Border
        {
            Width = width,
            Height = NodeHeight,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 2),
            BorderThickness = new Thickness(selected ? 3 : 1),
            BorderBrush = selected ? Brushes.DodgerBlue : new SolidColorBrush(colour),
            Background = CanvasConverters.Fill(colour),
            Tag = node,
            Child = inner,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(box, node.Id);
        box.ContextMenu = BuildMenu(node);
        box.PointerPressed += (_, e) => OnNodePressed(node, e);
        Canvas.SetLeft(box, node.X - (width / 2));
        Canvas.SetTop(box, node.Y - (NodeHeight / 2));
        Surface.Children.Add(box);
    }

    private string NodeTypeIri(CanvasNode node) => model?.TypeOf(node) is { } type ? type.Namespace + type.Name : node.Namespace + node.TypeName;

    private ContextMenu BuildMenu(CanvasNode node)
    {
        var edit = new MenuItem { Header = "Edit…" };
        edit.Click += async (_, _) =>
        {
            model!.Select(node);
            await EditSelectedAsync();
        };
        var expand = new MenuItem { Header = "Expand" };
        expand.Click += async (_, _) => await model!.ExpandAsync(node);
        var delete = new MenuItem { Header = "Delete" };
        delete.Click += async (_, _) =>
        {
            model!.Select(node);
            await DeleteSelectedWithConfirmationAsync();
        };
        return new ContextMenu { ItemsSource = new[] { edit, expand, delete } };
    }

    private void OnNodePressed(CanvasNode node, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(Surface);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var inGroup = model!.Marked.Contains(node) && model.Marked.Count > 1;
        if (!inGroup)
        {
            model.Select(node);
        }

        Surface.Focus();
        if (e.ClickCount == 2)
        {
            _ = model.ExpandAsync(node);
            e.Handled = true;
            return;
        }

        var position = point.Position;
        if (LinkModeButton.IsChecked == true)
        {
            linkFrom = node;
            rubber = new Line { StartPoint = new Point(node.X, node.Y), EndPoint = position, Stroke = Brushes.DodgerBlue, StrokeThickness = 2, StrokeDashArray = [4, 3] };
            Surface.Children.Add(rubber);
        }
        else if (inGroup)
        {
            draggingGroup = true;
            lastDrag = position;
        }
        else
        {
            dragging = node;
            dragOffset = new Point(position.X - node.X, position.Y - node.Y);
        }

        e.Pointer.Capture(Surface);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var position = e.GetPosition(Surface);
        if (draggingGroup)
        {
            model?.MoveMarked(position.X - lastDrag.X, position.Y - lastDrag.Y);
            lastDrag = position;
        }
        else if (band is not null)
        {
            Canvas.SetLeft(band, Math.Min(bandStart.X, position.X));
            Canvas.SetTop(band, Math.Min(bandStart.Y, position.Y));
            band.Width = Math.Abs(position.X - bandStart.X);
            band.Height = Math.Abs(position.Y - bandStart.Y);
        }
        else if (dragging is { } node)
        {
            node.X = Math.Max(WidthOf(node) / 2, position.X - dragOffset.X);
            node.Y = Math.Max(NodeHeight / 2, position.Y - dragOffset.Y);
        }
        else if (rubber is not null)
        {
            rubber.EndPoint = position;
        }
    }

    private async void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var position = e.GetPosition(Surface);
        var from = linkFrom;
        dragging = null;
        draggingGroup = false;
        linkFrom = null;
        e.Pointer.Capture(null);
        if (band is not null)
        {
            var finished = band;
            band = null;
            Surface.Children.Remove(finished);
            if (model is not null && (finished.Width > 3 || finished.Height > 3))
            {
                model.Mark(model.NodesIn(bandStart.X, bandStart.Y, position.X, position.Y));
            }

            return;
        }

        if (from is null || model is null)
        {
            return;
        }

        Redraw();
        var target = model.Nodes.FirstOrDefault(n => n != from && Math.Abs(position.X - n.X) <= WidthOf(n) / 2 && Math.Abs(position.Y - n.Y) <= NodeHeight / 2);
        if (target is not null)
        {
            await GuardedAsync(() => LinkWithDialogAsync(from, target));
        }
    }

    private void ShowProperties()
    {
        if (model?.SelectedNode is { } node)
        {
            var colour = CanvasConverters.TypeColour(node.TypeName);
            Inspector.Title = node.Label;
            Inspector.TypeText = node.TypeName;
            Inspector.TypeBrush = new SolidColorBrush(colour);
            Inspector.Attributes = node.Attributes.Select(a => new InspectorRow(a.Name, a.Value)).ToList();
            Inspector.Links = LinksOf(node.Id);
            Inspector.Identifier = node.Id;
        }
        else if (model?.SelectedEdge is { } edge)
        {
            Inspector.Title = edge.LinkName;
            Inspector.TypeText = "link";
            Inspector.TypeBrush = null;
            Inspector.Attributes = new List<InspectorRow>
            {
                new("from", model.Nodes.FirstOrDefault(n => n.Id == edge.FromId)?.Label ?? edge.FromId),
                new("to", model.Nodes.FirstOrDefault(n => n.Id == edge.ToId)?.Label ?? edge.ToId),
            };
            Inspector.Links = null;
            Inspector.Identifier = null;
        }
        else
        {
            Inspector.Clear();
        }
    }

    private List<InspectorRow> LinksOf(string id)
    {
        string LabelOf(string other) => model!.Nodes.FirstOrDefault(n => n.Id == other)?.Label ?? other;
        return [.. model!.Edges.Where(e => e.FromId == id).Select(e => new InspectorRow("→ " + e.LinkName, LabelOf(e.ToId)))
            .Concat(model.Edges.Where(e => e.ToId == id).Select(e => new InspectorRow("← " + e.LinkName, LabelOf(e.FromId))))];
    }
}

/// <summary>A recent view file as the list shows it: the file name, with the whole path as the tip.</summary>
/// <param name="Path">The full path.</param>
internal sealed record RecentView(string Path)
{
    /// <summary>Gets the file name.</summary>
    public string Name => System.IO.Path.GetFileName(Path);
}
