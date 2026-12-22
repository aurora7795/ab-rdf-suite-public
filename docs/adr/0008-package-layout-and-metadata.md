# ADR 0008: Package layout, target frameworks and metadata

- Status: accepted
- Date: 2026-12-22

## Context

Every project under `src/` shared the same settings, but nothing said which are published packages. Publishing Ariadne needs a clear package boundary before the release pipeline is built (issues #140 and #141). [ADR 0003](0003-solution-layout-and-toolchain.md) notes that a library targeting only `net11.0` cannot be used from `net10.0` apps and suggests multi-targeting libraries if NuGet consumers matter. [ADR 0007](0007-repository-structure.md) decided that the package is published from this repository.

## Decision

**Packable projects.** Packages are opt-in: `Directory.Build.props` sets `IsPackable` to `false` and a project turns it on.

| Project | Packable | Why |
| --- | --- | --- |
| `AbRdfSuite.Ariadne` | yes, package ID `AbRdfSuite.Ariadne` | The library. It includes the EQL parser and translator, which are part of the same assembly today. |
| `AbRdfSuite.AppCore` | no | View-models and services for the clients. Its API is shaped by the UIs and is not a deliberate public surface. Revisit if a third-party client appears. |
| `AbRdfSuite.Morse`, `AbRdfSuite.RobinSparql` | no | Applications, released as self-contained builds (#43). |
| `tests/*` | no | Tests. |

A separate EQL package is not created while EQL lives in the Ariadne assembly. If the EQL compiler is split out later (#32), give it its own package then.

**Target frameworks.** Apps and tests target `net11.0`. The packed library, Ariadne, multi-targets `net10.0;net11.0`, so it can be used from .NET 10 LTS apps. `Directory.Build.props` sets `TargetFramework` to `net11.0` for every project, and the library clears it and sets `TargetFrameworks`. Apps are not multi-targeted.

**Package metadata** lives in `Directory.Build.props` for what is shared (authors, licence expression `MIT` (the repository `LICENSE`, chosen in #56), repository and project URL, copyright, Source Link, deterministic and continuous-integration builds, symbol packages in `snupkg` format) and in the project file for what is specific (package ID, tags, readme, description). The package readme is `src/AbRdfSuite.Ariadne/README.md`. Package validation is enabled so that the `net10.0` and `net11.0` assets stay consistent; a baseline for API compatibility checks is added after the first published version.

**No package icon yet.** There is no logo; add one with the public launch (#143).

**Public API surface.** The assembly keeps its internals internal, with `InternalsVisibleTo` for the test project only. Dependencies are all on the licence allowlist, enforced in CI (#52).

## Consequences

- `dotnet pack` of the solution produces exactly one package, `AbRdfSuite.Ariadne`.
- A library change must build for both frameworks; CI builds both.
- The first published version sets the API compatibility baseline.
