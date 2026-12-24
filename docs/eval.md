# Evaluating models on EQL and SPARQL

Claims about safety or accuracy need numbers (#47). `abrdf-eval` (`eval/AbRdfSuite.Eval`) asks a model to answer questions about the demo dataset (`samples/demo.nq`) in two ways and scores what comes back:

- **EQL track.** The model gets the prompt the Morse assistant sends ([Ask in English](assistant.md)): the rules, the live schema, the grammar and 26 worked examples. `--eql-prompt mcp` uses the MCP server's `write_eql` prompt instead (see [the MCP server](../src/AbRdfSuite.Mcp/README.md)); it has the same parts and also tells the model to use the server's tools.
- **SPARQL track.** The model gets the same schema, a description of how the data is stored (types, attributes and links as triples, all in one named graph) and is asked for a raw SPARQL 1.1 `SELECT` or `ASK`.

Every query is run through the MCP tools (`run_eql`, `run_sparql`), exactly as a connected client's would be, so the guardrails apply: a write, a syntax error or an unknown type name is *invalid*, not a crash.

## The questions

`eval/questions.json` holds 58 questions in three categories: 42 `filter` (equality, ranges, `BETWEEN`, `IN`, `NOT`, several conditions), 6 `projection` (list everything of a type) and 10 `network` (which person works for which company, with and without conditions, up to two links). Each has a reference EQL query, a reference SPARQL query written independently, and the expected rows.

A test runs both reference queries of every question and requires the same rows, so a wrong reference cannot hide. Questions that need counting, sorting or grouping are left out because EQL has no way to ask them; that is a gap in EQL, not in the harness (see Limits).

## Scoring

A query is **correct** when it returns the reference rows and no others. Each expected row must be found in a different returned row; a returned row may hold more values than were asked for (`SELECT *` still answers a question about names) but not fewer. Column names and order, row order and duplicates do not count; `UID` columns are ignored, and an entity IRI counts as that entity's name. A network row is the sorted names of the entities in one result. Other outcomes: **wrong** (it ran and answered something else), **invalid** (refused by the guardrails or the store: syntax, unknown name, not read-only) and **no answer**.

## Running it

```bash
dotnet run --project eval/AbRdfSuite.Eval -- --help
dotnet run --project eval/AbRdfSuite.Eval -- --writer reference                       # checks the harness; every question must be correct
dotnet run --project eval/AbRdfSuite.Eval -- --writer command --command "ollama run gemma4:e4b --hidethinking" --model gemma4:e4b --out docs/eval-results
```

`--command` is run through the shell. The prompt arrives on standard input and the reply is read from standard output, so anything with a command line works: `ollama run <model>`, `claude -p`, or a script that calls an API. The first fenced code block of the reply is taken as the query, or the whole reply when there is none. `--track eql|sparql|both`, `--limit n` and `--data <file>` narrow a run. `--rescore <report.json> --out <folder>` scores the queries of an earlier report again with the current rules, without asking a model.

`--out` writes `<date>-<model>.md` (the table), `.json` (every question's query, outcome and reason, plus the model label, command, date, data file and a SHA-256 of the prompts of each track) and `.prompts.txt` (the prompt of each track in full, then each question). Publish the prompts with the results.

## Results

Results are published in [eval-results](eval-results/), with the model, the date and the prompt hash. They are single runs at the model's default settings, not averages.

### gemma4:e4b, 24 December 2026

A small local model (gemma4:e4b, run with `ollama run`, 9.5 GB), one attempt per question, no retries. Two runs: the EQL track with the prompt the Morse assistant sends (the current default), and EQL and SPARQL with the MCP server's own `write_eql` prompt. Files: [assistant prompt](eval-results/20261224-gemma4e4b-assistant-prompt.md) and [MCP prompt and SPARQL](eval-results/20261224-gemma4e4b.md), each with `.json` (every query and outcome) and `.prompts.txt` (the prompts).

| Track and prompt | Correct | filter | network | projection |
| --- | ---: | ---: | ---: | ---: |
| EQL, assistant prompt | 54 of 58 (93.1%) | 42/42 | 6/10 | 6/6 |
| EQL, MCP `write_eql` prompt | 55 of 58 (94.8%) | 41/42 | 8/10 | 6/6 |
| Raw SPARQL | 0 of 58 | 0/42 | 0/10 | 0/6 |

What went wrong:

- **EQL.** Every failure with the assistant prompt was a syntax error in a network search over several links (the model put aliases after `FROM` or wrote conditions that EQL does not have). With the MCP prompt there was also one query that ran with a guessed value. The two prompts are within what one run can tell apart.
- **SPARQL.** 27 queries were refused (17 with syntax errors such as an IRI without angle brackets, 10 by the store, for example an undeclared `rdf:` prefix). The other 31 ran and returned nothing: the data is in a named graph, the prompt says so and shows `GRAPH ?g { ... }`, and the model wrote `GRAPH` in only 4 of 58 queries, none of which parsed.

This is one small model on one dataset, so it says little about larger models, and the SPARQL prompt is ours (a prompt that spells out the pattern could do better). What it does show is that the harness separates the cases, and that EQL's schema-aware prompt and its small grammar did far better for this model than free-form SPARQL. The simple questions are close to solved; links are where it still fails, and that is where the prompt's examples can be improved. Results from other models are welcome: see Running it and [#197](https://github.com/aurora7795/ab-rdf-suite-public/issues/197).

A note on scoring: the first scoring rule required returned rows to match exactly, which marked a query that selects every attribute (`SELECT * FROM Company WHERE ...`) wrong for a question about names. That was too strict, because the questions do not ask for exactly one column. Extra values in a row are now accepted (see Scoring), and the stored queries of both runs were scored again with `--rescore`, no model was asked again. Under the first rule the same queries scored 84.5% (MCP prompt) and 87.9% (assistant prompt); SPARQL stayed at 0.

### qwen3:8b, 24 December 2026

A larger local model (qwen3:8b, `ollama run qwen3:8b --hidethinking`, 5.2 GB, a different model family from the first run), one attempt per question, no retries. EQL used the assistant prompt; SPARQL used the harness's prompt. Files: [report](eval-results/20261224-qwen3-8b.md), with `.json` and `.prompts.txt`. A run takes about 50 seconds a question on a 16 GB Apple silicon Mac, so about 100 minutes for both tracks.

| Track | Correct | filter | network | projection |
| --- | ---: | ---: | ---: | ---: |
| EQL, assistant prompt | 52 of 58 (89.7%) | 41/42 | 6/10 | 5/6 |
| Raw SPARQL | 28 of 58 (48.3%) | 21/42 | 3/10 | 4/6 |

- **EQL.** Four of the six misses were syntax errors in multi-link network searches, the same place gemma4:e4b failed. Two ran but were wrong: the model asked for the "Robot arm project" budget by that full name when the data has "Robot arm" (a guessed value), and it left the company name out of `SELECT sector, founded FROM Company` when the question asked for every company with its sector and founding year.
- **SPARQL.** The model wrote `GRAPH` in 42 of 58 queries (gemma4:e4b: 4 of 58), and that is most of the gap: 28 correct against 0. Eight queries were refused by the store for an undeclared prefix, and 22 ran and returned too few rows, mostly 0, which is a wrong graph pattern or a wrong value.
- **Reading the two runs together.** Both models do best with EQL, but the gap shrinks from 94 points to 41 as the model gets better at SPARQL. The differences between EQL scores (93.1% and 89.7%) are within one run's noise; the SPARQL difference is not.

Only this one extra model was run. The Mac had about 13 GB of free disk after the first download and about 4 GB when it finished, too little for a second model of 8 GB or more, so a third result waits for more space ([#197](https://github.com/aurora7795/ab-rdf-suite-public/issues/197) stays open for that).


## Limits

- One small dataset (15 entities) and 58 questions. A 10-point difference between two models is within the noise of one run; a large gap is not.
- Each question is asked once per model at its default settings, so a rerun can differ.
- The SPARQL prompt is ours. A different prompt could score better; the point of publishing prompts is that anyone can try.
- The questions are those EQL can express, so they favour EQL. Counting, sorting, grouping and negation over links are not in the set because EQL cannot ask them; SPARQL can, so this comparison does not show where raw SPARQL is stronger.
- The reference writer scores 100% by construction. It checks the harness and the questions, not a model.
- An honest negative result (a model that does worse with EQL than with raw SPARQL) is a result, and is published as it comes.
