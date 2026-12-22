# ADR 0003: Solution layout and toolchain

- Status: accepted
- Date: 2026-12-22 (amended same day: net10.0 to net11.0)

## Context

The new code needs a cross-platform, maintainable foundation separate from the archived legacy trees (see [ADR 0002](0002-canonical-source-tree.md)).

## Decision

- **Target framework: `net11.0`.** .NET 11 reached general availability in November 2026 and is supported until 14 November 2028, the same end date as .NET 10 (LTS). STS now means 24 months of support, so there is no support-window penalty for choosing the newer release. The initial skeleton targeted `net10.0`; this was changed the same day at the owner's request. Trade-off: a published library targeting `net11.0` cannot be referenced from `net10.0` apps. If NuGet consumers matter, multi-target `net10.0;net11.0` for libraries (not apps); [ADR 0008](0008-package-layout-and-metadata.md) does this for Ariadne.
- **Layout:** `src/` for libraries and apps, `tests/` for test projects, solution file `AbRdfSuite.slnx` at the root. Projects are named `AbRdfSuite.<Component>` (for example `AbRdfSuite.Ariadne`, `AbRdfSuite.Ariadne.Tests`).
- **Central configuration:** `Directory.Build.props` (nullable, analysers, warnings as errors, deterministic builds, XML docs) and `Directory.Packages.props` (central package versions). Both apply only to projects whose name starts with `AbRdfSuite.`, so the legacy trees and `tests/golden` are unaffected.
- **SDK pin:** `global.json` pins .NET SDK 11.0.100 with `rollForward: latestFeature`.
- **Tests:** xUnit. Integration tests use Testcontainers with Fuseki and Oxigraph ([ADR 0001](0001-reference-triple-store.md)), added in a later issue.
- **EQL project:** not created yet; language choice depends on the parser ADR.
- **CI:** build, test and `dotnet format --verify-no-changes` on Windows, Linux and macOS.

## Consequences

- Contributors need the .NET 11 SDK.
- Legacy and new code coexist in one repository until the legacy trees are removed.
