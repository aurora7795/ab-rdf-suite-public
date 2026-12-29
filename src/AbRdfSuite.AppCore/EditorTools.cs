using System.Text;
using System.Text.RegularExpressions;

namespace AbRdfSuite.AppCore;

/// <summary>A change to editor text: remove some characters at an offset, insert others, and where the selection should end up.</summary>
/// <param name="Offset">Where the change starts.</param>
/// <param name="RemoveLength">How many characters are replaced.</param>
/// <param name="Insert">The new text.</param>
/// <param name="SelectionStart">The selection start after the change.</param>
/// <param name="SelectionLength">The selection length after the change.</param>
public sealed record TextEdit(int Offset, int RemoveLength, string Insert, int SelectionStart, int SelectionLength);

/// <summary>What to offer in the completion popup.</summary>
/// <param name="ReplaceStart">Where the word being completed starts.</param>
/// <param name="ReplaceLength">The length of that word.</param>
/// <param name="Items">The texts to offer, best first.</param>
public sealed record CompletionOffer(int ReplaceStart, int ReplaceLength, IReadOnlyList<string> Items);

/// <summary>Text tools of the query editor that need no UI: commenting lines and finding completions.</summary>
public static partial class EditorTools
{
    private static readonly string[] SparqlKeywords =
    [
        "SELECT", "DISTINCT", "REDUCED", "CONSTRUCT", "DESCRIBE", "ASK", "WHERE", "FROM", "NAMED", "GRAPH", "OPTIONAL", "UNION",
        "MINUS", "FILTER", "BIND", "VALUES", "SERVICE", "GROUP BY", "HAVING", "ORDER BY", "ASC", "DESC", "LIMIT", "OFFSET",
        "PREFIX", "BASE", "INSERT DATA", "DELETE DATA", "DELETE WHERE", "INSERT", "DELETE", "LOAD", "CLEAR", "DROP", "CREATE",
        "COPY", "MOVE", "ADD", "WITH", "USING", "COUNT", "SUM", "MIN", "MAX", "AVG", "SAMPLE", "GROUP_CONCAT", "REGEX", "STR",
        "LANG", "DATATYPE", "BOUND", "IF", "COALESCE", "EXISTS", "NOT EXISTS", "IN", "NOT IN", "CONTAINS", "STRSTARTS",
        "STRENDS", "LCASE", "UCASE", "ISIRI", "ISBLANK", "ISLITERAL", "SAMETERM",
    ];

    private static readonly string[] WellKnownPrefixes =
    [
        "rdf: <http://www.w3.org/1999/02/22-rdf-syntax-ns#>",
        "rdfs: <http://www.w3.org/2000/01/rdf-schema#>",
        "owl: <http://www.w3.org/2002/07/owl#>",
        "xsd: <http://www.w3.org/2001/XMLSchema#>",
        "skos: <http://www.w3.org/2004/02/skos/core#>",
        "foaf: <http://xmlns.com/foaf/0.1/>",
    ];

    /// <summary>Comments or uncomments the lines a selection touches.</summary>
    /// <param name="text">The whole editor text.</param>
    /// <param name="selectionStart">The selection start (the caret when the length is 0).</param>
    /// <param name="selectionLength">The selection length.</param>
    /// <param name="syntax">The highlighting name; it decides the comment marker.</param>
    /// <param name="comment"><see langword="true"/> to comment, <see langword="false"/> to uncomment, <see langword="null"/> to uncomment when every non-blank line is already commented and comment otherwise.</param>
    /// <returns>The change to make, or <see langword="null"/> when the syntax has no comments or nothing would change.</returns>
    public static TextEdit? ToggleComment(string text, int selectionStart, int selectionLength, string syntax, bool? comment = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (open, close) = CommentMarkers(syntax);
        if (open is null)
        {
            return null;
        }

        selectionStart = Math.Clamp(selectionStart, 0, text.Length);
        var selectionEnd = Math.Clamp(selectionStart + Math.Max(selectionLength, 0), selectionStart, text.Length);

        var blockStart = selectionStart == 0 ? 0 : text.LastIndexOf('\n', selectionStart - 1) + 1;
        var lastChar = selectionLength > 0 && selectionEnd > selectionStart && text[selectionEnd - 1] == '\n' ? selectionEnd - 1 : selectionEnd;
        var blockEnd = text.IndexOf('\n', lastChar) is var newline and >= 0 ? newline : text.Length;
        var lines = text[blockStart..blockEnd].Split('\n');

        var nonBlank = lines.Where(l => l.Trim().Length > 0).ToList();
        var allCommented = nonBlank.Count > 0 && nonBlank.All(l => IsCommented(l, open, close));
        var doComment = comment ?? !allCommented;

        var result = new StringBuilder();
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                result.Append('\n');
            }

