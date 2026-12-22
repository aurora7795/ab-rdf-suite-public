# ADR 0009: Versioning and the NuGet release pipeline

- Status: accepted
- Date: 2026-12-22

## Context

[ADR 0008](0008-package-layout-and-metadata.md) makes `AbRdfSuite.Ariadne` a packable library. There is no rule for its version number, and nothing that builds and publishes it (issues #141 and #26). The client release builds are tracked in #43 and the VS Code extension in #142.

## Decision

**Versions come from git tags, with MinVer.** The version of the package is never edited by hand. A tag `vMAJOR.MINOR.PATCH` or `vMAJOR.MINOR.PATCH-preview.N` sets it. MinVer is used instead of Nerdbank.GitVersioning because it needs no version file and no per-branch configuration, and it is Apache-2.0 licensed. Untagged builds get `0.1.0-preview.0.<height>`, so a local or branch build can never be mistaken for a release.

**SemVer policy.**

- `0.x` while the API settles: a minor version may break the API, and every `0.x` release says so in the changelog.
- Prerelease tags (`-preview.N`) for every release until the first `1.0.0`, and for later release candidates.
- From `1.0.0`: breaking changes only in a major version. API compatibility is checked against the previous release with package validation, which is switched on once a baseline version exists.

**One tag scheme for the suite.** `vX.Y.Z` is the version of the whole suite: the library package and, when #43 delivers them, the client builds that are attached to the same GitHub Release. They share a tag because they share Ariadne and AppCore and change together ([ADR 0007](0007-repository-structure.md)). The VS Code extension has its own release cadence and its own tag, `vscode-eql-vX.Y.Z` (#142). MinVer is configured with the prefix `v`, so the extension tag is ignored when versioning the library.

**Release workflow** (`.github/workflows/release.yml`):

- A pull request that touches packaging files, or a manual run, is a dry run: restore, build, test, pack, then `scripts/verify-package.sh` checks the package contents and metadata and the release notes are generated. The package and the notes are uploaded as a workflow artifact. Nothing is published.
- Pushing a tag `v*` runs the same steps, checks that the tag points at a commit on `main` and that the package version equals the tag, then a second job publishes. That job runs in the GitHub environment `nuget`, which should require a reviewer, so a tag alone cannot publish.
- Publishing uses nuget.org trusted publishing (OIDC, `NuGet/login`), so no long-lived API key is stored. If trusted publishing is not available for the account, the fallback is a scoped API key limited to the package ID, stored as an environment secret.
- The job creates a GitHub Release with the `.nupkg` and `.snupkg` attached, marked as a prerelease when the version has a prerelease suffix.

**Release notes come from `CHANGELOG.md`** through `scripts/release-notes.sh`. A stable version needs its own dated section; a prerelease uses its section if there is one and `[Unreleased]` otherwise.

**Not done by code:** reserving the package ID on nuget.org, choosing the owning account and configuring the trusted publishing policy. These are the owner's steps; see [releasing](../releasing.md).

## Consequences

- A release is a tag; the version is never a file edit.
- The first real publish needs the owner's nuget.org setup and one manual verification ([manual testing](../manual_testing.md)).
- Anything that can publish is behind a tag, an environment approval and a check that the tag is on `main`.
