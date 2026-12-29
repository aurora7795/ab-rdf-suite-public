using System.Collections.Specialized;
using System.ComponentModel;
using AbRdfSuite.AppCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AbRdfSuite.Morse;

/// <summary>An entity type in the palette of the pattern canvas.</summary>
/// <param name="Name">The type name, or <c>*</c> for any type.</param>
internal sealed record PaletteEntry(string Name)
{
    /// <summary>Gets the text shown.</summary>
    public string Caption => Name == "*" ? "Any type" : Name;

    /// <summary>Gets the colour of the type's swatch.</summary>
    public IBrush Colour => Name == "*" ? Brushes.Gray : new SolidColorBrush(CanvasConverters.TypeColour(Name));
}

/// <summary>
/// The pattern canvas of the Search tab. Entity types are dragged from the palette onto it as boxes, and arrows join the boxes;
/// the pattern runs as a network search. The form beside it edits the same <see cref="SearchBuilderViewModel"/>, so conditions and
/// link details are filled in there.
/// </summary>
public sealed partial class PatternView : UserControl
{
    private const double BoxHeightBase = 24;
    private const double LineHeight = 16;

    private SearchBuilderViewModel? model;
    private PointerPressedEventArgs? dragStart;
    private Point dragOrigin;
    private SearchEntityRow? moving;
    private Point moveOffset;
    private SearchEntityRow? linkFrom;
    private Line? rubber;

