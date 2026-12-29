using System.Text.RegularExpressions;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Xml;
using VDS.RDF.Parsing;
using VDS.RDF.Query;

namespace AbRdfSuite.Mcp;

/// <summary>
/// Checks model-written queries before they reach the store: read-only, parsed, bounded. Anything refused comes back as a
/// <see cref="RefusedException"/> with a positioned message a model can fix.
/// </summary>
public static partial class QueryGuard
{
    /// <summary>Parses EQL and refuses everything except searches, <c>LIST</c> and <c>DESCRIBE</c>.</summary>
    /// <param name="eql">One or more statements separated by semicolons.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The statements as text, each ending with a semicolon, and their parsed forms.</returns>
    /// <exception cref="RefusedException">The script is empty, too long, malformed or would change data.</exception>
    public static IReadOnlyList<(string Text, EqlStatement Statement)> CheckEql(string eql, McpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(eql))
        {
            throw new RefusedException("empty", "The EQL text is empty.", "Send a statement such as: SELECT name FROM Person;");
        }

        var texts = EqlStatements.Split(eql);
        if (texts.Count > options.MaxStatements)
        {
            throw new RefusedException("too_many_statements", $"{texts.Count} statements sent; at most {options.MaxStatements} are allowed per call.", "Split the work over several calls.");
        }

        var parsed = new List<(string, EqlStatement)>();
        var searchFrom = 0;
        foreach (var text in texts)
        {
            var start = eql.IndexOf(text.TrimEnd(';'), searchFrom, StringComparison.Ordinal);
            var lineOffset = start < 0 ? 0 : eql.AsSpan(0, start).Count('\n');
            searchFrom = start < 0 ? searchFrom : start + text.TrimEnd(';').Length;
            EqlStatement statement;
            try
            {
                statement = EqlParser.ParseStatement(text);
            }
            catch (EqlSyntaxException e)
            {
                throw new RefusedException("syntax", e.Message, "Check the abrdf://eql/grammar resource or the write_eql prompt; fix the statement and send it again.", e.Line + lineOffset, e.Column);
            }

            if (statement is not (EqlSearch or EqlListEntityTypes or EqlListLinkTypes or EqlDescribeEntityType or EqlDescribeLinkType or EqlDescribeAttributeType))
            {
                throw new RefusedException(
                    "read_only",
                    $"{Describe(statement)} would change the store, and this server is read-only.",
                    "Only SELECT, LIST ALL_ENTITY_TYPES, LIST ALL_LINK_TYPES and DESCRIBE statements run here.");
            }

            parsed.Add((text, statement));
        }

