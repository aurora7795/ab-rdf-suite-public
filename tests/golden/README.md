# Golden files for the legacy EQL parser

Behaviour of the legacy EQL parser, captured for issue #11 so the rewrite (Phase 3) can be compared against it. Each case is an EQL statement in `inputs/` and the exact string the parser returned in `outputs/`.

- **Parser output only.** The XML is what `EQL_CSharp.EqlParser.ParseEql` returns. The SPARQL that Ariadne generates from that XML is not captured (needs a store or a stub; see issue #67). No Virtuoso is involved.
- 46 cases: DDL for entity types and link types (create, alter, delete, describe, list), DML for entities and links, queries (filters, `BETWEEN`, `IN`, `NOT`, aliases, `QUERYAS`, chained, network with fixed and elastic links), transactions, a lowercase variant, and cases the parser rejects.
- `outputs/<case>.xml` means the statement parsed. `outputs/<case>.err` means it did not; the file holds the parser's error text followed by the offending token and its position, as the legacy code returns it.
- Cases named `quirk-*` are legacy behaviour that is probably a bug (see issue #68). They are recorded as they are, not corrected.
- The files are byte-exact (no trailing newline, no line-ending conversion; see `.gitattributes`). The XML is a single line, as emitted.

## How the files were produced

The legacy C# parser (the original EQL_CSharp project, GPPG/GPLEX generated from `Parser.y` and `Lexer.lex`) was built with Visual Studio MSBuild and driven by `GoldenRunner`, a small console project in this folder.

```powershell
$ms = "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe"
& $ms tests\golden\GoldenRunner\GoldenRunner.csproj /restore /v:m /nologo

# Regenerate outputs from inputs (only do this deliberately; it overwrites the golden files)
tests\golden\GoldenRunner\bin\Debug\net48\GoldenRunner.exe generate tests\golden

# Compare the parser against the committed outputs (exit code 1 on any difference)
tests\golden\GoldenRunner\bin\Debug\net48\GoldenRunner.exe verify tests\golden
```

Tooling versions: Visual Studio 2026 (MSBuild 18.8), target net48 for the runner.

## Using them against the new parser

Point the new parser at every file in `inputs/` and diff its output with `outputs/`. Where the new parser intentionally differs (fixing a quirk, a new error format), update the golden file in the same change and say why in the commit message. The grammar these cases exercise is `Parser.y` in the legacy tree; the F# grammar `Parser.fsy` is identical (see [ADR 0002](../../docs/adr/0002-canonical-source-tree.md)).

## Adding a case

Add `inputs/<name>.eql`, run `generate`, review the new output file and commit both.

## Where the new parser differs

The new parser (`AbRdfSuite.Ariadne.Eql`, ADR 0005) is tested against these files by `GoldenEqlTests`. It matches the legacy output byte for byte except for three cases, whose golden files were changed on purpose when the parser was ported:

- `quirk-float-literal`: decimal literals now parse, so the file is the XML and not an error.
- `quirk-multiple-queries-after-where`: a comma followed by `SELECT` after a filter starts a new query.
- `query-select-multiple`: every chained query is wrapped in `SearchQuery`.

The `.err` cases only check that the new parser rejects the input with an `EqlSyntaxException`. Its message is `Syntax error, unexpected X, expecting Y` with the token, line and column on the exception, not the legacy text.

## Direct path

Since #32 (ADR 0009) the XML in `outputs/` is still what `EqlParser.Parse` writes from the syntax tree, byte for byte. EQL is run
from the tree and no longer through that XML. `EqlDirectPathTests` runs every valid case by the XML path and by the direct path
and compares the SPARQL each sends and each answer.
