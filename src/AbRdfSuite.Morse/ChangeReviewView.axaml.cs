using System.ComponentModel;
using System.Globalization;
using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.ChangeSets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AbRdfSuite.Morse;

/// <summary>
/// The Changes tab: change sets proposed by an AI client, what each would add, change or remove drawn as a graph, and the approve and reject buttons.
/// State is never carried by colour alone: every node and link also carries a sign (+, ~, −).
/// </summary>
public sealed partial class ChangeReviewView : UserControl
{
    private const double NodeWidth = 150;
    private const double NodeHeight = 46;
    private const double Gap = 40;

    private ChangeReviewViewModel? model;

    /// <summary>Initializes a new instance of the <see cref="ChangeReviewView"/> class.</summary>
    public ChangeReviewView()
    {
        InitializeComponent();
        ApproveButton.Click += async (_, _) =>
        {
            if (model is not null)
            {
                await model.ApproveAsync();
            }
        };
        RejectButton.Click += async (_, _) =>
        {
            if (model is not null)
            {
                await model.RejectAsync();
            }
        };
        RefreshButton.Click += async (_, _) =>
        {
            if (model is not null)
            {
                await model.RefreshAsync();
            }
        };
        DataContextChanged += async (_, _) =>
        {
            if (model is not null)
            {
                model.PropertyChanged -= OnModelChanged;
            }

            model = DataContext as ChangeReviewViewModel;
            if (model is not null)
            {
                model.PropertyChanged += OnModelChanged;
                await model.RefreshAsync();
            }

            Show();
        };
        ActualThemeVariantChanged += (_, _) => Show();
    }

