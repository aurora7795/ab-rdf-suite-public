# ADR 0005: EQL parser technology

- Status: accepted
- Date: 2026-12-22
- Update: the XML-only output described below was replaced by a syntax tree that the XML is written from ([ADR 0009](0009-eql-direct-compilation.md), #32).

## Context

Issue #29 asked for a choice between FParsec and FsLexYacc for the new EQL parser, "the maintained option that gives good
error messages". The Ariadne library is C# on .NET 11, and the grammar is small: about 450 lines of yacc, 46 golden cases
(`tests/golden`), no ambiguity beyond a handful of comma and `AND` conflicts that the legacy yacc resolved by shifting.

Both candidates would add an F# project, a second language and a runtime dependency to a C# library. FsLexYacc needs a
build-time code generator, which is the same arrangement that left the legacy parser buildable only in Visual Studio.

## Decision

Write the lexer and parser by hand in C# (`AbRdfSuite.Ariadne.Eql`), as recursive descent with one token of look-ahead
(two for a few places). There are no new dependencies and no generated code.

- `EqlLexer` follows the legacy lexer: keywords are all upper or all lower case, the longest match wins, and a keyword
  beats an identifier of the same length.
- `EqlParser.Parse` returns the same one-line XML as the legacy parser, so the golden files are the specification.
  `EqlTranslator` plugs it into `AriadneSession` as an `IEqlTranslator`.
- Errors are `EqlSyntaxException` with the token, line and column, and a message in the form
  `Syntax error, unexpected X, expecting Y`.
- XML is still built as text, as in the legacy parser, but values are escaped.

The parser produced XML and not a syntax tree, because the executor read XML and the golden files are XML. A typed AST (#32)
was left for later, and [ADR 0009](0009-eql-direct-compilation.md) did it: the parser methods now build the tree, the XML is
written from it (`EqlXmlWriter`) and the golden files still pass byte for byte.

## Differences from the legacy parser

Each is recorded in the golden files, and in `docs/eql-grammar.md`.

1. Decimal literals parse (`1.65`). The legacy lexer rejected them (#68).
2. A comma after a filter that is followed by `SELECT` starts a new query. The legacy parser read it as another filter.
3. Chained queries are each wrapped in `SearchQuery`. The legacy parser left the first one bare.
4. Several network links share one `Links` element. The legacy parser dropped the wrapper from all but the last.
5. `END TRANSACTION;` with a semicolon parses, and upper case `NON_DIRECTIONAL_LINK` works (the legacy token had a
   space in it).
6. Values are XML-escaped. An error is an exception with a position, not the offending token appended to a message.
7. A query that has no `WHERE` clause yields no `Where` element, and `WHERE *` still yields the legacy `1`.

Left as they were, because changing them changes meaning: identifiers cannot contain underscores, `DESCRIBE ATTRIBUTE`
writes the namespace `http://morsedata.com`, and a keyword cannot be used as a name.

## Consequences

- The parser builds and tests on every OS with `dotnet test`.
- Anyone can read and change the grammar in one file, and the error positions are tested.
- If a typed AST or an editor grammar is wanted later, they start from this parser and the golden files.

> **Update (#54):** The XML writer (`EqlXmlWriter`) and `EqlParser.Parse` mentioned here were removed in #54; see the update at the end of [ADR 0009](0009-eql-direct-compilation.md).