        return parsed;
    }

    /// <summary>Parses EQL meant for a change set and refuses everything that only reads, and transactions (a change set is its own transaction).</summary>
    /// <param name="eql">One or more statements separated by semicolons.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The statements as text, each ending with a semicolon.</returns>
    /// <exception cref="RefusedException">The script is empty, too long, malformed, or holds a statement that does not change anything.</exception>
    public static IReadOnlyList<string> CheckProposal(string eql, McpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(eql))
        {
            throw new RefusedException("empty", "The EQL text is empty.", "Send a statement such as: CREATE ENTITY Person (name 'Ann', age 40);");
        }

        var texts = EqlStatements.Split(eql);
        if (texts.Count > options.MaxStatements)
        {
            throw new RefusedException("too_many_statements", $"{texts.Count} statements sent; at most {options.MaxStatements} are allowed per change set.", "Propose several smaller change sets.");
        }

        var searchFrom = 0;
        foreach (var text in texts)
        {
            var start = eql.IndexOf(text.TrimEnd(';'), searchFrom, StringComparison.Ordinal);
            var lineOffset = start < 0 ? 0 : eql.AsSpan(0, start).Count('\n');
            searchFrom = start < 0 ? searchFrom : start + text.TrimEnd(';').Length;
            EqlStatement statement;
            try
            {
                statement = EqlParser.ParseStatement(text);
            }
            catch (EqlSyntaxException e)
            {
                throw new RefusedException("syntax", e.Message, "Check the abrdf://eql/grammar resource or the write_eql prompt; fix the statement and send it again.", e.Line + lineOffset, e.Column);
            }

            if (statement is EqlSearch or EqlListEntityTypes or EqlListLinkTypes or EqlDescribeEntityType or EqlDescribeLinkType or EqlDescribeAttributeType)
            {
                throw new RefusedException("not_a_change", "A change set holds statements that change data or types, and this statement only reads.", "Use run_eql to read.");
            }

            if (statement is EqlBeginTransaction or EqlEndTransaction)
            {
                throw new RefusedException("not_a_change", "A change set is applied as one unit; leave out BEGIN and END TRANSACTION.", null);
            }
        }

        return texts;
    }

    /// <summary>Parses SPARQL, refuses everything except SELECT and ASK without <c>SERVICE</c>, and caps the rows asked for.</summary>
    /// <param name="sparql">The query.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The query text to send, with a LIMIT of one more than <see cref="McpOptions.MaxRows"/> so a cut-off can be seen.</returns>
    /// <exception cref="RefusedException">The query is empty, malformed, not read-only or federated.</exception>
    public static string CheckSparql(string sparql, McpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(sparql))
        {
            throw new RefusedException("empty", "The SPARQL text is empty.", "Send a query such as: SELECT * WHERE { ?s ?p ?o } LIMIT 10");
        }

        SparqlQuery query;
        try
        {
            query = new SparqlQueryParser().ParseFromString(sparql);
        }
        catch (RdfParseException e)
        {
            if (Update.IsMatch(StripLiterals(sparql)))
            {
                throw new RefusedException("read_only", "That looks like a SPARQL Update, and this server is read-only.", "Only SELECT and ASK queries run here.");
            }

            throw new RefusedException("syntax", e.Message, "Fix the query and send it again.", e.HasPositionInformation ? e.StartLine : null, e.HasPositionInformation ? e.StartPosition : null);
        }

        if (query.QueryType is not (SparqlQueryType.Select or SparqlQueryType.SelectAll or SparqlQueryType.SelectDistinct or SparqlQueryType.SelectAllDistinct or SparqlQueryType.SelectReduced or SparqlQueryType.SelectAllReduced or SparqlQueryType.Ask))
        {
            throw new RefusedException("read_only", $"Only SELECT and ASK queries run here, not {query.QueryType}.", "Rewrite it as a SELECT.");
        }

        if (Service.IsMatch(StripLiterals(sparql)))
        {
            throw new RefusedException("federation", "SERVICE (federated queries) is not allowed.", "Query this store only.");
        }

        if (query.QueryType != SparqlQueryType.Ask && (query.Limit < 0 || query.Limit > options.MaxRows))
        {
            query.Limit = options.MaxRows + 1;
        }

        return query.ToString();
    }

    private static string Describe(EqlStatement statement) => statement switch
    {
        EqlCreateEntityType or EqlAlterEntityType or EqlDeleteEntityType => "Changing an entity type",
        EqlCreateLinkType or EqlAlterLinkType or EqlDeleteLinkType => "Changing a link type",
        EqlCreateEntity => "CREATE ENTITY",
        EqlUpdateEntity => "UPDATE ENTITY",
        EqlDeleteEntity => "DELETE ENTITY",
        EqlCreateLink or EqlDeleteLink or EqlUpdateLink => "Changing a link",
        EqlBeginTransaction or EqlEndTransaction => "A transaction",
        _ => "This statement",
    };

    private static string StripLiterals(string sparql) => Literals.Replace(sparql, " ");

    [GeneratedRegex(@"\b(INSERT|DELETE|LOAD|CLEAR|DROP|CREATE|COPY|MOVE|ADD)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UpdatePattern();

    [GeneratedRegex(@"\bSERVICE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ServicePattern();

    // An IRI reference comes first so that a '#' inside <http://example.org/ns#a> is not taken for the start of a comment,
    // which would hide the rest of the line (including SERVICE) from the checks.
    [GeneratedRegex("<[^<>\"{}|^`\\\\\\x00-\\x20]*>|\"\"\"[\\s\\S]*?\"\"\"|'''[\\s\\S]*?'''|\"(?:[^\"\\\\\\n]|\\\\.)*\"|'(?:[^'\\\\\\n]|\\\\.)*'|#[^\\n]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LiteralPattern();

    private static Regex Update => UpdatePattern();

    private static Regex Service => ServicePattern();

    private static Regex Literals => LiteralPattern();
}
