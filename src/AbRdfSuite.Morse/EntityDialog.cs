using AbRdfSuite.AppCore;
using AbRdfSuite.Ui;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AbRdfSuite.Morse;

/// <summary>The dialog that asks for the values of a new or existing entity. OK checks them and closes with <see langword="true"/>.</summary>
public sealed class EntityDialog : Window
{
    private readonly TextBlock problem = new() { Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#E5534B")), TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    /// <summary>Initializes a new instance of the <see cref="EntityDialog"/> class.</summary>
    /// <param name="form">The form to fill in.</param>
    public EntityDialog(EntityFormViewModel form)
    {
        ArgumentNullException.ThrowIfNull(form);
        Form = form;
        Title = form.Title;
        DialogSizing.Apply(this, 460, 170 + (form.Fields.Count * 40));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(12) };
        AddRow(grid, "Label", new TextBox { Name = "LabelBox", Text = form.Label, PlaceholderText = "shown on the canvas (optional)" }, (box, text) => form.Label = text);
        foreach (var field in form.Fields)
        {
            var captured = field;
            AddRow(grid, $"{field.Name} ({field.DataType})", new TextBox { Name = "Field_" + field.Name, Text = field.Text }, (box, text) => captured.Text = text);
        }

        var ok = new Button { Name = "OkButton", Content = "OK", IsDefault = true };
        var cancel = new Button { Name = "CancelButton", Content = "Cancel", IsCancel = true };
        ok.Click += (_, _) =>
        {
            foreach (var update in updates)
            {
                update();
            }

            if (form.Validate() is { } message)
            {
                problem.Text = message;
                return;
            }

            Close(true);
        };
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 12, 0, 0), Children = { ok, cancel } };
        Content = new ScrollViewer { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = new StackPanel { Children = { grid, problem, buttons }, Margin = new Thickness(4) } };
    }

    private readonly List<Action> updates = [];

    /// <summary>Gets the form.</summary>
    public EntityFormViewModel Form { get; }

    private void AddRow(Grid grid, string caption, TextBox box, Action<TextBox, string> apply)
    {
        var row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var text = new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };
        box.Margin = new Thickness(0, 0, 0, 6);
        Grid.SetRow(text, row);
        Grid.SetRow(box, row);
        Grid.SetColumn(box, 1);
        grid.Children.Add(text);
        grid.Children.Add(box);
        updates.Add(() => apply(box, box.Text ?? string.Empty));
    }
}

/// <summary>The dialog that asks which link type joins two entities. OK closes with <see langword="true"/> and <see cref="Chosen"/> set.</summary>
public sealed class LinkDialog : Window
{
    private readonly ComboBox choices;

    /// <summary>Initializes a new instance of the <see cref="LinkDialog"/> class.</summary>
    /// <param name="from">The entity the link starts at.</param>
    /// <param name="to">The entity it ends at.</param>
    /// <param name="options">The link types that fit.</param>
    public LinkDialog(CanvasNode from, CanvasNode to, IReadOnlyList<LinkTypeInfo> options)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(options);
        Title = "New link";
        DialogSizing.Apply(this, 400, 190);
        choices = new ComboBox { Name = "LinkTypeBox", ItemsSource = options.Select(o => o.Name).ToList(), SelectedIndex = options.Count > 0 ? 0 : -1, HorizontalAlignment = HorizontalAlignment.Stretch };
        var ok = new Button { Name = "OkButton", Content = "OK", IsDefault = true };
        var cancel = new Button { Name = "CancelButton", Content = "Cancel", IsCancel = true };
        ok.Click += (_, _) =>
        {
            if (choices.SelectedIndex >= 0)
            {
                Chosen = options[choices.SelectedIndex];
                Close(true);
            }
        };
        cancel.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = $"{from.Label}  →  {to.Label}", FontWeight = Avalonia.Media.FontWeight.SemiBold },
                choices,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };
    }

    /// <summary>Gets the link type the user chose, or <see langword="null"/>.</summary>
    public LinkTypeInfo? Chosen { get; private set; }
}
