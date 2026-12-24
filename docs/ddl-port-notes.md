# Port notes: DDL, DML, describe, search, reports, transactions and the local store

The legacy `DDLEntityType`, `DDLLinkType` and `DDLAttributeType` classes are replaced by `AbRdfSuite.Ariadne.Ddl.DdlService`, which exposes `EntityTypes`, `LinkTypes` and `AttributeTypes`. Every method is async, takes an `IStoreConnector`, builds SPARQL 1.1 through `SparqlTerms` and `SparqlUpdateBuilder`, and returns typed results instead of the legacy message strings and `XElement` results. Turning EQL XML into these calls belongs to the IO layer (#73).

## DDL

### Behaviour that differs from the legacy engine

- **Graphs.** Inserts go to one graph per scheme and authority (`DdlGraphs.PerAuthority`), or to the default graph (`DdlGraphs.DefaultGraph`). Reads and deletes match in the default graph and in every named graph, so they work whichever graph holds the data. The legacy graph IRI had no trailing slash (`http://example.org`); `Uri` normalizes it to `http://example.org/`, so data written by the legacy engine under the old graph IRI is still found by reads but new inserts land in the slash form. Decide on a migration before pointing this at a store with legacy data.
- **Bulk updates instead of loops.** Rename, delete and domain removal run as a few set-based updates rather than one query per row.
- **Entity type subject.** An entity type is stored under its name. The legacy code used the label as the subject on insert, so a label that differed from the name made the type invisible to its own existence check.
- **Parent class name.** The legacy code upper-cased the parent class name on insert and nowhere else. It is stored as given.
- **Removing a domain from an attribute type.** The legacy update deleted every triple of each affected entity. Only the attribute values are removed now.
- **Deleting an entity type** also removes `rdfs:domain` and `rdfs:range` references to it, which the legacy result message claimed but the code did not do.
- **Errors.** Missing records throw `AriadneRecordMissingException`; other refusals throw `AriadneGeneralException`. The legacy code returned message strings for several of these cases.
- **Data type change.** The legacy `dateTime` conversion of Virtuoso values is gone; values are not rewritten.
- **Link type flag.** `AriadneLinkType.IsUniDirectional` is stored as `owl:SymmetricProperty`. The name is kept from the legacy API but the flag means the link holds in both directions. `CREATE DIRECTIONAL_LINK_TYPE` clears it and `CREATE NON_DIRECTIONAL_LINK_TYPE` sets it, as the Types tab does. Before #252 the two EQL statements did the opposite; a link type created that way can be corrected with `ALTER LINK_TYPE name MODIFY_DIRECTIONALITY DIRECTIONAL;` (or `NON_DIRECTIONAL`).

### Not ported

- `deleteEntityByUID`, `UIDExistsInDB`, `getEntityByUID` and `parseEntityFromDataReader` are entity (DML) operations and move with #75. The link helper `getLinksByType` is no longer needed because links are renamed in one update.
- The XML parsing methods (`parseEntityTypes`, `parseAlterEntTypesXml` and similar) move with the EQL IO layer (#73).

## DML

`AbRdfSuite.Ariadne.Dml.DmlService` replaces `DMLEntity`, `DMLAttribute` and `DMLLink`. It exposes `Entities`, `Attributes`, `Links` and the `Schema` (DDL) service over the same store. The graph strategy and the "match in every graph" rule are the same as for DDL.

### Behaviour that differs from the legacy engine

- **Domain and range are enforced.** Adding an entity attribute checks that the attribute type has the entity's type in its domain (`AriadneDomainRangeException`). Adding a link checks the link type's domain and range; a link type with no domain or range accepts any entity type there. The legacy engine had the exception but never raised it for links.
- **Symmetric link types.** A link of an `owl:SymmetricProperty` link type is a duplicate when it exists in either direction, and may be created in either direction against the declared domain and range.
- **One update per entity.** All statements for a new entity are sent as one request after every check has passed, so a rejected entity leaves nothing behind.
- **Typed values.** Values are stored with the XSD range of the attribute type. The data type on `AriadneEntityAttribute` is ignored on write.
- **Entity identifiers.** New identifiers come from an injectable factory, defaulting to a GUID. The identifier is also returned.
- **Label.** `AddLabelAsync` fails when a label exists (the legacy check looked up the wrong subject); `SetLabelAsync` replaces it.
- **Edit.** `AttributeDml.SetAsync` replaces the existing value in one request. The legacy edit used `WHERE { ?x ?y ?z }`, which matches every triple in the store.
- **Delete entity** removes every statement with the entity as subject or object in one request rather than link by link.

### Not ported yet

- `ParseAdvancedUpdateEntity`, `deleteEntitiesViaQuery` and `alterEntity`/`createEntities`/`deleteEntities` XML handling. The first two need the tabular search engine (#77); the rest belong to the EQL IO layer (#73).

## Describe

`AbRdfSuite.Ariadne.Describe.DescribeService` reads entity types, link types and attribute types back as model objects, and `DescribeXml` renders them in the XML shapes the legacy engine returned. Snapshot tests pin each shape.

### Behaviour that differs from the legacy engine

- **Listing entity types** returns every `owl:Class`. The legacy query returned only direct subclasses of `owl:Thing`, so subclasses never appeared in the list.
- **Missing types** throw `AriadneRecordMissingException` instead of returning a "does not exist" element. The IO layer turns that back into the legacy message.
- **Order.** Lists are sorted by name, because the legacy output followed whatever order the store returned.

## Tabular search

`AbRdfSuite.Ariadne.Search.TabularSearchService` builds the SELECT for a `SimpleSearchQuery` (`BuildQueryAsync`) and runs it (`ExecuteAsync`, returning `QueryResult`).

### Behaviour that differs from the legacy engine

- **Escaping.** Every value goes through `SparqlTerms`. The legacy engine concatenated filter values into the query.
- **Typed comparisons.** Values are compared as the attribute type's XSD data type, so `age > 10` is numeric. The legacy engine compared raw text.
- **`NOT IN`.** Means none of the values. The legacy chain of `!=` joined with `||` was true for every row.
- **`NOTLIKE`** is applied. The legacy tabular engine ignored it.
- **Entity type namespaces.** Each `FROM` type keeps its own namespace; the legacy code used the first type's namespace for all of them.
- **Full-IRI attributes** are selected under their local name; the legacy code produced an invalid variable name.
- **Aliases** may name an entity type by alias or by name. The legacy check needed both to match.
- **Or-filters** are not evaluated, as in the legacy engine.

### Not ported

- `ParseSearchQueryFromXml`, `ParseSearchResultToXml` and `AriadneSearchEngine` (the dispatcher between tabular and network search) belong to the EQL IO layer (#73).

## Reports

`AbRdfSuite.Ariadne.Reports.ReportService` has `GetOwnedAsync` (everything an entity reaches by following IRI-valued statements, ignoring `rdf:type`) and `GetOwnersAsync` (the entity itself, then everything that reaches it). Each IRI is listed once and cycles end; the legacy loops remembered nothing, so a cycle never ended and an entity reached twice was listed twice. Both run as one query using a SPARQL 1.1 property path. Results are sorted. `GetOwnedAsync` never lists the entity itself.

## Transactions

The SPARQL 1.1 Protocol has no transactions, so `AbRdfSuite.Ariadne.Transactions.StoreTransaction` buffers them (#79):

- `StoreTransaction.Begin(connector)` returns an `IStoreConnector`. Pass it to `DdlService`, `DmlService` and the other services in place of the store.
- Updates are held back. `CommitAsync` sends them in order as one SPARQL Update request, which Fuseki and Oxigraph apply atomically. `Rollback` throws them away without contacting the store. A failed commit keeps the buffer and leaves the transaction open.
- Queries go to the store and see committed data only. Code that checks before it writes cannot create a type and an instance of it in one transaction; commit between the two.
- There is no locking: isolation from other writers is whatever the store gives.
- Transactions do not nest, and a finished transaction rejects further use. Both raise `AriadneTransactionException`, with the flag the legacy engine used (`true` for a failure at the start, `false` for use after the end).
- The legacy `TransactionMatrix` (results of earlier statements in a script feeding later ones as parameters) belongs to the EQL IO layer (#73) and is not part of this class.

## Local store (the legacy CSV connector)

The legacy `CsvFileDbConnector` was not a CSV reader: it held an N-Triples file in memory with dotNetRDF and rewrote it after every update. `LocalStoreConnector` keeps that idea and fixes what was wrong with it (#80):

- It is a quad store, so named graphs work as they do on a server, and the file is N-Quads. A legacy N-Triples file loads as the default graph.
- Updates are SPARQL 1.1 parsed in full before anything changes, so a syntax error leaves the store and the file alone. The file is written to a temporary file and moved over the original.
- Update requests are detected by parsing, not by searching the text for words such as `DELETE` (the legacy check treated a query mentioning one of them as an update). Only SELECT and ASK queries are accepted by `QueryAsync`.
- It writes nothing to the console, and the query buffer the legacy class kept in a static field is gone.
- Operations run one at a time, so the connector can be shared between threads. Two processes must not share a file.
