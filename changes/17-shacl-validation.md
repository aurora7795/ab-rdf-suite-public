---
type: Added
issue: 17
---
Ariadne: SHACL shapes are generated from the entity types and their attribute datatypes (`ShaclService`), data can be checked against them with readable messages, and `RdfTransfer.ValidateAgainstSchema` makes an import refuse non-conforming data (opt-in, off by default) (#17).
