# ADR 0012: RDF 1.2 and RDF-star readiness

- Status: accepted
- Date: 2026-12-22

## Context

RDF 1.2 adds triple terms (a triple used as the object of another triple), reifiers (`rdf:reifies`), the annotation syntax `{| ... |}`, base-direction language tags (`"text"@ar--rtl`) and a `VERSION` declaration in the text syntaxes. It supersedes the RDF-star community group draft, which also allowed quoted triples as subjects. ADR 0001 deferred RDF 1.2 until it reaches Recommendation and stores support it. Issue #18 asks for a go/no-go on getting ready.

What the suite depends on today (checked 2026-12-22 with a throwaway spike against the pinned library, dotNetRdf 3.5.2, the newest stable release):

| Input (Turtle) | Result |
| --- | --- |
| `<< :a :b :c >> :p 0.9 .` (RDF-star CG quoted triple) | Parses into a triple node. |
| `:a :b :c {\| :src :x \|} .` (annotation) | Parses; yields the plain triple and a statement about a triple node. |
| `:s :p <<( :a :b :c )>> .` (RDF 1.2 triple term) | Parse error. |
| `"hi"@ar--rtl` (base direction) | Parse error. |
| `VERSION "1.2"` | Parse error. |

So the library reads the old RDF-star syntax but not the RDF 1.2 syntax.

### Live check of the reference stores (2026-12-25, issue #113)

Run against the two development stores with throwaway SPARQL 1.1 Protocol requests in a uniquely named graph, which was dropped afterwards (nothing else was touched). Versions: Oxigraph reports `Oxigraph/0.5.14` in its `Server` header; the Fuseki admin API needs a login, so its version is the image pinned in `docker/docker-compose.yml` (6.4.0), not independently confirmed.

| Operation | Fuseki | Oxigraph |
| --- | --- | --- |
| `INSERT DATA` of a triple term object `<<( :a :b :c )>>` | Accepted | Accepted |
| `INSERT DATA` of a reifier `:a :b :c ~ :r1` | Accepted | Accepted |
| `INSERT DATA` of an annotation `:a :b :c {\| :src :x \|}` | Accepted; adds the triple, a reifier and the annotation | Accepted, same result |
| `INSERT DATA` of a CG quoted triple as subject or object `<< :a :b :c >>` | Accepted and rewritten to a blank-node reifier (`rdf:reifies`) | Accepted and rewritten the same way |
| Base-direction literal `"hi"@ar--rtl` | Stored; N-Triples and Turtle keep the tag; JSON results show only the value | Stored; N-Triples and Turtle keep the tag; JSON results show only the value |
| Graph Store Protocol `POST` of Turtle with a triple term and `@en--ltr` | Accepted | Accepted |
| `SELECT` returns a triple term | Binding of type `triple` with subject, predicate and object | Same |
| `CONSTRUCT` as N-Triples or Turtle | Writes `<<( ... )>>` | Writes `<<( ... )>>` |

Both stock images (no special build feature was needed) therefore accept RDF 1.2 triple terms, reifiers, annotations and base direction, and both turn the old quoted-triple form into `rdf:reifies` statements. That meets the store part of the revisit condition.

What the client library does with the stores' answers, from the same spike with dotNetRdf 3.5.2:

| Answer | Result |
| --- | --- |
| SPARQL JSON results with a `triple` binding | Parses; the node is a triple node. |
| N-Triples `CONSTRUCT` output holding `<<( ... )>>` | Parse error. |
| N-Triples with `@ar--rtl` | Parse error. |

So a `CONSTRUCT` (used by export and by `IGraphQueryConnector.QueryGraphAsync`) over a graph that holds triple terms or base-direction literals fails on the client side today, even though the store holds the data. Data like that only gets into a store from outside the suite, since import refuses it. Nothing in the suite writes it.

Reification versus triple terms. Classic `rdf:Statement` reification (`rdf:subject`, `rdf:predicate`, `rdf:object`) works in every store and every parser today, but costs four extra triples per statement and cannot be told apart from ordinary data. RDF 1.2 triple terms with reifiers say the same thing in one reference and are the standard way forward, but need parser, store and SPARQL 1.2 support at once.

Before this ADR, importing a document with a quoted triple failed with a generic `NotSupportedException` after earlier batches had already been written, leaving a partial import.

## Decision

1. **No-go on storing triple terms for now.** The suite stays on RDF 1.1 data (IRIs, blank nodes, literals) in all clients, EQL, DDL and the transfer layer. EQL and the entity model gain no RDF-star concepts.
2. **Fail clearly and early.** `RdfTransfer.ImportAsync` converts every triple before it sends the first update, and refuses a quoted triple with a `NotSupportedException` that names this ADR. RDF 1.2-only syntax stays a parse error from the library. Both are covered by tests.
3. **Reification is the interim answer.** Anyone who needs statement-level metadata today uses classic reification or a named graph; the suite neither blocks nor helps with it.
4. **Revisit when all three hold:** RDF 1.2 and SPARQL 1.2 are W3C Recommendations; a dotNetRdf release parses and writes them; both reference stores pass a live round trip of a triple term (met on 2026-12-25, see the live check). Then add a term kind for triple terms to `SparqlTerms`, the result parser and the writers.
5. **Parser choice (#114, decided 2026-12-24): wait, then contribute.** We write no RDF 1.2 parser of our own and do no work on this now. When the revisit condition in point 4 is met on the standards side and dotNetRdf still lacks RDF 1.2 syntax (triple terms, base direction, `VERSION`), we help add it to dotNetRdf rather than keep a parser of our own, so the suite keeps one dependency. Writing our own thin parser, or delegating parsing to the stores, were considered and not chosen.
6. **Tracking** is by the live store check (#113) and the revisit in point 4.

## Consequences

- No new dependency and no behaviour change for valid RDF 1.1 documents.
- An import that cannot be stored now fails before anything is written, which also fixes the partial import described above.
- Round-tripping RDF 1.2 data through the suite is not possible yet. Export of store data that holds triple terms or base-direction literals fails in the client parser (see the live check above).
- ADR 0001 stays accepted; this record is the detail for its last bullet.
