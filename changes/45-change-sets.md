---
type: Added
issue: 45
---
Staged change sets with approval: Ariadne stages EQL edits as a reviewable change set (EQL plus the generated SPARQL Update) without touching the store, and applies it as one request only when a person approves; the MCP server offers `propose_change` and `list_changes` with `--changes <folder>`, and `abrdf-mcp changes list|show|approve|reject` decides (#45).
