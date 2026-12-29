# ADR 0004: Ariadne XML layer and network search

- Status: accepted
- Date: 2026-12-22

## Context

The typed services (DDL, DML, describe, tabular search, reports, transactions) are ported. Two parts of the legacy
`AriadneEngine` remain: the XML front door (`AriadneSparqlIO`, #73) that turns EQL into calls on those services and
answers in XML, and network search (#78), which finds networks of linked entities.

The legacy code keeps its state in statics (`InTransaction`, `TransactionMatrix`, the query builders in
`NetworkSearchEngine`), writes to the console, and depends on a separate EQL parser project (`EQL_CSharp`) and a
generated lexer (`Scanner.cs`).

## Decision

### XML layer (#73)

- `AriadneXmlExecutor` takes an Ariadne XML document (the output of EQL translation) and runs each operation against an
  `IStoreConnector` through the typed services. It returns one legacy-shaped result element per operation. It holds no state.
- `AriadneSession` runs scripts, owns the transaction (`StoreTransaction`) and wraps results in a `Results` document.
  Transaction state is per session instead of static.
- EQL itself is not ported here. `IEqlTranslator` is the seam: milestone M3 supplies an implementation, and until then
  callers run XML directly. Statement splitting (`EqlStatements`) ignores semicolons inside quotes.
- Input follows what EQL emits (`EntityTypeUrl`, `LinkTypeUrl`, `AttributeTypeUrl`) and also accepts the older
  hand-written samples (`Namespace` plus `EntityName`). A bare host such as `http://morsedata.com` gets a trailing slash.
- Business outcomes that the legacy code returned as text (`X added`, `X does not exist`, link already exists) are still
  returned as text, so existing clients keep working. Programming errors are exceptions.

### Network search (#78)

- `NetworkSearchQuery` (entities with conditions, fixed links, elastic links) is the interface that EQL plugs into. The
  XML reader for the EQL form lives next to it, so the engine does not depend on XML.
- The engine builds SPARQL 1.1 and runs it on `IStoreConnector`. There is no static state.
- An elastic link of up to N hops becomes one query per hop count, with anonymous intermediate entities, as before.
- Non-directional links are one `UNION` with a `BIND` that records the direction used, not one query per combination.
- The generated lexer (`Scanner.cs`) only classified a value as date-time or date. `DateTime.TryParse` and a check for a
  time part replace it, and the lexer is not ported.

## Assumptions

1. The EQL parser stays a separate project and is ported in M3. Nothing here needs its grammar.
2. A transaction buffers writes, so reads inside it do not see them. The legacy engine had the same effect for data
   (it relied on query parameters, `queryAs`, to pass results between statements). Parameters are now supported in EQL scripts (#30): see `QueryParameters` and the `AriadneSession` remarks.
3. Delete and update by search (`Where` in `DeleteEntity` and `UpdateEntity`) runs the tabular search for the UIDs and
   then calls the DML services for each one (done in #31). A statement with no `Where` is refused, so one forgotten clause
   cannot empty an entity type.
4. Wildcard link descriptions match object properties only (instances of `owl:ObjectProperty`), where the legacy matched
   any predicate, including `rdf:type`.
5. Elastic paths are simple: no entity appears twice in one path. The legacy produced walks.
6. A string attribute condition is still a case-insensitive regular expression, as in the legacy engine. The value is
   escaped as a SPARQL string literal, but its regex meaning is kept.
7. Every link of a result is returned, with full IRIs for `FromUID` and `ToUID`. The legacy returned only wildcard links,
   and bare identifiers that did not match the `SearchEntity` `UID` values.

## Consequences

- Clients can run the existing XML against any store the connectors support, and the services stay usable without XML.
- The decisions above are reversible: each is local to one class and has a test.
- Follow-up issues cover query parameters (`queryAs`), delete and update by search, and the EQL translator.

> **Update (#54):** The XML executor and `IEqlTranslator` described here were removed in #54; see the update at the end of [ADR 0009](0009-eql-direct-compilation.md). Network search itself is unchanged.
