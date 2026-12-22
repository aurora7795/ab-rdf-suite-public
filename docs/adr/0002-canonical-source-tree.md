# ADR 0002: Canonical source tree

- Status: accepted

## Context

The suite began as an older .NET codebase that existed in several overlapping copies. The project was rewritten from scratch on current tooling, using the old behaviour as a reference rather than as code to port line by line.

## Decision

The public repository contains only the new solution (`src/`, `tests/`), its documentation and tooling. The legacy source trees, their committed binaries and their history are not part of it; they are kept privately by the maintainer as an archive.

## Consequences

- Every dependency is a restored package whose licence is checked in CI. There are no committed binaries.
- Behaviour of the old EQL parser is captured as golden test cases in `tests/golden`, so the rewrite stays compatible without shipping the old code.
