using System.Text;
using System.Xml.Linq;
using AbRdfSuite.Ariadne.Exceptions;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// The rows that earlier statements of a transaction named with <c>QUERYAS</c>, and the substitution of <c>%alias.column</c> into later statements.
/// </summary>
/// <remarks>
/// A search puts each result row under its alias; <c>CREATE ENTITY ... QUERYAS</c> puts one row with a <c>UID</c> column. A statement that
/// uses <c>%alias.column</c> runs once per row; when it uses several aliases they are joined row by row (an alias with one row
/// serves every row of the others). A reference to an alias or column that is not known is left as written, so the store answers as it always did.
/// </remarks>
internal sealed class QueryParameters
{
    private readonly Dictionary<string, List<Dictionary<string, string>>> _aliases = new(StringComparer.Ordinal);

    public void Clear() => _aliases.Clear();

    /// <summary>Remembers the rows of a result that carries a <c>queryAs</c>.</summary>
    public void Record(XElement result)
    {
        var alias = ((string?)result.Attribute("queryAs"))?.TrimStart('%');
        if (string.IsNullOrEmpty(alias))
        {
            return;
        }

        var rows = new List<Dictionary<string, string>>();
        foreach (var tabular in result.Elements("TabularResult"))
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var cell in tabular.Elements("Result"))
            {
                row[(string?)cell.Attribute("name") ?? string.Empty] = (string?)cell.Attribute("value") ?? string.Empty;
            }

            rows.Add(row);
        }

        if (rows.Count == 0 && result.Element("UID") is { } uid)
        {
            rows.Add(new Dictionary<string, string>(StringComparer.Ordinal) { ["UID"] = uid.Value });
        }

        _aliases[alias] = rows;
    }

    /// <summary>Expands a statement into one statement per row.</summary>
    /// <param name="statement">One EQL statement.</param>
    /// <param name="maxRows">The most statements one statement may become.</param>
    /// <param name="skipped">Why nothing was run, or <see langword="null"/>.</param>
    /// <returns><see langword="null"/> when the statement uses no known alias (run it as written), otherwise the statements to run.</returns>
    public IReadOnlyList<string>? Expand(string statement, int maxRows, out string? skipped)
    {
        skipped = null;
        var references = References(statement).Where(r => IsKnown(r.Alias, r.Column)).ToList();
        if (references.Count == 0)
        {
            return null;
        }

        var used = references.Select(r => r.Alias).Distinct(StringComparer.Ordinal).ToList();
        var counts = used.ToDictionary(a => a, a => _aliases[a].Count, StringComparer.Ordinal);
        var empty = used.Where(a => counts[a] == 0).ToList();
        if (empty.Count > 0)
        {
            skipped = $"Skipped: no rows for parameter '{empty[0]}', statement not run.";
            return [];
        }

        var total = counts.Values.Max();
        var mismatch = used.Where(a => counts[a] != 1 && counts[a] != total).ToList();
        if (mismatch.Count > 0)
        {
            skipped = $"Skipped: parameters '{used[0]}' ({counts[used[0]]} rows) and '{mismatch[0]}' ({counts[mismatch[0]]} rows) cannot be joined row by row, statement not run.";
            return [];
        }

        if (total > maxRows)
        {
            throw new AriadneGeneralException($"A statement would run {total} times for its query parameters; the limit is {maxRows}.");
        }

        var expanded = new List<string>(total);
        for (var i = 0; i < total; i++)
        {
            expanded.Add(Substitute(statement, (alias, column) =>
            {
                if (!IsKnown(alias, column))
                {
                    return null;
                }

                var rows = _aliases[alias];
                return rows[rows.Count == 1 ? 0 : i][column];
            }));
        }

        return expanded;
    }

    private bool IsKnown(string alias, string column) =>
        _aliases.TryGetValue(alias, out var rows) && (rows.Count == 0 || rows[0].ContainsKey(column));

    private static List<(string Alias, string Column)> References(string statement)
    {
        var found = new List<(string, string)>();
        Substitute(statement, (alias, column) =>
        {
            found.Add((alias, column));
            return null;
        });
        return found;
    }

    /// <summary>Replaces each <c>%alias.column</c> outside quotes with what <paramref name="value"/> gives (a null leaves it as written).</summary>
    private static string Substitute(string statement, Func<string, string, string?> value)
    {
        var text = new StringBuilder();
        var inQuote = false;
        for (var i = 0; i < statement.Length; i++)
        {
            var c = statement[i];
            if (c == '\'')
            {
                inQuote = !inQuote;
            }
            else if (c == '%' && !inQuote && TryReference(statement, i, out var alias, out var column, out var end))
            {
                var replacement = value(alias, column);
                if (replacement is not null)
                {
                    text.Append(column == "UID" ? replacement : Quote(replacement));
                    i = end - 1;
                    continue;
                }
            }

            text.Append(c);
        }

        return text.ToString();
    }

    private static bool TryReference(string text, int percent, out string alias, out string column, out int end)
    {
        alias = column = string.Empty;
        end = percent;
        var i = percent + 1;
        var aliasStart = i;
        while (i < text.Length && char.IsAsciiLetterOrDigit(text[i]))
        {
            i++;
        }

        if (i == aliasStart || i >= text.Length || text[i] != '.')
        {
            return false;
        }

        alias = text[aliasStart..i];
        var columnStart = ++i;
        while (i < text.Length && char.IsAsciiLetterOrDigit(text[i]))
        {
            i++;
        }

        if (i == columnStart)
        {
            return false;
        }

        column = text[columnStart..i];
        end = i;
        return true;
    }

    private static string Quote(string value)
    {
        if (value.Contains('\'', StringComparison.Ordinal))
        {
            throw new AriadneGeneralException("A query parameter value that contains a single quote cannot be used in an EQL statement.");
        }

        return "'" + value + "'";
    }
}
