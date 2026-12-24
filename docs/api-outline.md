# AbRdfSuite.Ariadne public API outline

Outline of the public surface of `src/AbRdfSuite.Ariadne` (targets `net10.0` and `net11.0`, dotNetRDF 3.5; package layout in [ADR 0008](adr/0008-package-layout-and-metadata.md)), as of 2026-12-22. Full member documentation is in the XML doc comments; generated reference documentation is tracked in issue #26.

All store access goes through `IStoreConnector` and the SPARQL 1.1 Protocol, so any conforming store works (see [ADR 0001](adr/0001-reference-triple-store.md)). Methods are async and take a `CancellationToken`.

| Namespace (`AbRdfSuite.Ariadne.`) | Purpose | Main types |
|---|---|---|
| `Connectors` | Talk to a triple store | `IStoreConnector`, `SparqlHttpConnector` (any SPARQL 1.1 endpoint), `LocalStoreConnector` (in-process, optional N-Quads file), `QueryResult`, `StoreException` |
| `Sparql` | Safe SPARQL construction | `SparqlTerms` (IRIs, literals, variables), `SparqlUpdateBuilder` (SPARQL 1.1 Update), `Triple`, `RdfNames` |
| `Model` | Entities, links and types | `AriadneEntity`, `AriadneEntityType`, `AriadneAttributeType`, `AriadneLink`, `AriadneLinkType`, `AriadneEntityAttribute`, `SemanticUri`, `AriadneOperator`, search query and filter types |
| `Shacl` | Validate data against the entity types | `ShaclService` (generate SHACL shapes from the schema, check a graph or document), `ShaclReport`, `ShaclValidationException`; `RdfTransfer.ValidateAgainstSchema` makes an import refuse non-conforming data |
| `Exceptions` | Error types | `AriadneGeneralException` and five subclasses |
| `Ddl` | Define entity, link and attribute types | `DdlService` (create, delete, rename, alter, bind, unbind), `DdlContext` |
| `Dml` | Create and change data | `DmlService`, with domain/range checks and duplicate-link detection |
| `Describe` | Read types back | `DescribeService`, `DescribeXml` |
| `Search` | Tabular search | `TabularSearchService` |
| `NetworkSearch` | Graph search (fixed, elastic and non-directional links) | `NetworkSearchService`, `NetworkSearchQuery`, `NetworkSearchResult` |
| `Reports` | Owned and owner reports | `ReportService` |
| `Transactions` | Buffered transactions over the Protocol | `StoreTransaction` (commit sends one request, rollback discards) |
| `Eql` | Entity Query Language | `EqlParser` (`ParseStatement` gives the syntax tree, `Parse` the legacy XML), the tree (`EqlStatement` and its records), `EqlExecutor` (runs a tree), `EqlXmlWriter`, `EqlTranslator`, `EqlLexer`, `EqlSyntaxException`; grammar in [eql-grammar.md](eql-grammar.md), design in [ADR 0009](adr/0009-eql-direct-compilation.md) |
| `Xml` | Legacy XML form and sessions | `AriadneSession` (runs EQL scripts from the syntax tree, or XML), `AriadneXmlExecutor`, `IEqlTranslator`, `IEqlCompiler`, `EqlStatements` |

## Typical use

```csharp
using var http = new HttpClient();
IStoreConnector store = new SparqlHttpConnector(http, new Uri("http://localhost:3030/ds/sparql"),
    new Uri("http://localhost:3030/ds/update"));
var result = await store.QueryAsync("SELECT * WHERE { ?s ?p ?o } LIMIT 10");
```

Run EQL through `AriadneSession` (see its XML docs and `tests/AbRdfSuite.Ariadne.Tests/Xml`).

## IRIs are stored in the form dotNetRDF gives them

dotNetRDF holds IRIs as `System.Uri`, so a few IRIs are stored in another form than the document wrote them: `http://example.org` becomes
`http://example.org/`, `http://example.org/café` becomes `http://example.org/caf%C3%A9`, escaped unreserved characters are decoded and the host
is lower-cased. Two forms of one IRI are two resources in a store. Write IRIs in the stored form, and query with it. `RdfTransfer.FindChangedIris`
scans a document before import, and the clients add a warning to the import message when it finds one (#215).
