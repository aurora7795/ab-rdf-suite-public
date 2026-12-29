# Releasing

How a release is cut for the three kinds of artefact: the NuGet package, the client builds and the VS Code extension. The decisions behind it are in [ADR 0007](adr/0007-repository-structure.md), [ADR 0008](adr/0008-package-layout-and-metadata.md) and [ADR 0010](adr/0010-versioning-and-release-pipeline.md).

## Artefacts and tags

| Artefact | Tag | Triggered by | Status |
| --- | --- | --- | --- |
| NuGet package `AbRdfSuite.Ariadne` | `vX.Y.Z` or `vX.Y.Z-preview.N` | Pushing the tag runs [the Release workflow](../.github/workflows/release.yml) | Pipeline in place; first publish waits for the owner's nuget.org setup |
| NuGet tool `AbRdfSuite.Mcp` (the MCP server) and its entry in the MCP Registry | the same `vX.Y.Z` tag | The same Release workflow pushes five packages and then lists the server in the registry ([#270](https://github.com/aurora7795/ab-rdf-suite-public/issues/270)) | Pipeline in place; first publish waits for the next tag |
| Client builds (Morse, RobinSPARQL) | the same `vX.Y.Z` tag | [The Client builds workflow](../.github/workflows/clients.yml) attaches self-contained archives to the same GitHub Release ([#14](https://github.com/aurora7795/ab-rdf-suite-public/issues/14)) | Workflow in place; untested on a real tag |
| VS Code extension `vscode-eql` | `vscode-eql-vX.Y.Z` | `vscode-eql.yml` ([#49](https://github.com/aurora7795/ab-rdf-suite-public/issues/49)) | Built and tested on every change; not published yet |

The package version comes from the tag and nothing else. Do not edit a version in a project file. The package carries the licence expression `MIT` from `Directory.Build.props`, and `scripts/verify-package.sh` fails any package without it, so a tagged release cannot ship unlicensed. A tag that is not `vX.Y.Z[-preview.N]` is ignored by the library, so the extension tag does not disturb it.

## Before tagging

1. `main` is green on CI and contains everything the release should have.
2. Run `scripts/assemble-changes.py` to fold the change fragments in `changes/` into `CHANGELOG.md` and `docs/manual_testing.md` (see [changes/README.md](../changes/README.md)), and commit the result. Then move the `[Unreleased]` section of [CHANGELOG.md](../CHANGELOG.md) to a dated header for the version, for example `## [0.1.0] - 2026-12-30`, and add an empty `[Unreleased]` above it. A prerelease may skip this and use `[Unreleased]` as its notes.
3. Clear the ledger in [manual testing](manual_testing.md): every item for the areas that changed has been run since the last release.
4. Run the dry run (below) and read the notes it produces.
5. Check that the API changes since the last release are in the changelog; while the version is `0.x`, a breaking change must be named there.

## Dry run

A pull request that touches the packaging files, or a manual run of the Release workflow (Actions, Release, Run workflow), builds, tests, packs and verifies the package, generates the release notes from the changelog and uploads both as a workflow artefact. It never publishes. To do the same locally:

```bash
dotnet pack src/AbRdfSuite.Ariadne -c Release -o artifacts
scripts/verify-package.sh artifacts <version printed by dotnet pack>
scripts/release-notes.sh Unreleased
```

## Cutting a release

1. Merge the changelog change to `main`.
2. Tag that commit and push the tag:

   ```bash
   git tag v0.1.0-preview.1
   git push origin v0.1.0-preview.1
   ```

3. The Release workflow checks that the tag is on `main` and equals the package version, repeats the dry run, and then waits for approval of the `nuget` environment. Approve it.
4. The workflow publishes the package and its symbols to nuget.org and creates the GitHub Release with the notes and both files attached; versions with a suffix are marked as a prerelease.
5. Run the first-publish check in [manual testing](manual_testing.md) after the first release, and the install check after every release.

## MCP server bundles

The same workflow builds the Claude Desktop bundles of `abrdf-mcp` ([#271](https://github.com/aurora7795/ab-rdf-suite-public/issues/271)): `AbRdfSuite-mcp-<version>-<rid>.mcpb` for `win-x64`, `osx-arm64` and `osx-x64`, attached to the release with the other archives and covered by `SHA256SUMS.txt`. A bundle is a zip holding `manifest.json` ([template](../packaging/mcpb/manifest.json.in)), an icon, the licence files and the self-contained server in `server/`. `scripts/package-mcpb.sh <rid> <version> <dir>` builds one; `scripts/smoke-mcpb.sh <bundle> <file.nq>` starts the server from it the way the host does, from the manifest's command and arguments, and asks for the tools and the schema. CI runs that on Windows and macOS, and validates every manifest with `@anthropic-ai/mcpb validate`. Install steps for users are in the [server README](../src/AbRdfSuite.Mcp/README.md#install-in-claude-desktop-no-net-needed). The bundles are unsigned (see [#172](https://github.com/aurora7795/ab-rdf-suite-public/issues/172)).

## MCP server tool and registry listing

`AbRdfSuite.Mcp` is a .NET tool with the `McpServer` package type, so nuget.org shows it as an MCP server and clients run it with `dnx AbRdfSuite.Mcp --yes`. It is five packages with one version (from the tag, like the library): `AbRdfSuite.Mcp.win-x64`, `.linux-x64`, `.osx-arm64`, `.osx-x64` (each self-contained, about 40 MB) and the small pointer package `AbRdfSuite.Mcp` that names them. They must be pushed in that order, pointer last, which the workflow does. `.mcp/server.json` inside the package is written from `src/AbRdfSuite.Mcp/server.json.in` at pack time, so its version cannot drift; `scripts/verify-mcp-package.sh` checks the packages, and the workflow installs the tool from them and starts it with no .NET on the path.

After the nuget.org push the `registry` job waits until nuget.org serves the package, downloads `mcp-publisher` (a pinned version, checked with cosign), signs in with the workflow's GitHub identity (OIDC, no secret) and publishes `io.github.aurora7795/ab-rdf-suite`. It needs no extra approval. If it fails, the packages are already published: fix the cause and re-run that job from the Actions page. A listing cannot be deleted by us; publish a later version instead. Dry runs build, verify and install the tool but publish nothing.

## One-time setup (owner)

These cannot be done by the workflow:

1. nuget.org cannot reserve a single package ID ahead of publishing: the first successful publish of `AbRdfSuite.Ariadne` claims the ID for the owning account. Optionally, to protect the `AbRdfSuite.` prefix, email <account@nuget.org> with the owner display name and the prefix you want reserved (see [ID prefix reservation](https://learn.microsoft.com/en-us/nuget/nuget-org/id-prefix-reservation)); this is separate, needs their approval, and is not required for the release.
2. On nuget.org (your user name, Trusted Publishing), add a policy for this repository: repository owner `aurora7795`, repository `ab-rdf-suite-public`, workflow file `release.yml` (file name only) and environment `nuget`. The policy owner must be the account that should own the package, and its scope must allow publishing new packages, since the ID does not exist yet. A public repository gives a permanent policy; a private one is active for 7 days and is restarted from the same page if the first publish is later.
3. In the repository settings, create the environment `nuget`, require a reviewer, and set the variable `NUGET_USER` to the nuget.org user name that owns the policy.
4. If trusted publishing is not available, create an API key limited to `AbRdfSuite.Ariadne` and store it as a secret of the `nuget` environment; the publish step then needs a one-line change from the login output to that secret.

## Rolling back

nuget.org does not allow deleting a published version. If a version is bad:

1. Unlist it on the package page (Manage package, Listing) so new installs do not pick it, or deprecate it with a pointer to the fixed version.
2. Fix the problem on `main` and release the next version (`0.1.1` or the next `-preview.N`); never retag.
3. Edit the GitHub Release of the bad version to say it is withdrawn and why, and add a line under `### Fixed` or a note in the new release's changelog entry.

If a tag was pushed by mistake before the publish job was approved, reject the approval, then delete the tag on the remote with `git push origin :refs/tags/<tag>`.

## Client builds

The Client builds workflow runs on the same `vX.Y.Z` tag, in parallel with the Release workflow, and needs no approval. For each of Morse and RobinSPARQL it publishes a self-contained single-file build (the .NET runtime is inside, so nothing needs installing) for `win-x64`, `linux-x64`, `osx-arm64` and `osx-x64`, and attaches the archives and `SHA256SUMS.txt` to the GitHub Release. Whichever workflow finishes first creates the release; the other adds its files and sets the title and notes.

| Platform | Archive | Install and run |
| --- | --- | --- |
| Windows (x64) installer | `AbRdfSuite-<app>-<version>-win-x64-setup.exe` | Double-click. A per-user installer (no administrator rights): it copies the app to `%LOCALAPPDATA%\Programs\AbRdfSuite`, adds a Start menu entry and an entry in Settings, Apps to uninstall it. SmartScreen warns about an unsigned installer: More info, Run anyway. |
| Linux (x64) AppImage | `AbRdfSuite-<app>-<version>-linux-x64.AppImage` | `chmod +x` it and double-click or run it; nothing is installed. Needs FUSE 2 (`libfuse2`) on most distributions; without it, `./<file>.AppImage --appimage-extract-and-run` works. |
| macOS disk image | `AbRdfSuite-<app>-<version>-osx-arm64.dmg`, `...-osx-x64.dmg` | Double-click, drag the app onto the Applications shortcut in the window, eject. The first launch needs the Gatekeeper steps below. |
| Windows (x64) | `AbRdfSuite-<app>-<version>-win-x64.zip` | Unzip. `AbRdfSuite.<app>.exe` runs directly and carries the app icon. To add a Start menu entry, run `powershell -ExecutionPolicy Bypass -File install.ps1` (`-Uninstall` removes it). SmartScreen warns about an unsigned app: More info, Run anyway. |
| Linux (x64) | `AbRdfSuite-<app>-<version>-linux-x64.tar.gz` | `tar xzf` it, then run `./install.sh`: it copies the app to `~/.local/share/abrdfsuite`, adds an application-menu entry with the icon and a command in `~/.local/bin`. `./install.sh --uninstall` removes it. Running `./AbRdfSuite.<app>` directly also works. |
| macOS (Apple silicon, Intel) | `AbRdfSuite-<app>-<version>-osx-arm64.zip`, `...-osx-x64.zip` | Unzip (Safari does it for you) to get `Morse.app` or `RobinSPARQL.app`, drag it to Applications and double-click. The app is unsigned and not notarised, so Gatekeeper blocks the first launch: right-click the app, choose Open, then Open again (or System Settings, Privacy and Security, Open Anyway). From a terminal, `xattr -dr com.apple.quarantine <app>.app` does the same. |

The icons are in [assets/icons](../assets/icons) and are drawn by `scripts/make-icons.py`; the templates for the `Info.plist`, the Linux launcher and the install scripts are in [packaging](../packaging). The icon is also embedded in the Windows executable and set as the window icon on every platform.

A pull request that changes `clients.yml` or `scripts/package-client.sh`, and a manual run, build the archives and upload them as workflow artefacts without touching any release. Locally: `scripts/package-client.sh Morse linux-x64 0.0.0-dev dist`.

Code signing and notarisation are not done ([#172](https://github.com/aurora7795/ab-rdf-suite-public/issues/172)); the `.dmg`, the AppImage and the Windows installer are unsigned until then. The Windows installer is built with NSIS from [installer.nsi.in](../packaging/windows/installer.nsi.in) (`INSTALLER=1 scripts/package-client.sh ...` needs `makensis`), the AppImage with `appimagetool` (pinned and checksummed in `clients.yml`), and the disk image by `scripts/make-dmg.sh` on a macOS runner (`hdiutil`).

### Opening the downloads on real machines

After the packages are built, the `smoke` jobs of `clients.yml` install each one the way a user would on a runner of the same system, start the app, wait 15 seconds and check that the process still runs and owns a window, and upload a screenshot (`smoke-<app>-<rid>`). Windows runs the setup program silently and also the unzipped exe, Linux runs the AppImage and the tarball's `install.sh`, macOS opens the app from the mounted disk image and from the zip. They run on pull requests that touch the packaging, on tags and by hand (Actions, Client builds, Run workflow), and are not required checks.

They cannot show a Windows SmartScreen warning or a macOS Gatekeeper dialog, because files that come from a workflow have not been downloaded by a browser. Runners also have a virtual or empty desktop, so they say nothing about how the window looks on a real display or on Wayland. The first check on a real machine in [manual testing](manual_testing.md) still covers those.

## The VS Code extension

The extension in [editors/vscode-eql](../editors/vscode-eql) is built by `.github/workflows/vscode-eql.yml`. Every pull request that touches it tokenises `samples/*.eql` with `vscode-tmgrammar-test` against the stored snapshot (`npm test` in the folder; `npm run test:update` after a deliberate grammar change), packages it with `vsce` and uploads the `.vsix` as a workflow artefact.

It is released from its own `vscode-eql-vX.Y.Z` tag, independently of the NuGet versions. The tag must equal `version` in `editors/vscode-eql/package.json` (the workflow checks). The publish job pushes the `.vsix` to the Visual Studio Marketplace with the `VSCE_PAT` repository secret and to Open VSX with `OVSX_PAT`; a registry whose secret is not set is skipped. One-time setup, by the repository owner: register the `ab-rdf-suite` publisher on the Marketplace and the namespace on Open VSX, create a token on each, and add them as the two secrets. Until then the extension is installed from the artefact (`code --install-extension vscode-eql-0.1.0.vsix`).
