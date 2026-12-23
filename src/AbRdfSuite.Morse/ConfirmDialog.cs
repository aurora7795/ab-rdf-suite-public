using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AbRdfSuite.Morse;

/// <summary>Asks before something that cannot be undone. Cancel is the default; only the named button closes with <see langword="true"/>.</summary>
public sealed class ConfirmDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="ConfirmDialog"/> class.</summary>
    /// <param name="question">What is about to happen.</param>
    /// <param name="action">The label of the button that goes ahead.</param>
    public ConfirmDialog(string question, string action)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(action);
        Question = question;
        Title = action;
        DialogSizing.Apply(this, 420, 180);
        var ok = new Button { Name = "OkButton", Content = action, Classes = { "ghost", "danger" } };
        var cancel = new Button { Name = "CancelButton", Content = "Cancel", IsCancel = true, IsDefault = true };
        ok.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { cancel, ok } };
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children = { new TextBlock { Text = question, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, buttons },
            },
        };
    }

    /// <summary>Gets the question shown.</summary>
    public string Question { get; }
}
