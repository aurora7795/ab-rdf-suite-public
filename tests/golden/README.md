# Golden files for EQL

Two kinds of golden file pin what EQL does. Both are checked by tests in `tests/AbRdfSuite.Ariadne.Tests/Eql`.

## `inputs/` and `outputs/`: what the parser accepts

Behaviour of the legacy EQL parser, captured for issue #11 so the rewrite could be compared with it. Each case is an EQL statement in `inputs/`.

- 46 cases: DDL for entity types and link types (create, alter, delete, describe, list), DML for entities and links, queries (filters, `BETWEEN`, `IN`, `NOT`, aliases, `QUERYAS`, chained, network with fixed and elastic links), transactions, a lowercase variant, and cases the parser rejects.
- A file `outputs/<case>.err` means the legacy parser rejected the statement; the file holds its error text. `GoldenEqlTests` requires `EqlParser` to raise `EqlSyntaxException` for these. Every other input must parse.
- Cases named `quirk-*` are legacy behaviour that is probably a bug (see issue #68). They are recorded as they are, not corrected.
- Until #54 the accepted cases also had the legacy parser's XML in `outputs/<case>.xml`, and the new parser had to write the same bytes. The XML layer was removed in #54; the files and the `GoldenRunner` tool that made them from the legacy parser are in the history (before that change) and in the `archive/legacy-trees` branch of the private archive.

The new parser differs from the legacy one in three cases, changed on purpose when it was ported (ADR 0005):

- `quirk-float-literal`: decimal literals now parse.
- `quirk-multiple-queries-after-where`: a comma followed by `SELECT` after a filter starts a new query.
- `query-select-multiple`: every chained query is wrapped in one search.

The `.err` cases only check that the new parser rejects the input; its message is `Syntax error, unexpected X, expecting Y` with the token, line and column on the exception, not the legacy text.

## `sparql/`: what each statement sends to the store

`sparql/<case>.sparql` holds the queries and updates that one accepted statement sends to an in-memory store, in order. `GoldenSparqlTests` runs the cases as one script (so later statements find what earlier ones created) and compares. A statement the store cannot satisfy in that order is recorded with a first line saying so.

## `script/`: a script that uses every kind of statement

`script/rich-script.txt` records, for each statement of the script in `EqlScriptTests`, the answer and the SPARQL it sent (sorted, since the order in which a store returns a type's attributes is not fixed).

## Changing a golden file on purpose

Run the tests with `UPDATE_GOLDEN=1`, read the diff, and say in the commit message why the behaviour changed:

```bash
UPDATE_GOLDEN=1 dotnet test tests/AbRdfSuite.Ariadne.Tests --filter "GoldenSparqlTests|EqlScriptTests"
```

To add a case, add `inputs/<name>.eql` (and an `outputs/<name>.err` only if it must be rejected), then update as above and commit the new files.
