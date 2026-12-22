---
type: Added
issue: 121
---
Change fragments: each pull request adds one file under `changes/` (and, for UI, filesystem or external API changes, one under `changes/manual/`) instead of editing `CHANGELOG.md` and `docs/manual_testing.md`, so parallel pull requests no longer conflict. `scripts/assemble-changes.py` folds them in at release time, and a CI job requires a fragment or `No changelog: <reason>` in the PR description (#121).
