using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace AbRdfSuite.RobinSparql;

/// <summary>One entry of the completion popup: text to insert, with an optional <c>PREFIX</c> line to add for a well-known prefix.</summary>
internal sealed class CompletionItem(string text, string? prefixDeclaration = null) : ICompletionData
{
    /// <inheritdoc/>
    public IImage? Image => null;

    /// <inheritdoc/>
    public string Text { get; } = text;

    /// <inheritdoc/>
    public object Content => Text;

    /// <inheritdoc/>
    public object? Description => prefixDeclaration;

    /// <inheritdoc/>
    public double Priority => 0;

    /// <inheritdoc/>
    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
    {
        textArea.Document.Replace(completionSegment, Text);
        if (prefixDeclaration is not null && !textArea.Document.Text.Contains(prefixDeclaration, StringComparison.Ordinal))
        {
            textArea.Document.Insert(0, prefixDeclaration + "\n");
        }
    }
}
