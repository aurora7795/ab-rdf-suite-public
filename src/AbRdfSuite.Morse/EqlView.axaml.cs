using System.Xml;
using AbRdfSuite.AppCore;
using Avalonia.Controls;
using Avalonia.Data;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace AbRdfSuite.Morse;

/// <summary>The EQL tab: script editor, results, generated SPARQL and problems. It only moves data between controls and <see cref="EqlConsoleViewModel"/>.</summary>
public sealed partial class EqlView : UserControl
{
    private static readonly Lazy<IHighlightingDefinition> Highlighting = new(LoadHighlighting);

    private EqlConsoleViewModel? model;

    /// <summary>Initializes a new instance of the <see cref="EqlView"/> class.</summary>
    public EqlView()
    {
        InitializeComponent();
        Editor.SyntaxHighlighting = Highlighting.Value;
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        AttachedToVisualTree += (_, _) => ApplyTheme();
        RunButton.Click += async (_, _) =>
        {
            if (model is not null)
            {
                model.Script = Editor.Text;
                await model.RunAsync();
            }
        };
        CheckButton.Click += (_, _) =>
        {
            if (model is not null)
            {
                model.Script = Editor.Text;
                model.Check();
            }
        };
        CancelButton.Click += (_, _) => model?.Cancel();
        DraftButton.Click += async (_, _) =>
        {
            if (model?.Assistant is { } assistant)
            {
                await assistant.DraftAsync();
            }
        };
        CancelDraftButton.Click += (_, _) => model?.Assistant?.Cancel();
        RunDraftButton.Click += async (_, _) =>
        {
            if (model?.Assistant is { } assistant)
            {
                await assistant.RunAsync();
            }
        };
        CopyDraftButton.Click += (_, _) => model?.Assistant?.CopyToEditor();
        ProblemList.SelectionChanged += (_, _) =>
        {
            if (ProblemList.SelectedItem is EqlDiagnostic { Line: > 0 } problem && problem.Line <= Editor.Document.LineCount)
            {
                var line = Editor.Document.GetLineByNumber(problem.Line);
                Editor.CaretOffset = Math.Min(line.Offset + Math.Max(problem.Column - 1, 0), line.EndOffset);
                Editor.ScrollToLine(problem.Line);
                Editor.Focus();
            }
        };
        DataContextChanged += (_, _) => Attach(DataContext as EqlConsoleViewModel);
    }

    private void ApplyTheme()
    {
        HighlightingTheme.Apply(Highlighting.Value, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
        Editor.TextArea.TextView.Redraw();
    }

    private static IHighlightingDefinition LoadHighlighting()
    {
        var assembly = typeof(EqlView).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("eql.xshd", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = XmlReader.Create(stream);
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }

    private void Attach(EqlConsoleViewModel? next)
    {
        if (model is not null)
        {
            model.PropertyChanged -= OnModelChanged;
        }

        model = next;
        if (model is null)
        {
            return;
        }

        model.PropertyChanged += OnModelChanged;
        Editor.Text = model.Script;
        ShowSelected();
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EqlConsoleViewModel.Selected))
        {
            ShowSelected();
        }
        else if (e.PropertyName == nameof(EqlConsoleViewModel.Script) && model is not null && Editor.Text != model.Script)
        {
            Editor.Text = model.Script;
        }
    }

    private void ShowSelected()
    {
        ResultsGrid.Columns.Clear();
        ResultsGrid.ItemsSource = null;
        var outcome = model?.Selected;
        var isTable = outcome is { Kind: EqlOutcomeKind.Table };
        ResultsEmpty.IsVisible = outcome is null;
        ResultsGrid.IsVisible = isTable;
        MessageScroll.IsVisible = outcome is not null && !isTable;
        MessageText.Text = outcome is null || isTable ? string.Empty : outcome.Message;
        if (outcome is null || !isTable)
        {
            return;
        }

        for (var i = 0; i < outcome.Columns.Count; i++)
        {
            ResultsGrid.Columns.Add(new DataGridTextColumn { Header = outcome.Columns[i], Binding = new Binding($"[{i}]") });
        }

        ResultsGrid.ItemsSource = outcome.Rows;
    }
}
