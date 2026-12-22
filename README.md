# AB RDF Suite

[![CI](https://github.com/aurora7795/ab-rdf-suite-public/actions/workflows/ci.yml/badge.svg)](https://github.com/aurora7795/ab-rdf-suite-public/actions/workflows/ci.yml)

A friendly entity/link layer over RDF triple stores. Model your data with entity types, link types and attributes, query it with **EQL** (Entity Query Language) instead of raw SPARQL, and explore it as a network.

AB RDF Suite is a modern, tested, cross-platform rewrite of an older .NET suite by Martin Bradford Gago (AB Computing).

## Goals

- **Cross-platform and OS-independent.** Builds, tests and runs on Windows, Linux and macOS.
- **Open standards.** Talks to any triple store through SPARQL 1.1 Query, Update and Protocol. No vendor-specific extensions in the core.
- **Open source only.** Runtime, build and test dependencies must be open-source licensed. See [CONTRIBUTING.md](CONTRIBUTING.md#dependency-policy).
- **Quality.** Real tests, CI on all three operating systems, documented design decisions.

## Components

| Component | Role |
|---|---|
| **Ariadne** (`src/AbRdfSuite.Ariadne`) | Library mapping entity/link DDL and DML, search and network search onto RDF/SPARQL, on dotNetRDF 3.x |
| **EQL** | Language for DDL, DML and queries, compiled to SPARQL; golden test suite in `tests/golden` |
| **AppCore** (`src/AbRdfSuite.AppCore`) | Application layer shared by the clients |
| **Morse** (`src/AbRdfSuite.Morse`) | Avalonia network front end |
| **RobinSPARQL** (`src/AbRdfSuite.RobinSparql`) | Avalonia SPARQL workbench |

## Quick start

You need the .NET 11 SDK.

```bash
dotnet build AbRdfSuite.slnx
dotnet test AbRdfSuite.slnx
dotnet run --project src/AbRdfSuite.Morse
```

More in [docs/running.md](docs/running.md), [docs/testing.md](docs/testing.md) and [docs/demo.md](docs/demo.md).

## Support

| | |
|---|---|
| Platforms | Windows, Linux, macOS |
| Runtime | .NET 11 |
| Reference stores | Apache Jena Fuseki (primary), Oxigraph (second conformance target) |
| Other stores | Any SPARQL 1.1 endpoint, best effort; see [docs/connecting-stores.md](docs/connecting-stores.md) |

Design decisions are recorded as [ADRs](docs/adr/README.md). The planned look of the clients is described in [docs/ui-design.md](docs/ui-design.md); the rules for writing views are in [docs/ui-style.md](docs/ui-style.md).

## Licence

No licence has been chosen yet, so all rights are reserved: you can read the code, but you may not copy, modify or redistribute it until a licence is added. Third-party packages are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md). Never commit secrets; CI scans for them.