            var line = lines[i];
            if (line.Trim().Length == 0)
            {
                result.Append(line);
            }
            else
            {
                result.Append(doComment ? Comment(line, open, close) : Uncomment(line, open, close));
            }
        }

        var replacement = result.ToString();
        if (replacement == text[blockStart..blockEnd])
        {
            return null;
        }

        return new TextEdit(blockStart, blockEnd - blockStart, replacement, blockStart, replacement.Length);
    }

    /// <summary>Finds what to offer for the word that ends at the caret.</summary>
    /// <param name="text">The whole editor text.</param>
    /// <param name="caret">The caret offset.</param>
    /// <param name="isSparql">Whether the text is SPARQL, which allows keyword and prefix completion.</param>
    /// <param name="force">Offer words even after one character; used when the user asks for completion.</param>
    /// <returns>The offer, or <see langword="null"/> when nothing fits.</returns>
    public static CompletionOffer? Complete(string text, int caret, bool isSparql = true, bool force = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        caret = Math.Clamp(caret, 0, text.Length);
        var start = WordStart(text, caret);
        var word = text[start..caret];
        var rest = text.Remove(start, caret - start);
        IEnumerable<string> candidates;
        if (word.Length > 0 && (word[0] == '?' || word[0] == '$'))
        {
            candidates = VariableRegex().Matches(rest).Select(m => word[0] + m.Groups[1].Value);
        }
        else if (word.Length > 0 && word[0] == '<')
        {
            candidates = IriRegex().Matches(rest).Select(m => "<" + m.Groups[1].Value + ">");
        }
        else if (isSparql && word.Length >= (force ? 1 : 2) && char.IsLetter(word[0]))
        {
            candidates = PrefixNames(rest).Concat(WellKnownPrefixes.Select(p => p[..p.IndexOf(' ', StringComparison.Ordinal)])).Concat(SparqlKeywords);
        }
        else
        {
            return null;
        }

        var items = candidates
            .Where(c => c.StartsWith(word, StringComparison.OrdinalIgnoreCase) && !string.Equals(c, word, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return items.Count == 0 ? null : new CompletionOffer(start, caret - start, items);
    }

    /// <summary>Gets the <c>PREFIX</c> line to add for a well-known prefix such as <c>rdfs:</c>.</summary>
    /// <param name="prefixName">The prefix name with its colon.</param>
    /// <returns>The declaration, or <see langword="null"/> when the prefix is not well known.</returns>
    public static string? PrefixDeclaration(string prefixName)
    {
        var known = WellKnownPrefixes.FirstOrDefault(p => p.StartsWith(prefixName + " ", StringComparison.Ordinal));
        return known is null ? null : "PREFIX " + known;
    }

    private static (string? Open, string? Close) CommentMarkers(string syntax) => syntax switch
    {
        "RdfXml" => ("<!--", "-->"),
        "RdfJson" => (null, null),
        _ => ("#", null),
    };

    private static bool IsCommented(string line, string open, string? close)
    {
        var trimmed = line.Trim();
        return trimmed.StartsWith(open, StringComparison.Ordinal) && (close is null || trimmed.EndsWith(close, StringComparison.Ordinal));
    }

    private static string Comment(string line, string open, string? close)
    {
        var indent = line.Length - line.TrimStart().Length;
        var body = line[indent..];
        return line[..indent] + open + " " + body + (close is null ? string.Empty : " " + close);
    }

    private static string Uncomment(string line, string open, string? close)
    {
        if (!IsCommented(line, open, close))
        {
            return line;
        }

        var indent = line.Length - line.TrimStart().Length;
        var body = line[indent..].TrimEnd();
        body = body[open.Length..];
        if (close is not null)
        {
            body = body[..^close.Length];
        }

        if (body.StartsWith(' '))
        {
            body = body[1..];
        }

        if (close is not null && body.EndsWith(' '))
        {
            body = body[..^1];
        }

        return line[..indent] + body;
    }

    private static IEnumerable<string> PrefixNames(string text) =>
        PrefixRegex().Matches(text).Select(m => m.Groups[1].Value + ":");

    private static int WordStart(string text, int caret)
    {
        // An IRI being typed: an opening angle bracket with no space or closing bracket after it.
        var open = caret == 0 ? -1 : text.LastIndexOf('<', caret - 1);
        if (open >= 0 && text.AsSpan(open, caret - open).IndexOfAny([' ', '\t', '\r', '\n', '>']) < 0)
        {
            return open;
        }

        var start = caret;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] is '_' or ':' or '-'))
        {
            start--;
        }

        return start > 0 && text[start - 1] is '?' or '$' ? start - 1 : start;
    }

    [GeneratedRegex(@"[?$]([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex VariableRegex();

    [GeneratedRegex(@"<([^<>\s""{}|^`\\]+)>")]
    private static partial Regex IriRegex();

    [GeneratedRegex(@"(?i)\bPREFIX\s+([A-Za-z0-9_\-]*):")]
    private static partial Regex PrefixRegex();
}
