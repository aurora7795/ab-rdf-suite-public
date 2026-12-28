# AB RDF Suite

[![CI](https://github.com/aurora7795/ab-rdf-suite-public/actions/workflows/ci.yml/badge.svg)](https://github.com/aurora7795/ab-rdf-suite-public/actions/workflows/ci.yml)
[![macOS](https://github.com/aurora7795/ab-rdf-suite-public/actions/workflows/macos.yml/badge.svg)](https://github.com/aurora7795/ab-rdf-suite-public/actions/workflows/macos.yml)
[![Licence: MIT](https://img.shields.io/badge/licence-MIT-blue.svg)](LICENSE)
![.NET 11](https://img.shields.io/badge/.NET-11-512bd4)
![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-lightgrey)

**An entity and link layer over any RDF triple store.** Model your data as entity types, link types and attributes,
query it with **EQL** (Entity Query Language) instead of hand-written SPARQL, and explore the result as a network. It
works with any store that speaks SPARQL 1.1, so your data stays in an open standard.

AB RDF Suite is a modern, tested, cross-platform rewrite of an older .NET suite by Martin Bradford Gago (AB Computing).

![Morse showing a small company network on the canvas (dark theme)](docs/images/dark-morse-canvas.png)

A 45-second tour with the sample data: connect to Demo, open the canvas, search for engineers by pattern, then ask in EQL
which of them is under 30.

![Screencast of Morse: the canvas, a pattern search and an EQL query on the demo data](docs/images/morse-demo.gif)

[Watch it as an MP4](docs/images/morse-demo.mp4). Every frame is rendered by Morse itself from `samples/demo.nq`, so no
desktop or private data is in it; `scripts/make-screencast.sh` rebuilds it.

RobinSPARQL, a 25-second clip: run a SPARQL query against a local copy of the same data, then narrow it down.

![Screencast of RobinSPARQL: a SPARQL query and its results on the demo data](docs/images/robinsparql-demo.gif)

[Watch it as an MP4](docs/images/robinsparql-demo.mp4).

## What you get

- **Ariadne**, a .NET library that maps entity and link DDL and DML, search and network search onto RDF and SPARQL.
- **A read-only MCP server** ([src/AbRdfSuite.Mcp](src/AbRdfSuite.Mcp/README.md)) that gives an AI client the schema and bounded EQL and SPARQL queries over stdio.
- **EQL**, a small language for types, data and queries, compiled to SPARQL. Every statement is covered by a golden test.
- **Morse**, a desktop app to draw, search and edit your data as a network: canvas, pattern search, reports, an EQL
  console and a type editor.
- **RobinSPARQL**, a desktop SPARQL workbench for when you do want to write SPARQL: highlighting, history, several
  result views and export.

Both apps run on Windows, macOS and Linux (built with Avalonia), in a light or a dark theme.

| Morse: pattern search | RobinSPARQL: SPARQL workbench |
|---|---|
| ![Morse search tab, dark](docs/images/dark-morse-search.png) | ![RobinSPARQL, dark](docs/images/dark-robinsparql.png) |
| ![Morse search tab, light](docs/images/light-morse-search.png) | ![RobinSPARQL, light](docs/images/light-robinsparql.png) |

| Morse: reports | Morse: EQL console | Morse: type editor |
|---|---|---|
| ![Morse reports tab, dark](docs/images/dark-morse-reports.png) | ![Morse EQL tab, dark](docs/images/dark-morse-eql.png) | ![Morse types tab, dark](docs/images/dark-morse-types.png) |
| ![Morse reports tab, light](docs/images/light-morse-reports.png) | ![Morse EQL tab, light](docs/images/light-morse-eql.png) | ![Morse types tab, light](docs/images/light-morse-types.png) |

## Try it in five minutes

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download). No triple store is needed: Morse ships with a demo
dataset it can open as a file.

```bash
git clone https://github.com/aurora7795/ab-rdf-suite-public.git
cd ab-rdf-suite-public
dotnet run --project src/AbRdfSuite.Morse
```

That command is the same on Windows (PowerShell), macOS and Linux. Press **Demo**, then **Save** and **Connect**, and
follow the [demo walkthrough](docs/demo-walkthrough.md). The first run restores packages and takes a minute.

RobinSPARQL: `dotnet run --project src/AbRdfSuite.RobinSparql`. To build and test everything:

```bash
dotnet build AbRdfSuite.slnx
dotnet test AbRdfSuite.slnx
```

Tests need no server. Notes on each platform and on publishing a zip are in [docs/running.md](docs/running.md).

## Status

Early, usable and moving. The core library, EQL and both desktop clients work and are tested on Windows, Linux and
macOS in CI. The first preview release (`v0.1.0-preview.1`) is on the [Releases page](https://github.com/aurora7795/ab-rdf-suite-public/releases) once it is published: installers and archives for Windows, macOS and Linux, and the `AbRdfSuite.Ariadne` NuGet package. The apps are not code-signed yet, so Windows and macOS warn on the first launch; [docs/releasing.md](docs/releasing.md) says how to open them. You can also run from source. Work in progress and planned:

- Code signing for the apps ([#172](https://github.com/aurora7795/ab-rdf-suite-public/issues/172)).
- More MCP work and an assistant that drafts EQL with confirm-before-run (#44 to #47, #19; the read-only server is in).
- RDF 1.2 support ([#114](https://github.com/aurora7795/ab-rdf-suite-public/issues/114)).

See the [open issues](https://github.com/aurora7795/ab-rdf-suite-public/issues) and the [changelog](CHANGELOG.md).

## Documentation

The full index is in [docs/README.md](docs/README.md). The most useful starting points:

| | |
|---|---|
| [Getting started](docs/getting-started.md) | Install, run, and connect to your own store |
| [Demo walkthrough](docs/demo-walkthrough.md) | Six steps through Morse with the sample data |
| [EQL grammar](docs/eql-grammar.md) | The query language |
| [Connecting to a store](docs/connecting-stores.md) | Fuseki, Oxigraph, GraphDB, Virtuoso, or a local file |
| [Design decisions](docs/adr/README.md) | Why it is built the way it is |

## Support

| | |
|---|---|
| Platforms | Windows, Linux, macOS |
| Runtime | .NET 11 |
| Reference stores | Apache Jena Fuseki (primary), Oxigraph (second conformance target) |
| Other stores | Any SPARQL 1.1 endpoint, best effort |

## Design goals

- **Cross-platform.** Builds, tests and runs on Windows, Linux and macOS.
- **Open standards.** SPARQL 1.1 Query, Update and Protocol only; no vendor extensions in the core.
- **Open source only.** Runtime, build and test dependencies are open source; see the
  [dependency policy](CONTRIBUTING.md#dependency-policy).
- **Quality.** Real tests, CI on three operating systems, documented decisions.

## Contributing, security and licence

Contributions are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md), and look for issues labelled
[good first issue](https://github.com/aurora7795/ab-rdf-suite-public/labels/good%20first%20issue). Report
vulnerabilities as described in [SECURITY.md](SECURITY.md).

Released under the [MIT licence](LICENSE). Third-party packages are listed in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