    private static string Sign(ChangeState state) => state switch
    {
        ChangeState.Added => "+",
        ChangeState.Removed => "−",
        ChangeState.Changed => "~",
        _ => " ",
    };

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChangeReviewViewModel.Diff) or nameof(ChangeReviewViewModel.Selected))
        {
            Dispatcher.UIThread.Post(Show);
        }
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var found) && found is IBrush brush ? brush : fallback;

    private IBrush ColourOf(ChangeState state) => state switch
    {
        ChangeState.Added => Brush("UiSuccess", Brushes.SeaGreen),
        ChangeState.Removed => Brush("UiDanger", Brushes.IndianRed),
        ChangeState.Changed => Brush("UiAccent", Brushes.DodgerBlue),
        _ => Brush("UiBorder", Brushes.Gray),
    };

    private void Show()
    {
        Surface.Children.Clear();
        ValuesPanel.Children.Clear();
        var selected = model?.Selected;
        StatementsText.Text = selected is null ? string.Empty : string.Join(
            "\n\n",
            selected.Statements.Select(s => "# " + s.Kind + " — " + s.Result + "\n" + s.Eql + "\n" + string.Join("\n", s.Updates.Select(u => "  " + u))));
        DecisionText.Text = selected is null ? string.Empty : DecisionOf(selected);
        var diff = model?.Diff;
        if (diff is null)
        {
            SummaryText.Text = selected is null ? "Select a change set to see what it would do." : "Working out what it would do…";
            return;
        }

        SummaryText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"+ {diff.Count(ChangeState.Added)} added   ~ {diff.Entities.Count(e => e.State == ChangeState.Changed)} changed   − {diff.Count(ChangeState.Removed)} removed (entities and links){(diff.SchemaChanges.Count > 0 ? $"   {diff.SchemaChanges.Count} type change(s), see Statements" : string.Empty)}");
        DrawGraph(diff);
        FillValues(diff);
    }

    private static string DecisionOf(ChangeSet set) => string.Create(
        CultureInfo.InvariantCulture,
        $"{set.Id}: {set.Status}\nProposed by {set.Proposer} at {set.CreatedAt.LocalDateTime:g}.{(set.DecidedAt is { } at ? $"\nDecided by {set.DecidedBy} at {at.LocalDateTime:g}." : string.Empty)}{(string.IsNullOrWhiteSpace(set.Note) ? string.Empty : "\n\n" + set.Note)}");

    private void DrawGraph(ChangeSetDiff diff)
    {
        var columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(Math.Max(1, diff.Entities.Count))));
        var centre = new Dictionary<string, Point>(StringComparer.Ordinal);
        for (var i = 0; i < diff.Entities.Count; i++)
        {
            centre[diff.Entities[i].Id] = new Point(
                8 + (NodeWidth / 2) + (i % columns * (NodeWidth + Gap)),
                8 + (NodeHeight / 2) + (i / columns * (NodeHeight + Gap)));
        }

        var rows = (diff.Entities.Count + columns - 1) / columns;
        Surface.Width = 16 + (columns * (NodeWidth + Gap));
        Surface.Height = 16 + (Math.Max(1, rows) * (NodeHeight + Gap));
        foreach (var link in diff.Links)
        {
            if (!centre.TryGetValue(link.FromId, out var from) || !centre.TryGetValue(link.ToId, out var to))
            {
                continue;
            }

            var colour = ColourOf(link.State);
            var angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
            var start = Edge(from, angle);
            var end = Edge(to, angle + Math.PI);
            Surface.Children.Add(new Line
            {
                StartPoint = start,
                EndPoint = end,
                Stroke = colour,
                StrokeThickness = link.State == ChangeState.Removed ? 2 : 1.5,
                StrokeDashArray = link.State == ChangeState.Removed ? [4, 3] : null,
            });
            Surface.Children.Add(new Polygon
            {
                Fill = colour,
                Points =
                [
                    end,
                    new Point(end.X - (9 * Math.Cos(angle - 0.4)), end.Y - (9 * Math.Sin(angle - 0.4))),
                    new Point(end.X - (9 * Math.Cos(angle + 0.4)), end.Y - (9 * Math.Sin(angle + 0.4))),
                ],
            });
            var label = new TextBlock { Text = Sign(link.State) + " " + link.Name, FontSize = 10, Foreground = colour };
            Canvas.SetLeft(label, ((start.X + end.X) / 2) + 3);
            Canvas.SetTop(label, ((start.Y + end.Y) / 2) - 7);
            Surface.Children.Add(label);
        }

        foreach (var entity in diff.Entities)
        {
            var colour = ColourOf(entity.State);
            var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            panel.Children.Add(new TextBlock { Text = (Sign(entity.State) + " " + entity.Label).Trim(), TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeight.SemiBold, MaxWidth = NodeWidth - 12 });
            if (entity.Type is { Length: > 0 })
            {
                panel.Children.Add(new TextBlock { Text = entity.Type, FontSize = 10, Opacity = 0.75 });
            }

            var box = new Border
            {
                Width = NodeWidth,
                Height = NodeHeight,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(entity.State == ChangeState.Unchanged ? 1 : 2),
                BorderBrush = colour,
                Background = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                Opacity = entity.State == ChangeState.Unchanged ? 0.7 : 1,
                Child = panel,
            };
            ToolTip.SetTip(box, entity.Id);
            Canvas.SetLeft(box, centre[entity.Id].X - (NodeWidth / 2));
            Canvas.SetTop(box, centre[entity.Id].Y - (NodeHeight / 2));
            Surface.Children.Add(box);
        }
    }

    private static Point Edge(Point centre, double angle)
    {
        var dx = Math.Cos(angle);
        var dy = Math.Sin(angle);
        var scale = Math.Min(
            dx == 0 ? double.MaxValue : (NodeWidth / 2) / Math.Abs(dx),
            dy == 0 ? double.MaxValue : (NodeHeight / 2) / Math.Abs(dy));
        return new Point(centre.X + (dx * scale), centre.Y + (dy * scale));
    }

    private void FillValues(ChangeSetDiff diff)
    {
        foreach (var entity in diff.Entities.Where(e => e.State != ChangeState.Unchanged))
        {
            var card = new StackPanel { Spacing = 2 };
            card.Children.Add(new TextBlock { Text = Sign(entity.State) + " " + entity.Label + (entity.Type is { Length: > 0 } ? "  (" + entity.Type + ")" : string.Empty), FontWeight = FontWeight.SemiBold, Foreground = ColourOf(entity.State) });
            foreach (var value in entity.Attributes.OrderBy(a => a.Name, StringComparer.Ordinal))
            {
                var text = value switch
                {
                    { Before: null } => $"+ {value.Name}: {value.After}",
                    { After: null } => $"− {value.Name}: {value.Before}",
                    _ => $"~ {value.Name}: {value.Before} → {value.After}",
                };
                card.Children.Add(new TextBlock { Text = text, FontFamily = new FontFamily("Cascadia Mono, Menlo, Consolas, monospace"), Margin = new Thickness(12, 0, 0, 0) });
            }

            ValuesPanel.Children.Add(card);
        }

        foreach (var link in diff.Links)
        {
            var from = diff.Entities.FirstOrDefault(e => e.Id == link.FromId)?.Label ?? link.FromId;
            var to = diff.Entities.FirstOrDefault(e => e.Id == link.ToId)?.Label ?? link.ToId;
            ValuesPanel.Children.Add(new TextBlock { Text = $"{Sign(link.State)} {from} —{link.Name}→ {to}", Foreground = ColourOf(link.State) });
        }

        if (ValuesPanel.Children.Count == 0)
        {
            ValuesPanel.Children.Add(new TextBlock { Text = "This change set changes no entities or links; see Statements for type changes." });
        }
    }
}
