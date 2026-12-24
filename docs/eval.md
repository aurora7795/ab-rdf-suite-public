# Evaluating models on EQL and SPARQL

Claims about safety or accuracy need numbers (#47). `abrdf-eval` (`eval/AbRdfSuite.Eval`) asks a model to answer questions about the demo dataset (`samples/demo.nq`) in two ways and scores what comes back:

- **EQL track.** The model gets the MCP server's own `write_eql` prompt: the rules, the live schema, the grammar and 26 worked examples (see [the MCP server](../src/AbRdfSuite.Mcp/README.md)).
- **SPARQL track.** The model gets the same schema, a description of how the data is stored (types, attributes and links as triples, all in one named graph) and is asked for a raw SPARQL 1.1 `SELECT` or `ASK`.

Every query is run through the MCP tools (`run_eql`, `run_sparql`), exactly as a connected client's would be, so the guardrails apply: a write, a syntax error or an unknown type name is *invalid*, not a crash.

## The questions

`eval/questions.json` holds 58 questions in three categories: 42 `filter` (equality, ranges, `BETWEEN`, `IN`, `NOT`, several conditions), 6 `projection` (list everything of a type) and 10 `network` (which person works for which company, with and without conditions, up to two links). Each has a reference EQL query, a reference SPARQL query written independently, and the expected rows.

A test runs both reference queries of every question and requires the same rows, so a wrong reference cannot hide. Questions that need counting, sorting or grouping are left out because EQL has no way to ask them; that is a gap in EQL, not in the harness (see Limits).

## Scoring

A query is **correct** when the set of rows it returns equals the reference set. Column names and order, row order and duplicates do not count; `UID` columns are ignored, and an entity IRI counts as that entity's name. A network row is the sorted names of the entities in one result. Other outcomes: **wrong** (it ran and answered something else), **invalid** (refused by the guardrails or the store: syntax, unknown name, not read-only) and **no answer**.

## Running it

```bash
dotnet run --project eval/AbRdfSuite.Eval -- --help
dotnet run --project eval/AbRdfSuite.Eval -- --writer reference                       # checks the harness; every question must be correct
dotnet run --project eval/AbRdfSuite.Eval -- --writer command --command "ollama run gemma4:e4b --hidethinking" --model gemma4:e4b --out docs/eval-results
```

`--command` is run through the shell. The prompt arrives on standard input and the reply is read from standard output, so anything with a command line works: `ollama run <model>`, `claude -p`, or a script that calls an API. The first fenced code block of the reply is taken as the query, or the whole reply when there is none. `--track eql|sparql|both`, `--limit n` and `--data <file>` narrow a run.

`--out` writes `<date>-<model>.md` (the table), `.json` (every question's query, outcome and reason, plus the model label, command, date, data file and a SHA-256 of the prompts of each track) and `.prompts.txt` (the prompt of each track in full, then each question). Publish the prompts with the results.

## Results

Results are published in [eval-results](eval-results/), with the model, the date and the prompt hash. They are single runs at the model's default settings, not averages.

### gemma4:e4b, 24 December 2026

A small local model (gemma4:e4b, run with `ollama run`, 9.5 GB), one attempt per question, no retries. Files: [table](eval-results/20261224-gemma4e4b.md), [every query and outcome](eval-results/20261224-gemma4e4b.json), [prompts](eval-results/20261224-gemma4e4b.prompts.txt).

| Track | Correct | filter | network | projection |
| --- | ---: | ---: | ---: | ---: |
| EQL with the MCP prompt | 49 of 58 (84.5%) | 35/42 | 8/10 | 6/6 |
| Raw SPARQL | 0 of 58 | 0/42 | 0/10 | 0/6 |

What went wrong:

- **EQL.** Seven queries ran and returned different rows, mostly a guessed value (`'Analysts'` for the role Analyst, a status or sector that is not in the data). Two network searches had a syntax error (aliases after `FROM`).
- **SPARQL.** 27 queries were refused (17 with syntax errors such as an IRI without angle brackets, 10 by the store, for example an undeclared `rdf:` prefix). The other 31 ran and returned nothing: the data is in a named graph, the prompt says so and shows `GRAPH ?g { ... }`, and the model wrote `GRAPH` in only 4 of 58 queries, none of which parsed.

This is one small model on one dataset, so it says little about larger models, and the SPARQL prompt is ours (a prompt that spells out the pattern could do better). What it does show is that the harness separates the cases, and that EQL's schema-aware prompt and its small grammar did far better for this model than free-form SPARQL. Results from other models are welcome: see Running it.

## Limits

- One small dataset (15 entities) and 58 questions. A 10-point difference between two models is within the noise of one run; a large gap is not.
- Each question is asked once per model at its default settings, so a rerun can differ.
- The SPARQL prompt is ours. A different prompt could score better; the point of publishing prompts is that anyone can try.
- The questions are those EQL can express, so they favour EQL. Counting, sorting, grouping and negation over links are not in the set because EQL cannot ask them; SPARQL can, so this comparison does not show where raw SPARQL is stronger.
- The reference writer scores 100% by construction. It checks the harness and the questions, not a model.
- An honest negative result (a model that does worse with EQL than with raw SPARQL) is a result, and is published as it comes.
