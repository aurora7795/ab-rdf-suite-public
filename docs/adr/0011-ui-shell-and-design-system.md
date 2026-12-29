# ADR 0011: Workspace shell and shared UI design system

- Status: accepted
- Date: 2026-12-22

## Context

Morse and RobinSPARQL are built from stock Fluent controls with per-view margins, colours and toolbars. Each tab has its own toolbar, panel treatment and status line, the two apps share no look, entity-type colours appear on the canvas only, and RobinSPARQL's syntax colours are unreadable on dark. The review is in [docs/ui-design.md](../ui-design.md); the clients themselves are covered by [ADR 0006](0006-client-technology.md).

## Decision

**Option B, a workspace shell.** Morse gets one top bar with a connection chip, a left icon rail in place of the tab strip, a standard page toolbar, a right-hand inspector where a page needs one, and one status bar. RobinSPARQL adopts the same top bar and status bar without the rail. The two stay separate executables.

**A shared project, `AbRdfSuite.Ui`.** It holds the design tokens (Light and Dark dictionaries for colour; spacing, radii and font sizes), the bundled Inter font, icon geometries, implicit control styles and the shared controls (page toolbar, panel, inspector, empty state, type chip). Both `App.axaml` files include it. Views use style classes and theme resources and carry no inline colours, fonts or margins.

**Fluent stays as the base theme.** The look is changed with resource overrides and implicit styles, not custom controls, so accessibility, DataGrid and AvaloniaEdit keep working.

**One entity-type palette.** Eight curated hues with dark and light values, provided from one place and used for canvas nodes, swatches, search, reports, the properties inspector and exports.

**Defaults for the open questions:** Inter bundled, an indigo accent, compact density (28px controls), two apps with one look.

**Rollout in stages** ([#77](https://github.com/aurora7795/ab-rdf-suite-public/issues/77) to [#86](https://github.com/aurora7795/ab-rdf-suite-public/issues/86)): the styles project and control styles first, with no view edited, so they cannot conflict with other work; the shell and then one view per pull request after that. Every stage keeps the application working and attaches screenshots.

## Consequences

- One place to change the look, and one rule for contributors: use style classes and theme resources.
- A contrast check against WCAG AA runs in CI, so the palette cannot regress silently.
- Inter adds about 300 KB and a licence entry (SIL OFL) in `THIRD_PARTY_NOTICES.md`; the icon geometries are copied from a permissively licensed set and noted there too.
- The shell stage edits Morse's `MainWindow.axaml`, which other work also touches; it is kept to one small pull request and announced first.

## Alternatives considered

- **A, restyle in place:** the quick win, but leaves nested tabs, the lone Disconnect row and the two unrelated apps. Its token layer is stages 0 and 1 of this decision.
- **C, canvas-first with floating tools and a command palette:** the most distinctive, but a large rewrite with custom layering and hit-testing in Avalonia, and a poor fit for forms and tables. A command palette can be added on top of B later.
- **A third-party control suite or a fully custom theme:** more to maintain, and risks accessibility and the DataGrid and editor integrations.
