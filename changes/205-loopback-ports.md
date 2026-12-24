---
type: Changed
issue: 205
---
The Docker test stores (Fuseki, Oxigraph) now listen on `127.0.0.1` by default; set `BIND_ADDRESS=0.0.0.0` to expose them on a trusted network (#205).
