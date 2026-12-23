using System.Xml.Linq;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Eql;
using AbRdfSuite.Ariadne.Transactions;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Runs scripts of EQL or Ariadne XML statements, with <c>BeginTransaction</c> and <c>EndTransaction</c>.
/// This replaces the static state of the legacy <c>AriadneSparqlIo</c> (<c>InTransaction</c>, <c>TransactionMatrix</c>) with an instance.
/// </summary>
/// <remarks>
/// A session is not thread-safe. Inside a transaction, writes are buffered and sent in one update at
/// <c>EndTransaction</c>, so a read in the same transaction does not see them (see <see cref="StoreTransaction"/>).
/// Query parameters work in EQL scripts: a statement named <c>QUERYAS %p</c> keeps its rows, and a later statement that uses
/// <c>%p.column</c> or <c>%p.UID</c> runs once per row. They last until the transaction ends, or, outside a transaction, until the script ends.
/// Ariadne XML documents are not expanded.
/// </remarks>
public sealed class AriadneSession
{
    private readonly IStoreConnector _connector;
    private readonly IEqlTranslator? _translator;
    private readonly Func<string, Uri?>? _graphFor;
    private readonly Func<string>? _newUid;
    private readonly string _defaultNamespace;
    private readonly QueryParameters _parameters = new();
    private StoreTransaction? _transaction;

    /// <summary>Initializes a new instance of the <see cref="AriadneSession"/> class.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="translator">Translates EQL. A translator that is also an <see cref="IEqlCompiler"/> (as <see cref="EqlTranslator"/> is) makes the session run EQL straight from the syntax tree; any other translator is asked for XML, which <see cref="AriadneXmlExecutor"/> runs. Without one, only XML scripts can be run.</param>
    /// <param name="graphFor">Chooses the graph for a namespace.</param>
    /// <param name="newUid">Makes identifiers for new entities.</param>
    /// <param name="defaultNamespace">The namespace for type names that are not IRIs.</param>
    public AriadneSession(IStoreConnector connector, IEqlTranslator? translator = null, Func<string, Uri?>? graphFor = null, Func<string>? newUid = null, string defaultNamespace = "")
    {
        ArgumentNullException.ThrowIfNull(connector);
        _connector = connector;
        _translator = translator;
        _graphFor = graphFor;
        _newUid = newUid;
        _defaultNamespace = defaultNamespace;
    }

    /// <summary>Gets or sets the most times one statement may run for the rows of its query parameters. The default is 1,000.</summary>
    public int MaxParameterRows { get; set; } = 1000;

    /// <summary>Gets a value indicating whether a transaction is open.</summary>
    public bool InTransaction => _transaction is { IsFinished: false };

    /// <summary>Runs a script of EQL statements separated by semicolons.</summary>
    /// <param name="eql">The script.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The <c>Results</c> document.</returns>
    /// <exception cref="InvalidOperationException">The session has no EQL translator.</exception>
    public async Task<string> ExecuteEqlAsync(string eql, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eql);
        if (_translator is null)
        {
            throw new InvalidOperationException("This session has no EQL translator; run Ariadne XML with ExecuteXmlAsync.");
        }