    /// <summary>Initializes a new instance of the <see cref="PatternView"/> class.</summary>
    public PatternView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as SearchBuilderViewModel);
        TypeList.DoubleTapped += (_, _) =>
        {
            if (model is not null && TypeList.SelectedItem is PaletteEntry entry)
            {
                model.AddEntityAt(entry.Name, 100 + (30 * model.Entities.Count), 70 + (30 * model.Entities.Count));
            }
        };
        TypeList.AddHandler(PointerPressedEvent, OnTypePressed, RoutingStrategies.Tunnel);
        TypeList.AddHandler(PointerMovedEvent, OnTypeMoved, RoutingStrategies.Tunnel);
        TypeList.AddHandler(PointerReleasedEvent, (_, _) => dragStart = null, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(Scroller, true);
        DragDrop.AddDragOverHandler(Scroller, (_, e) =>
            e.DragEffects = e.DataTransfer.Contains(CanvasView.TypeFormat) ? DragDropEffects.Copy : DragDropEffects.None);
        DragDrop.AddDropHandler(Scroller, (_, e) =>
        {
            if (e.DataTransfer.TryGetValue(CanvasView.TypeFormat) is { } name)
            {
                var at = e.GetPosition(Surface);
                Drop(name, at.X, at.Y);
            }
        });
        Surface.PointerPressed += OnSurfacePressed;
        Surface.PointerMoved += OnSurfaceMoved;
        Surface.PointerReleased += OnSurfaceReleased;
        Surface.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Delete or Key.Back && model?.RemoveSelected() == true)
            {
                e.Handled = true;
            }
        };
        RemoveButton.Click += (_, _) => model?.RemoveSelected();
    }

    /// <summary>Adds an entity of the named type to the pattern where it was dropped.</summary>
    /// <param name="typeName">The type name, or <c>*</c>.</param>
    /// <param name="x">The drop position, horizontally.</param>
    /// <param name="y">The drop position, vertically.</param>
    internal void Drop(string typeName, double x, double y) =>
        model?.AddEntityAt(typeName, Math.Max(60, x), Math.Max(30, y));

    private void Attach(SearchBuilderViewModel? next)
    {
        if (model is not null)
        {
            model.PropertyChanged -= OnModelChanged;
            model.Entities.CollectionChanged -= OnRowsChanged;
            model.Links.CollectionChanged -= OnRowsChanged;
        }

        model = next;
        if (model is not null)
        {
            model.PropertyChanged += OnModelChanged;
            model.Entities.CollectionChanged += OnRowsChanged;
            model.Links.CollectionChanged += OnRowsChanged;
        }

        Watch();
        RefreshPalette();
        Redraw();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SearchBuilderViewModel.EntityTypes):
                RefreshPalette();
                break;
            case nameof(SearchBuilderViewModel.SelectedEntity) or nameof(SearchBuilderViewModel.SelectedLink):
                Redraw();
                break;
        }
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Watch();
        Redraw();
    }

    private readonly HashSet<INotifyPropertyChanged> watched = [];

    private void Watch()
    {
        if (model is null)
        {
            return;
        }

        foreach (var row in model.Entities.Cast<INotifyPropertyChanged>().Concat(model.Links))
        {
            if (watched.Add(row))
            {
                row.PropertyChanged += (_, _) => Redraw();
            }
        }
    }

    private void RefreshPalette() =>
        TypeList.ItemsSource = model is null ? null : model.EntityTypes.Prepend("*").Distinct().Select(n => new PaletteEntry(n)).ToList();

    private void OnTypePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(TypeList).Properties.IsLeftButtonPressed)
        {
            dragStart = e;
            dragOrigin = e.GetPosition(TypeList);
        }
    }

    private async void OnTypeMoved(object? sender, PointerEventArgs e)
    {
        if (dragStart is not { } pressed || !e.GetCurrentPoint(TypeList).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var now = e.GetPosition(TypeList);
        if (Math.Abs(now.X - dragOrigin.X) + Math.Abs(now.Y - dragOrigin.Y) < 8)
        {
            return;
        }

        dragStart = null;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>()?.DataContext is not PaletteEntry entry)
        {
            return;
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(CanvasView.TypeFormat, entry.Name));
        try
        {
            await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            // The platform refused to start the drag. The gesture is simply abandoned; nothing was changed.
        }
    }

    private static double WidthOf(SearchEntityRow row) => Math.Max(120, (row.Lines.Max(l => l.Length) * 7) + 24);

    private static double HeightOf(SearchEntityRow row) => BoxHeightBase + (LineHeight * row.Lines.Count);

    private SearchEntityRow? EntityAt(Point point) =>
        model?.Entities.LastOrDefault(r => Math.Abs(point.X - r.X) <= WidthOf(r) / 2 && Math.Abs(point.Y - r.Y) <= HeightOf(r) / 2);

    private void Redraw()
    {
        Surface.Children.Clear();
        rubber = null;
        EmptyHint.IsVisible = model is null || model.Entities.Count == 0;
        if (model is null)
        {
            return;
        }

        var byAlias = model.Entities.ToDictionary(e => e.Alias, StringComparer.Ordinal);
        foreach (var link in model.Links)
        {
            if (byAlias.TryGetValue(link.From, out var from) && byAlias.TryGetValue(link.To, out var to) && from != to)
            {
                DrawLink(link, from, to);
            }
        }

        foreach (var entity in model.Entities)
        {
            DrawBox(entity);
        }
    }

    private void DrawLink(SearchLinkRow link, SearchEntityRow from, SearchEntityRow to)
    {
        var a = new Point(from.X, from.Y);
        var b = new Point(to.X, to.Y);
        var start = EdgePoint(a, b, WidthOf(from), HeightOf(from));
        var end = EdgePoint(b, a, WidthOf(to), HeightOf(to));
        var selected = link == model!.SelectedLink;
        var brush = selected ? Brushes.DodgerBlue : Brushes.Gray;
        var hit = new Line { StartPoint = start, EndPoint = end, Stroke = Brushes.Transparent, StrokeThickness = 14, Tag = link };
        hit.PointerPressed += (_, e) =>
        {
            model.SelectedLink = link;
            Surface.Focus();
            e.Handled = true;
        };
        Surface.Children.Add(hit);
        var line = new Line { StartPoint = start, EndPoint = end, Stroke = brush, StrokeThickness = selected ? 2.5 : 1.5, IsHitTestVisible = false };
        if (link.Kind == SearchLinkRow.Elastic)
        {
            line.StrokeDashArray = [6, 4];
        }

        Surface.Children.Add(line);
        AddHead(start, end, brush);
        if (link.Kind == SearchLinkRow.NonDirectional)
        {
            AddHead(end, start, brush);
        }

        var caption = new TextBlock { Text = link.Caption, FontSize = 11, Foreground = brush, IsHitTestVisible = false };
        Canvas.SetLeft(caption, ((start.X + end.X) / 2) + 4);
        Canvas.SetTop(caption, ((start.Y + end.Y) / 2) - 8);
        Surface.Children.Add(caption);
    }

    private void AddHead(Point from, Point tip, IBrush brush)
    {
        var angle = Math.Atan2(tip.Y - from.Y, tip.X - from.X);
        Point P(double offset) => new(tip.X - (10 * Math.Cos(angle)) + (offset * Math.Sin(angle)), tip.Y - (10 * Math.Sin(angle)) - (offset * Math.Cos(angle)));
        Surface.Children.Add(new Polygon { Points = [tip, P(4.5), P(-4.5)], Fill = brush, IsHitTestVisible = false });
    }

    private static Point EdgePoint(Point centre, Point other, double width, double height)
    {
        var dx = other.X - centre.X;
        var dy = other.Y - centre.Y;
        if (dx == 0 && dy == 0)
        {
            return centre;
        }

        var scale = Math.Min(width / 2 / Math.Max(Math.Abs(dx), 0.001), height / 2 / Math.Max(Math.Abs(dy), 0.001));
        return new Point(centre.X + (dx * scale), centre.Y + (dy * scale));
    }

    private void DrawBox(SearchEntityRow entity)
    {
        var selected = entity == model!.SelectedEntity;
        var colour = entity.EntityType is "*" or "" ? Colors.Gray : CanvasConverters.TypeColour(entity.EntityType.Trim());
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < entity.Lines.Count; i++)
        {
            lines.Children.Add(new TextBlock
            {
                Text = entity.Lines[i],
                FontWeight = i == 0 ? FontWeight.SemiBold : FontWeight.Normal,
                FontSize = i == 0 ? 13 : 11,
                Opacity = i == 0 ? 1 : 0.8,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        var box = new Border
        {
            Width = WidthOf(entity),
            Height = HeightOf(entity),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(selected ? 3 : 1),
            BorderBrush = selected ? Brushes.DodgerBlue : new SolidColorBrush(colour),
            Background = CanvasConverters.Fill(colour),
            Padding = new Thickness(8, 4),
            Child = lines,
            Tag = entity,
        };
        Canvas.SetLeft(box, entity.X - (WidthOf(entity) / 2));
        Canvas.SetTop(box, entity.Y - (HeightOf(entity) / 2));
        Surface.Children.Add(box);
    }

    private void OnSurfacePressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(Surface);
        if (model is null || !point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Surface.Focus();
        if (EntityAt(point.Position) is not { } entity)
        {
            model.SelectedEntity = null;
            model.SelectedLink = null;
            return;
        }

        model.SelectedEntity = entity;
        if (LinkModeButton.IsChecked == true)
        {
            linkFrom = entity;
            rubber = new Line { StartPoint = new Point(entity.X, entity.Y), EndPoint = point.Position, Stroke = Brushes.DodgerBlue, StrokeThickness = 2, StrokeDashArray = [4, 3], IsHitTestVisible = false };
            Surface.Children.Add(rubber);
        }
        else
        {
            moving = entity;
            moveOffset = new Point(point.Position.X - entity.X, point.Position.Y - entity.Y);
        }

        e.Pointer.Capture(Surface);
        e.Handled = true;
    }

    private void OnSurfaceMoved(object? sender, PointerEventArgs e)
    {
        var position = e.GetPosition(Surface);
        if (moving is { } entity)
        {
            entity.X = Math.Max(WidthOf(entity) / 2, position.X - moveOffset.X);
            entity.Y = Math.Max(HeightOf(entity) / 2, position.Y - moveOffset.Y);
        }
        else if (rubber is not null)
        {
            rubber.EndPoint = position;
        }
    }

    private void OnSurfaceReleased(object? sender, PointerReleasedEventArgs e)
    {
        var position = e.GetPosition(Surface);
        if (linkFrom is { } from && model is not null)
        {
            if (EntityAt(position) is { } to && to != from)
            {
                model.Connect(from, to);
            }
            else if (rubber is not null)
            {
                Surface.Children.Remove(rubber);
            }
        }

        moving = null;
        linkFrom = null;
        rubber = null;
        e.Pointer.Capture(null);
    }
}
