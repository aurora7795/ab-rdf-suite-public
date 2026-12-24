using System.Text;
using System.Xml.Linq;
using AbRdfSuite.Ariadne;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Exceptions;
using AbRdfSuite.Ariadne.NetworkSearch;
using AbRdfSuite.Ariadne.Xml;

namespace AbRdfSuite.AppCore;

/// <summary>What one EQL statement produced.</summary>
public enum EqlOutcomeKind
{
    /// <summary>A table of rows, from a search.</summary>
    Table,

    /// <summary>A one-line answer, such as "Person added".</summary>
    Message,

    /// <summary>A description of a type, shown as indented XML.</summary>
    Description,

    /// <summary>The statement failed. See <see cref="EqlOutcome.Diagnostic"/>.</summary>
    Error,
}

/// <summary>A problem found in a script, positioned in the whole script (1-based line and column).</summary>
/// <param name="Message">What is wrong.</param>
/// <param name="Line">The line, or 0 when the problem has no position.</param>
/// <param name="Column">The column, or 0 when the problem has no position.</param>
public sealed record EqlDiagnostic(string Message, int Line, int Column);

/// <summary>The result of one statement of a script.</summary>
/// <param name="Statement">The statement text.</param>
/// <param name="Kind">What it produced.</param>
/// <param name="Columns">Column names for a table.</param>
/// <param name="Rows">Rows for a table.</param>
/// <param name="Message">The answer, the description, or the error text.</param>
/// <param name="Sparql">The SPARQL that was sent to the store for this statement, in order.</param>
/// <param name="Diagnostic">The problem, for an error.</param>
/// <param name="Networks">The networks of a network search, otherwise <see langword="null"/>.</param>
public sealed record EqlOutcome(
    string Statement,
    EqlOutcomeKind Kind,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    string Message,
    IReadOnlyList<string> Sparql,
    EqlDiagnostic? Diagnostic = null,
    IReadOnlyList<NetworkSearchResult>? Networks = null);

/// <summary>
/// Runs EQL scripts for a UI: parses each statement (so errors carry a position in the script), runs it through an
/// <see cref="AriadneSession"/>, turns the answer into a table or message, and records the SPARQL the store received.
/// A script stops at its first error. The session is kept between runs, so a transaction can span several runs.
/// </summary>
public sealed class EqlConsole
{
    private readonly AriadneSession session;
    private readonly RecordingConnector recorder;
    private readonly EqlTranslator translator = new();

    /// <summary>Initializes a new instance of the <see cref="EqlConsole"/> class.</summary>
    /// <param name="connector">The store to run against.</param>
    /// <param name="defaultNamespace">The namespace for type names that are not IRIs.</param>
    public EqlConsole(IStoreConnector connector, string defaultNamespace = "")
    {
        ArgumentNullException.ThrowIfNull(connector);
        recorder = new RecordingConnector(connector);
        session = new AriadneSession(recorder, translator, defaultNamespace: defaultNamespace);
    }

    /// <summary>Gets a value indicating whether a transaction opened by a previous run is still open.</summary>
    public bool InTransaction => session.InTransaction;

    /// <summary>Checks the syntax of a script without running it.</summary>
    /// <param name="script">The script.</param>
    /// <returns>The problems found, at most one per statement; empty when the script parses.</returns>
    public IReadOnlyList<EqlDiagnostic> Check(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var problems = new List<EqlDiagnostic>();
        foreach (var (text, line, column) in SplitWithPositions(script))
        {
            try
            {
                translator.Compile(text);
            }
            catch (EqlSyntaxException ex)
            {
                problems.Add(Locate(ex, line, column));
            }
        }

        return problems;
    }

    /// <summary>Runs a script statement by statement.</summary>
    /// <param name="script">One or more statements separated by semicolons.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>One outcome per statement run; the last is the error when a statement failed.</returns>
    public async Task<IReadOnlyList<EqlOutcome>> RunAsync(string script, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        var outcomes = new List<EqlOutcome>();
        foreach (var (text, line, column) in SplitWithPositions(script))
        {
            cancellationToken.ThrowIfCancellationRequested();
            recorder.Clear();
            EqlOutcome outcome;
            try
            {
                var statement = translator.Compile(text);
                var answer = await session.ExecuteAsync(statement, cancellationToken).ConfigureAwait(false);
                outcome = Convert(text, answer);
            }
            catch (EqlSyntaxException ex)
            {
                outcome = Failed(text, Locate(ex, line, column));
            }
            catch (Exception ex) when (ex is AriadneGeneralException or StoreException or FormatException or InvalidOperationException or System.Xml.XmlException or HttpRequestException)
            {
                outcome = Failed(text, new EqlDiagnostic(ex.Message, line, column));
            }

            outcomes.Add(outcome with { Sparql = recorder.Statements });
            if (outcome.Kind == EqlOutcomeKind.Error)
            {
                break;
            }
        }

        return outcomes;
    }

