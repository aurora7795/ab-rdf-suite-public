# ADR 0001: Reference triple store and conformance targets

- Status: accepted
- Date: 2026-12-21

## Context

The suite's goals are cross-platform operation, portfolio-quality engineering, and high compatibility through open standards. The legacy engine (Ariadne) grew around OpenLink Virtuoso (ADO.NET provider, store-specific SQL and SPARQL extensions) and OWLIM. Those tie it to Windows and to single vendors. A generic SPARQL-over-HTTP connector already exists in the legacy code.

Tests today need a private Virtuoso server with hardcoded connection details, so they cannot run in CI or on a contributor's machine.

## Decision

1. **Standards contract.** Ariadne talks to stores only through W3C SPARQL 1.1 Query, SPARQL 1.1 Update and the SPARQL 1.1 Protocol (plus, optionally, the Graph Store HTTP Protocol). Anything outside that needs its own ADR and must be optional.
2. **Primary development and test store: Apache Jena Fuseki**, run in Docker via Testcontainers. It is open source, widely used, and close to the specifications.
3. **Second conformance target: Oxigraph**, run the same way. Passing the same suite on two independent implementations is the evidence of standards compliance.
4. **Other stores** (OpenLink Virtuoso, GraphDB, Stardog, Amazon Neptune) are supported on a best-effort basis through the same HTTP interface. Virtuoso-specific features (`bif:` functions, SQL access) are not used.
5. **Dropped connectors:** Virtuoso ADO.NET and OWLIM. A CSV connector is optional and low priority.

## Consequences

- Tests run anywhere Docker runs; no private infrastructure.
- Some legacy behaviour that relied on Virtuoso extensions may need re-expressing in plain SPARQL 1.1 or be dropped; this is audited in the Virtuoso dependency audit issue.
- RDF 1.2 and SPARQL 1.2 are not yet required; revisit once they reach Recommendation and stores support them (see [ADR 0012](0012-rdf-1-2-readiness.md)).
