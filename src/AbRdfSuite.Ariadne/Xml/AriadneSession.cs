using System.Xml.Linq;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Transactions;

namespace AbRdfSuite.Ariadne.Xml;

/// <summary>
/// Runs scripts of EQL or Ariadne XML statements, with <c>BeginTransaction</c> and <c>EndTransaction</c>.
/// This replaces the static state of the legacy <c>AriadneSparqlIo</c> (<c>InTransaction</c>, <c>TransactionMatrix</c>) with an instance.
/// </summary>
/// <remarks>
/// A session is not thread-safe. Inside a transaction, writes are buffered and sent in one update at
/// <c>EndTransaction</c>, so a read in the same transaction does not see them (see <see cref="StoreTransaction"/>).
/// Query parameters (<c>queryAs</c>) are not supported yet.
/// </remarks>
public sealed class AriadneSession
{
    private readonly IStoreConnector _connector;
    private readonly IEqlTranslator? _translator;
    private readonly Func<string, Uri?>? _graphFor;
    private readonly Func<string>? _newUid;
    private readonly string _defaultNamespace;
    private StoreTransaction? _transaction;

    /// <summary>Initializes a new instance of the <see cref="AriadneSession"/> class.</summary>
    /// <param name="connector">The store.</param>
    /// <param name="translator">Translates EQL to XML. Without one, only XML scripts can be run.</param>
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

        var documents = EqlStatements.Split(eql).Select(_translator.ToXml).ToList();
        return await RunAsync(documents, cancellationToken).ConfigureAwait(false);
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

    private async Task<string> RunAsync(List<string> documents, CancellationToken cancellationToken)
    {
        var results = new XElement("Results");
        foreach (var text in documents)
        {
            var document = XElement.Parse(text);
            if (document.Name.LocalName == "Transactions")
            {
                await RunTransactionControlAsync(document, results, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var executor = new AriadneXmlExecutor(_transaction is { IsFinished: false } ? _transaction : _connector, _graphFor, _newUid, _defaultNamespace);
            foreach (var result in await executor.ExecuteAsync(document, cancellationToken).ConfigureAwait(false))
            {
                results.Add(result);
            }
        }

        var output = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), results);
        using var writer = new Utf8StringWriter();
        output.Save(writer);
        return writer.ToString();
    }

    private async Task RunTransactionControlAsync(XElement document, XElement results, CancellationToken cancellationToken)
    {
        if (document.Element("BeginTransaction") is not null)
        {
            if (InTransaction)
            {
                results.Add(new XElement("QueryResult", "Transaction Error: Cannot begin transaction. Nested Transactions are currently not supported. Other queries in script will be run against existing transaction."));
            }
            else
            {
                _transaction = StoreTransaction.Begin(_connector);
            }

            return;
        }

        if (document.Element("EndTransaction") is not null)
        {
            if (_transaction is not { IsFinished: false } transaction)
            {
                results.Add(new XElement("QueryResult", "Transaction Error: Cannot end transaction. No current transaction in progress to end."));
                return;
            }

            _transaction = null;
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
    }
}
