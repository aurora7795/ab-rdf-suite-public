using System.Text;

namespace AbRdfSuite.AppCore;

/// <summary>Writes a table result as delimited text (RFC 4180 quoting).</summary>
public static class ResultExport
{
    /// <summary>Gets the result as CSV with a header row and CRLF line ends.</summary>
    /// <param name="result">A table or graph result; other kinds give an empty string.</param>
    /// <returns>The CSV text.</returns>
    public static string ToCsv(WorkbenchResult result) => Write(result, ',');

    /// <summary>Gets the result as tab-separated values with a header row.</summary>
    /// <param name="result">A table or graph result; other kinds give an empty string.</param>
    /// <returns>The TSV text.</returns>
    public static string ToTsv(WorkbenchResult result) => Write(result, '\t');

    private static string Write(WorkbenchResult result, char separator)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Kind is not (WorkbenchResultKind.Table or WorkbenchResultKind.Graph))
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        AppendLine(text, result.Columns, separator);
        foreach (var row in result.Rows)
        {
            AppendLine(text, row, separator);
        }

        return text.ToString();
    }

    private static void AppendLine(StringBuilder text, IReadOnlyList<string> cells, char separator)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                text.Append(separator);
            }

            var cell = cells[i];
            if (cell.AsSpan().IndexOfAny([separator, '"', '\r', '\n']) >= 0)
            {
                text.Append('"').Append(cell.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
            }
            else
            {
                text.Append(cell);
            }
        }

        text.Append("\r\n");
    }
}
