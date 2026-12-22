# ADR 0007: Repository structure and criteria for splitting

- Status: accepted

## Context

The suite lives in one repository: the Ariadne library, the shared application layer (AppCore), the Morse and RobinSPARQL clients, tests, the VS Code grammar in `editors/vscode-eql`, and the documentation.

Forces:

- One maintainer, one backlog and one CI pipeline.
- Ariadne, AppCore and the clients change together. A change to a public Ariadne type usually touches AppCore and both clients in the same commit.
- `Directory.Build.props` and `Directory.Packages.props` give one set of analyser rules, warnings as errors and package versions to every project.
- Ariadne is meant to be consumed as a NuGet package, which does not need its own repository.

## Decision

**One monorepo for now.** A package boundary does not need a repository boundary.

A component moves to its own repository only when at least one of these holds for it:

- it has an independent release cadence that the shared tag scheme cannot express,
- contributors appear who only touch that component and should not need the rest,
- it needs a different licence or a different toolchain,
- CI time for the whole repository becomes painful and path filters no longer help.

## Consequences

- Atomic changes across library, application layer and clients stay one pull request.
- Release tags must distinguish artefacts once there is more than one (library, clients, VS Code extension).
- Revisit this ADR when any split criterion above is met.
