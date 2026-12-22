using System.Globalization;
using AbRdfSuite.AppCore;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;

namespace AbRdfSuite.Morse;

/// <summary>Draws the graph of a network search and lets the user select, expand and filter. It only moves data between controls and <see cref="GraphExplorer"/>.</summary>
public sealed partial class GraphView : UserControl
{
    private GraphExplorer? model;

    /// <summary>Initializes a new instance of the <see cref="GraphView"/> class.</summary>
    public GraphView()
    {
        InitializeComponent();
        ExpandButton.Click += (_, _) =>
        {
            if (model?.Selected is { } id)
            {
                model.Expand(id);
            }
        };
        ShowAllButton.Click += (_, _) => model?.ShowAll();
        ResetButton.Click += (_, _) => model?.Reset();
        DataContextChanged += (_, _) => Attach(DataContext as GraphExplorer);
    }

    private void Attach(GraphExplorer? next)
    {
        if (model is not null)
        {
            model.PropertyChanged -= OnModelChanged;
        }

        model = next;
        if (model is not null)
        {
            model.PropertyChanged += OnModelChanged;
        }

        Redraw();
        UpdateInspector();
    }

    private void UpdateInspector()
    {
        if (model?.Selected is not { } id)
        {
            Inspector.Clear();
            return;
        }

        Inspector.Title = model.LabelOf(id);
        Inspector.Identifier = id;
        Inspector.Links = [.. model.Drawing.Edges.Where(e => e.FromId == id).Select(e => new AbRdfSuite.Ui.InspectorRow("→ " + e.Label, model.LabelOf(e.ToId)))
            .Concat(model.Drawing.Edges.Where(e => e.ToId == id).Select(e => new AbRdfSuite.Ui.InspectorRow("← " + e.Label, model.LabelOf(e.FromId))))];
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GraphExplorer.Drawing) or nameof(GraphExplorer.Selected))
        {
            Redraw();
            UpdateInspector();
        }
    }

    private void Redraw()
    {
        Surface.Children.Clear();
        if (model is null)
        {
            CountText.Text = string.Empty;
            return;
        }

        var drawing = model.Drawing;
        CountText.Text = string.Create(CultureInfo.InvariantCulture, $"{model.VisibleEntities} of {model.TotalEntities} entities");
        Surface.Width = drawing.Width + 16;
        Surface.Height = drawing.Height + 16;
        var line = Brushes.Gray;
        foreach (var edge in drawing.Edges)
        {
            var points = edge.Points.Select(p => new Point(p.X + 8, p.Y + 8)).ToList();
            if (points.Count < 2)
            {
                continue;
            }

            Surface.Children.Add(new Polyline { Points = points, Stroke = line, StrokeThickness = 1.5 });
            var end = points[^1];
            var before = points[^2];
            var angle = Math.Atan2(end.Y - before.Y, end.X - before.X);
            Surface.Children.Add(new Polygon
            {
                Fill = line,
                Points =
                [
                    end,
                    new Point(end.X - (9 * Math.Cos(angle - 0.4)), end.Y - (9 * Math.Sin(angle - 0.4))),
                    new Point(end.X - (9 * Math.Cos(angle + 0.4)), end.Y - (9 * Math.Sin(angle + 0.4))),
                ],
            });
            var middle = points[points.Count / 2];
            var text = new TextBlock { Text = edge.Label, FontSize = 10, Foreground = Brushes.Gray };
            Canvas.SetLeft(text, middle.X + 3);
            Canvas.SetTop(text, middle.Y - 7);
            Surface.Children.Add(text);
        }

        foreach (var node in drawing.Nodes)
        {
            var isSelected = node.Id == model.Selected;
            var box = new Border
            {
                Width = node.Width,
                Height = node.Height,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(isSelected ? 3 : 1),
                BorderBrush = isSelected ? Brushes.DodgerBlue : Brushes.SlateGray,
                Background = new SolidColorBrush(Color.FromArgb(48, 128, 128, 128)),
                Tag = node.Id,
                Child = new TextBlock { Text = node.Label, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
            };
            ToolTip.SetTip(box, node.Id);
            var id = node.Id;
            box.PointerPressed += (_, e) =>
            {
                model?.Select(id);
                if (e.ClickCount == 2)
                {
                    model?.Expand(id);
                }
            };
            Canvas.SetLeft(box, node.X - (node.Width / 2) + 8);
            Canvas.SetTop(box, node.Y - (node.Height / 2) + 8);
            Surface.Children.Add(box);
        }
    }
}
