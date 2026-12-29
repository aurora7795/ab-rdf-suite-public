# ADR 0009: Run EQL from a syntax tree, not through XML

- Status: accepted
- Date: 2026-12-22

## Context

ADR 0005 wrote the EQL parser so that it returns the one-line XML of the legacy parser, because the executor read XML and the
46 golden files in `tests/golden` are XML. Issue #32 asks to drop that intermediate form: compile EQL straight to the model
the services work on, and so to SPARQL, and keep the SPARQL valid 1.1 on Fuseki and Oxigraph. It is also a prerequisite for the
AI work (#132 to #137), which needs a typed statement to inspect, build and check before it runs, and not XML to patch.

Where the SPARQL is written matters for how to do this. The XML was never turned into SPARQL by one translator. The executor read
it into model objects (`AriadneEntityType`, `AriadneLink`, `SimpleSearchQuery`, `NetworkSearchQuery`) and the services (DDL, DML,
describe, tabular search, network search) build the SPARQL from those, reading the store as they go: a type is checked to exist,
an attribute is looked up in the schema, a network filter finds the entity type that has the attribute. So "AST to SPARQL" is
not one function. A statement such as `DELETE ENTITY_TYPE` cannot be turned into text without the store's answers.

## Decision

Replace the XML with a typed syntax tree, and make that the way EQL is run. Leave the SPARQL generators alone.

1. **A syntax tree** (`EqlStatement` and its records, in `Eql/EqlAst.cs`). Names and values are kept as the lexer read them, and
   nothing is resolved against a namespace in the tree. `EqlParser.ParseStatement` builds it. This is the public contract for tools
   that need the structure of a statement.
2. **A direct executor** (`EqlExecutor`). It builds the same model objects the XML reader builds, in `EqlModelBuilder`, which
   follows `AriadneXmlReader` rule by rule (trimming, quotes, namespaces), and calls the same services.
3. **One set of operations** (`AriadneOperations`, internal). Both executors call it: it takes model objects, runs them through
   the services, and answers in the legacy result XML. `AriadneXmlExecutor` is now a reader of XML into model objects and a
   call to it. The two differ only in how they build the model, so the SPARQL is the same by construction, and the tests check
   that it is.
4. **The XML stays**, written from the tree by `EqlXmlWriter`. `EqlParser.Parse` still returns the legacy XML, byte for byte
   (all 46 golden files pass unchanged), and `AriadneXmlExecutor` still runs it, as well as the older hand-written documents.
   Tools that read the XML, and anyone who calls `AriadneXmlExecutor` directly, are not affected.
5. **The switch.** `AriadneSession` runs EQL from the tree when its translator is an `IEqlCompiler`, which `EqlTranslator` now
   is. A translator that is only an `IEqlTranslator` is still asked for XML. So existing code that passes `new EqlTranslator()`
   (AppCore's `EqlConsole`, Morse, the tests) moves to the direct path with no change, and a custom translator is untouched.
   `AriadneSession.ExecuteAsync(EqlStatement)` runs one statement from a tree.

The shared pieces that used to be inside the XML code, the filter-to-condition rules (`AriadneXmlReader.BuildFilter`) and the
network search builder (`NetworkSearchBuilder`), are now used by both paths.

## What is not done

- **No text-only SPARQL compiler.** Showing the SPARQL for a statement without a store is possible for a tabular `SELECT`
  (`TabularSearchService.BuildQueryAsync` is public) but not for the rest, for the reason above. A public API that did only part
  of the job would mislead, so none was added. If the AI work needs a "what would this send" mode, the way to get it is a
  recording `IStoreConnector`, as the tests use, and not a second SPARQL writer.
- `UPDATE LINK` is parsed into the tree and answers "not supported yet", as it did. `UPDATE ENTITY` and `DELETE ENTITY ... WHERE` now run by search (#31).
- `SOUNDSLIKE` is in the grammar and the tree and is rejected when a search is built, as before.
- Two corner cases of the XML text are not reproduced from the tree: `NOT NOT IN (...)` writes one `<Not>` and not two. The
  meaning (negated) is the same.

## Checks

- `GoldenEqlTests`: the XML from the tree equals the 46 golden files, byte for byte.
- `EqlDirectPathTests`: the 46 golden statements, and a script of about 90 statements that builds a small network and uses every
  statement and filter, run once by each path on a fresh in-memory store. For every statement the SPARQL that reaches the store
  and the answer must be equal. A second test runs the whole script through two sessions, one with `EqlTranslator` and one with a
  translator that hides `IEqlCompiler`, and compares the output. A deliberate change to the model builder is caught by them.
  Rows of a `SELECT` and the work on a type's attributes have no fixed order, so the comparison sorts them.
- `GoldenSparqlTests` and the live Fuseki and Oxigraph tests (Testcontainers) run through `EqlTranslator`, so they now
  run the direct path. Every generated query and update is parsed as SPARQL 1.1 by dotNetRDF.

## Consequences

- A statement can be checked, built or changed as a typed value, and run without text, for the AI work and for editors.
- The XML layer is no longer on the way for EQL. It can be removed in a later major version if nothing needs it; until then it
  costs one writer (`EqlXmlWriter`) and one reader.
- Fixes to how a statement turns into model objects must be made in both `AriadneXmlReader` and `EqlModelBuilder`. The
  comparison tests fail if they drift.

## Update (#54): the XML layer is removed

Before the first release the XML form was removed, because nothing outside this repository could depend on it and keeping it meant
every fix to model-building had to be made twice. Removed: `EqlXmlWriter`, `EqlParser.Parse`, `IEqlTranslator`,
`EqlTranslator.ToXml`, `AriadneXmlExecutor`, `AriadneXmlReader`, the network-search XML reader (including the older
`MorseEntity` form), and `AriadneSession.ExecuteXmlAsync`. `AriadneSession` now takes an `IEqlCompiler` (`EqlTranslator`) and runs
parsed statements. The answer is still the legacy `Results` XML, which the clients read. The naming and filter rules that
`EqlModelBuilder` shared with the reader moved to `EqlNames`.

The comparison of the two paths is replaced by golden files (see `tests/golden/README.md`): the SPARQL each golden statement
sends, and the answers and SPARQL of a 90-statement script. These were recorded from the direct path while the comparison tests
still showed it equal to the XML path. `AriadneXmlTests` and the XML network-search tests became EQL tests. XML-only inputs have no
EQL form and were dropped: the older `MorseEntity` network form and `OR` filters in network XML.
