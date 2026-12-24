---
type: Added
issue: 47
---
Evaluation harness (`eval/AbRdfSuite.Eval`, `abrdf-eval`): 58 questions about the demo dataset, each with reference EQL, reference SPARQL and a checked answer; any model with a command line is scored on EQL (with the prompt the client's assistant sends) and on raw SPARQL by whether its query returns the reference rows (extra columns are fine), and the run is written out with model, date and a hash of the prompts. The first published run (a local 9.5 GB model: 93% correct with EQL, none with raw SPARQL) is in `docs/eval.md` and `docs/eval-results` (#47).
