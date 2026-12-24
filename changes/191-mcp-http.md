---
type: Added
issue: 191
---
MCP server: `--http <port>` serves the Streamable HTTP transport. It binds to loopback by default, needs a bearer token for any other address, and offers `propose_change` over HTTP only with `--http-allow-changes` (#191).
