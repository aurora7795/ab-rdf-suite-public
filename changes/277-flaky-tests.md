---
type: Fixed
issue: 279
---
Entity type deletes no longer depend on the order a store returns attribute types in: the DDL lookups sort their results, and the MCP HTTP server announces "listening" only once its socket accepts connections (#277, #279).
