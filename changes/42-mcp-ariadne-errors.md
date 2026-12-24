---
type: Fixed
issue: 42
---
MCP server: a wrong entity type or attribute name in `run_eql` ended the whole session with an unhandled exception; it is now an error result that lists the known types, and one bad request can no longer end the stdio loop (found by the evaluation harness, #47).