    /// <summary>Splits a script at semicolons outside quotes, keeping where each statement starts.</summary>
    /// <param name="script">The script.</param>
    /// <returns>Each statement (with its semicolon) and the 1-based line and column of its first character.</returns>
    internal static List<(string Text, int Line, int Column)> SplitWithPositions(string script)
    {
        var statements = new List<(string, int, int)>();
        var current = new StringBuilder();
        int line = 1, column = 1, startLine = 1, startColumn = 1;
        char? quote = null;
        void Flush()
        {
            var text = current.ToString();
            var trimmed = text.TrimStart();
            if (trimmed.Trim().Length > 0)
            {
                var skipped = text[..^trimmed.Length];
                var newlines = skipped.Count(c => c == '\n');
                var lines = startLine + newlines;
                var cols = newlines == 0 ? startColumn + skipped.Length : skipped.Length - skipped.LastIndexOf('\n');
                statements.Add((trimmed.TrimEnd() + ";", lines, cols));
            }

            current.Clear();
        }

        foreach (var c in script)
        {
            if (current.Length == 0)
            {
                startLine = line;
                startColumn = column;
            }

            if (quote is null && c == ';')
            {
                Flush();
            }
            else
            {
                if (quote is null && (c == '\'' || c == '"'))
                {
                    quote = c;
                }
                else if (c == quote)
                {
                    quote = null;
                }

                current.Append(c);
            }

            if (c == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }

        Flush();
        return statements;
    }

    private static EqlDiagnostic Locate(EqlSyntaxException ex, int statementLine, int statementColumn) =>
        new(ex.Message, statementLine + ex.Line - 1, ex.Line == 1 ? statementColumn + ex.Column - 1 : ex.Column);

    private static EqlOutcome Failed(string statement, EqlDiagnostic diagnostic) =>
        new(statement, EqlOutcomeKind.Error, [], [], diagnostic.Message, [], diagnostic);

    private static EqlOutcome Convert(string statement, string answer)
    {
        var results = XDocument.Parse(answer).Root!.Elements().ToList();
        if (results.Count == 0)
        {
            return new EqlOutcome(statement, EqlOutcomeKind.Message, [], [], "Done.", []);
        }

        var first = results[0];
        if (first.Name.LocalName == "Error")
        {
            return Failed(statement, new EqlDiagnostic(string.Concat(first.Descendants().Where(e => !e.HasElements).Select(e => e.Value)), 0, 0));
        }

        if (first.Name.LocalName == "SearchResults")
        {
            var networks = first.Elements("SearchResult").Select((network, index) => (IReadOnlyList<string>)
            [
                (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                string.Join(", ", network.Elements("SearchEntity").Select(e => (string?)e.Attribute("label") ?? (string?)e.Attribute("UID") ?? string.Empty)),
                string.Join(", ", network.Elements("SearchLink").Select(l => $"{Short((string?)l.Attribute("FromUID"))} -{(string?)l.Attribute("Description")}-> {Short((string?)l.Attribute("ToUID"))}")),
            ]).ToList();
            var graphs = first.Elements("SearchResult").Select(network => new NetworkSearchResult(
                [.. network.Elements("SearchEntity").Select(e => new NetworkResultEntity((string?)e.Attribute("UID") ?? string.Empty, (string?)e.Attribute("label") ?? (string?)e.Attribute("UID") ?? string.Empty))],
                [.. network.Elements("SearchLink").Select(l => new NetworkResultLink((string?)l.Attribute("FromUID") ?? string.Empty, (string?)l.Attribute("ToUID") ?? string.Empty, (string?)l.Attribute("Description") ?? string.Empty))])).ToList();
            return new EqlOutcome(statement, EqlOutcomeKind.Table, ["Network", "Entities", "Links"], networks, networks.Count + " network(s).", [], null, graphs);
        }

        if (first.Name.LocalName == "QueryResult" && (string?)first.Attribute("type") == "searchResult")
        {
            var rows = first.Elements("TabularResult").ToList();
            var columns = rows.Count == 0
                ? []
                : rows[0].Elements("Result").Select(r => (string?)r.Attribute("name") ?? string.Empty).ToList();
            var data = rows.Select(row => (IReadOnlyList<string>)row.Elements("Result").Select(r => (string?)r.Attribute("value") ?? string.Empty).ToList()).ToList();
            return new EqlOutcome(statement, EqlOutcomeKind.Table, columns, data, data.Count + " row(s).", []);
        }

        if (first.Name.LocalName.StartsWith("Describe", StringComparison.Ordinal) || first.Elements().Any(e => e.Name.LocalName != "Message" && e.Name.LocalName != "UID"))
        {
            return new EqlOutcome(statement, EqlOutcomeKind.Description, [], [], first.ToString(), []);
        }

        var message = first.Elements("Message").Select(m => m.Value).DefaultIfEmpty(first.Value).First();
        var uid = first.Element("UID")?.Value;
        var failedPrefixes = new[] { "could not", "not added", "not deleted", "does not exist", "doesn't exist", "Transaction Error" };
        var kind = failedPrefixes.Any(p => message.Contains(p, StringComparison.OrdinalIgnoreCase)) ? EqlOutcomeKind.Error : EqlOutcomeKind.Message;
        var text = uid is null ? message : message + " (" + uid + ")";
        return kind == EqlOutcomeKind.Error
            ? Failed(statement, new EqlDiagnostic(text, 0, 0))
            : new EqlOutcome(statement, kind, [], [], text, []);
    }

    private static string Short(string? iri)
    {
        if (string.IsNullOrEmpty(iri))
        {
            return string.Empty;
        }

        var cut = iri.LastIndexOfAny(['#', '/']);
        return cut >= 0 && cut < iri.Length - 1 ? iri[(cut + 1)..] : iri;
    }
}

/// <summary>Passes every request to a connector and keeps a copy of the SPARQL text, so a UI can show what EQL turned into.</summary>
internal sealed class RecordingConnector(IStoreConnector inner) : IStoreConnector
{
    private readonly List<string> statements = [];

    public Uri? DefaultGraph => inner.DefaultGraph;

    public IReadOnlyList<string> Statements => [.. statements];

    public void Clear() => statements.Clear();

    public Task<QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default)
    {
        statements.Add(sparqlQuery);
        return inner.QueryAsync(sparqlQuery, cancellationToken);
    }

    public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default)
    {
        statements.Add(sparqlUpdate);
        return inner.UpdateAsync(sparqlUpdate, cancellationToken);
    }
}
