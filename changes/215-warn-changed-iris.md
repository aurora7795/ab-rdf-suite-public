---
type: Changed
issue: 215
---
Importing an RDF file warns when the parser stores an IRI in another form than the file wrote it (a bare host gains a slash, non-ASCII letters are escaped); the behaviour is documented in `docs/api-outline.md` (#215).
