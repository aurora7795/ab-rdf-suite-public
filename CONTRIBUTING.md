# Contributing

Thanks for your interest. Please read [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) first.

## Ground rules

- **No secrets, ever.** Do not commit passwords, tokens, keys or internal hostnames. CI runs gitleaks on every push and pull request. Use environment variables or the OS credential store (see [docs/credentials.md](docs/credentials.md)), and keep local overrides in git-ignored files.
- **Standards first.** New code talks to triple stores through SPARQL 1.1 (Query, Update, Protocol) only. No store-specific extensions without an ADR in `docs/adr/`.
- **Cross-platform.** New code must build and test on Windows, Linux and macOS.
- Several pieces of work at once: use `scripts/new-worktree.sh` instead of cloning again ([docs/dev-worktrees.md](docs/dev-worktrees.md)).
- Work in `src/` and `tests/` (solution `AbRdfSuite.slnx`, .NET 11 SDK; see [ADR 0003](docs/adr/0003-solution-layout-and-toolchain.md)). Build and test with `dotnet test AbRdfSuite.slnx`; see [docs/testing.md](docs/testing.md).
- **UI changes** follow [docs/ui-style.md](docs/ui-style.md): style classes and theme resources, no inline colours. CI compares screenshots of key screens; after a deliberate change to the look run `scripts/update-golden.sh` and commit `tests/ui-golden`.

## Dependency policy

New dependencies must be open source under an OSI-approved licence compatible with MIT (for example MIT, Apache-2.0, BSD, MPL-2.0). Do not add proprietary or commercial libraries, including free-to-use binaries without source. Say in the pull request what the licence is. Copyleft licences (GPL/LGPL/AGPL) need an ADR first. CI checks every package against `licenses/allowed-licenses.json` and requires `THIRD_PARTY_NOTICES.md` to be regenerated (`scripts/generate-third-party-notices.sh`).

## Workflow

1. Open or pick an issue and comment that you are on it.
2. Fork, then branch from `main`, and keep changes focused.
3. Open a pull request that references the issue (`Closes #n`). CI must be green.
4. Record significant design choices as an ADR: copy `docs/adr/0000-template.md`.

The project is released under the [MIT licence](LICENSE). By sending a pull request you agree that your contribution is licensed under the same terms. For anything large, please open an issue to discuss it first.

## Releases

Versions come from git tags (`vX.Y.Z[-preview.N]`) and are never edited by hand. The steps, the dry run and the rollback are in [docs/releasing.md](docs/releasing.md). Do not edit `CHANGELOG.md` or `docs/manual_testing.md` in a pull request: add a change fragment under `changes/` instead (see [changes/README.md](changes/README.md)); `scripts/assemble-changes.py` folds the fragments into those files when a release is cut. A pull request with no user-visible change says `No changelog: <reason>` in its description.

## Style

`.editorconfig` defines formatting. `dotnet format AbRdfSuite.slnx --verify-no-changes` is enforced in CI.

Do not commit private IP addresses, internal host names or absolute home paths. Use placeholders such as `http://fuseki.example:3030` and environment variables. CI runs `scripts/check-private-hosts.sh`; run it locally before pushing.
