---
type: Added
issue: 47
---
Evaluation harness (`eval/AbRdfSuite.Eval`, `abrdf-eval`): 58 questions about the demo dataset, each with reference EQL, reference SPARQL and a checked answer; any model with a command line is scored on EQL (with the MCP prompt pack) and on raw SPARQL by whether its query returns the reference rows, and the run is written out with model, date and a hash of the prompts. The first published run (a local 9.5 GB model: 84.5% correct with EQL, 0% with raw SPARQL) is in `docs/eval.md` and `docs/eval-results` (#47).