        // Every statement is translated before any runs, so a syntax error in the last one stops the script before it changes anything.
        var statements = EqlStatements.Split(eql);
        List<object> steps = [.. statements.Select(statement => (object)new ParameterizedStep(statement, Translate(statement)))];
        return await RunAsync(steps, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs one or more Ariadne XML documents.</summary>
    /// <param name="documents">The documents, one per statement.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The <c>Results</c> document.</returns>
    public Task<string> ExecuteXmlAsync(IEnumerable<string> documents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return RunAsync([.. documents], cancellationToken);
    }

    /// <summary>Runs one Ariadne XML document.</summary>
    /// <param name="xml">The document.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The <c>Results</c> document.</returns>
    public Task<string> ExecuteXmlAsync(string xml, CancellationToken cancellationToken = default) => RunAsync([xml], cancellationToken);

    /// <summary>Runs one parsed EQL statement, with no XML in between.</summary>
    /// <param name="statement">The statement, from <see cref="EqlParser.ParseStatement"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The <c>Results</c> document.</returns>
    public Task<string> ExecuteAsync(EqlStatement statement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return RunAsync([statement], cancellationToken);
    }

    private object Translate(string statement) => _translator is IEqlCompiler compiler ? compiler.Compile(statement) : _translator!.ToXml(statement);

    /// <summary>Runs steps in order: XML documents (text) and parsed EQL statements.</summary>
    private async Task<string> RunAsync(List<object> steps, CancellationToken cancellationToken)
    {
        var results = new XElement("Results");
        if (!InTransaction)
        {
            _parameters.Clear();
        }

        foreach (var step in ExpandedSteps(steps, results))
        {
            var connector = _transaction is { IsFinished: false } ? _transaction : _connector;
            var open = _transaction is { IsFinished: false } ? _transaction : null;
            var mark = open?.PendingCount ?? 0;
            try
            {
                switch (step)
                {
                    case EqlBeginTransaction:
                        BeginTransaction(results);
                        break;
                    case EqlEndTransaction:
                        await EndTransactionAsync(results, cancellationToken).ConfigureAwait(false);
                        break;
                    case EqlStatement statement:
                        var eqlExecutor = new EqlExecutor(connector, _graphFor, _newUid, _defaultNamespace);
                        foreach (var result in await eqlExecutor.ExecuteAsync(statement, cancellationToken).ConfigureAwait(false))
                        {
                            Add(results, result);
                        }

                        break;
                    default:
                        var document = XElement.Parse((string)step);
                        if (document.Name.LocalName == "Transactions")
                        {
                            await RunTransactionControlAsync(document, results, cancellationToken).ConfigureAwait(false);
                            break;
                        }

                        var executor = new AriadneXmlExecutor(connector, _graphFor, _newUid, _defaultNamespace);
                        foreach (var result in await executor.ExecuteAsync(document, cancellationToken).ConfigureAwait(false))
                        {
                            Add(results, result);
                        }

                        break;
                }
            }
            catch
            {
                // A failed statement must not leave part of itself in the transaction (#158).
                open?.RollbackTo(mark);
                throw;
            }
        }

        var output = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), results);
        using var writer = new Utf8StringWriter();
        output.Save(writer);
        return writer.ToString();
    }

    private void Add(XElement results, XElement result)
    {
        _parameters.Record(result);
        results.Add(result);
    }

    /// <summary>Turns steps that use query parameters into one step per row, when the step is reached, so earlier results are known.</summary>
    private IEnumerable<object> ExpandedSteps(List<object> steps, XElement results)
    {
        foreach (var step in steps)
        {
            if (step is not ParameterizedStep parameterized)
            {
                yield return step;
                continue;
            }

            var expanded = _parameters.Expand(parameterized.Text, MaxParameterRows, out var skipped);
            if (expanded is null)
            {
                yield return parameterized.Compiled;
                continue;
            }

            if (skipped is not null)
            {
                results.Add(new XElement("QueryResult", skipped));
                continue;
            }

            foreach (var statement in expanded)
            {
                yield return Translate(statement);
            }
        }
    }

    private sealed record ParameterizedStep(string Text, object Compiled);

    private async Task RunTransactionControlAsync(XElement document, XElement results, CancellationToken cancellationToken)
    {
        if (document.Element("BeginTransaction") is not null)
        {
            BeginTransaction(results);
            return;
        }

        if (document.Element("EndTransaction") is not null)
        {
            await EndTransactionAsync(results, cancellationToken).ConfigureAwait(false);
        }
    }

    private void BeginTransaction(XElement results)
    {
        if (InTransaction)
        {
            results.Add(new XElement("QueryResult", "Transaction Error: Cannot begin transaction. Nested Transactions are currently not supported. Other queries in script will be run against existing transaction."));
        }
        else
        {
            _transaction = StoreTransaction.Begin(_connector);
        }
    }

    private async Task EndTransactionAsync(XElement results, CancellationToken cancellationToken)
    {
        if (_transaction is not { IsFinished: false } transaction)
        {
            results.Add(new XElement("QueryResult", "Transaction Error: Cannot end transaction. No current transaction in progress to end."));
            return;
        }

        _transaction = null;
        _parameters.Clear();
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
    }
}
