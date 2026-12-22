# UI design: the workspace shell and shared design system

This is the design for the look and structure of the two desktop clients, Morse and RobinSPARQL. The decision is recorded in [ADR 0011](adr/0011-ui-shell-and-design-system.md); the work is tracked in issues [#77](https://github.com/aurora7795/ab-rdf-suite-public/issues/77) to [#86](https://github.com/aurora7795/ab-rdf-suite-public/issues/86).

## Why

The GUI feels disjointed for one reason: every screen is stock Fluent controls laid out one at a time with hand-typed margins (4, 6, 8, 12), with no shared styles, no shared tokens and no rule about where things go. Each tab invented its own toolbar, panels and status line, and the two apps duplicate `App.axaml` and share no look.

| Canvas (light) | Search (dark) |
| --- | --- |
| ![Canvas tab: thirteen equal buttons in a wrapped row, no panel surfaces](images/ui-review/light-2-Canvas.png) | ![Search tab: fixed-width column, clipped form, results floating in empty space](images/ui-review/dark-3-Search.png) |

Nine problems were found:

1. **No hierarchy of actions.** Canvas has 13 equal buttons in one wrapping row; destructive actions look like the rest; nothing uses icons.
2. **Oversized, nested navigation.** The 22px tab headers are reused for sub-tabs, and Disconnect sits alone in its own row.
3. **Panels have no surfaces or headers.** Splitters are invisible and greys differ per view.
4. **Inconsistent spacing and fixed widths.** Fixed 720px and 620px columns clip or leave areas empty.
5. **Placeholders as labels.** A filled field no longer says what it is.
6. **Colour in one place only.** Entity-type colours appear on the canvas but not in properties, search, reports or export.
7. **Empty states say nothing.** Blank rectangles, raw URIs on Overview.
8. **Scattered status and feedback.**
9. **RobinSPARQL looks like another product**, and its syntax colours are unreadable on dark.

![RobinSPARQL in dark theme: tall unstructured header, dark-blue number on black](images/ui-review/dark-robin.png)

## Visual language

A calm, dense, tool-like interface in which the data, not the chrome, carries the colour: one accent for actions and selection, a neutral cool-grey ramp, and entity types as the only other colour. Fluent stays as the base theme so controls, accessibility, DataGrid and AvaloniaEdit keep working; the look is changed through a shared resource dictionary and implicit styles, not custom controls.

### Colour tokens (starting values)

| Token | Dark | Light | Use |
| --- | --- | --- | --- |
| `Bg0` app | `#0E1116` | `#F4F6F9` | Window, canvas surface |
| `Bg1` panel | `#151A21` | `#FFFFFF` | Top bar, rail, side panels, cards |
| `Bg2` raised | `#1C222B` | `#EEF1F5` | Inputs, secondary buttons, hover |
| `Border` | `#2A323D` | `#D9DEE6` | 1px hairlines |
| `Text` / `Text2` / `Text3` | `#E6EAF0` / `#9AA4B2` / `#8792A2` | `#151A21` / `#556070` / `#5C6878` | Primary, secondary, hints |
| `Accent` | `#6C8CFF` | `#3F5BD9` | Primary button, selection, focus ring |
| `Danger` / `Success` | `#F0616D` / `#4CC38A` | `#BE2E3D` / `#167A4D` | Delete and errors; connected, passes |

`scripts/check-contrast.py` checks every pairing against WCAG AA (4.5:1 for text, 3:1 for strokes and icons) in both themes and runs in CI. Stage 1 adjusted the values below, so they differ slightly from the first proposal: darker light-theme hints, danger, success and four type colours.

### Entity-type palette

Eight hand-picked hues of even perceived lightness, each with a dark and a light value. A type's colour is its stroke and swatch; the node fill is that colour at 16% (dark) or 10% (light) over the surface. The same colour is used wherever the type appears. Person stays purple and Company stays teal so existing views look familiar; link types stay neutral grey.

| Type | Dark | Light |
| --- | --- | --- |
| Person | `#B58CFF` | `#7C4DD6` |
| Company | `#3CC4B4` | `#0F7A6E` |
| Project | `#5AA9F0` | `#1F6FBF` |
| City | `#9BBF7A` | `#527A32` |
| Next four | `#F0A35E` `#E87FA6` `#E5C95A` `#8B96A5` | `#A85414` `#B8467A` `#876B08` `#5F6B7A` |

### Type, spacing, shape

| Area | Rule |
| --- | --- |
| Typeface | Inter (SIL OFL), bundled, so Windows, macOS and Linux match; a monospace for code; tabular numerals on counts |
| Scale | 11 caption (uppercase section labels), 12 small, **13 body**, 15 panel or page title, 20 screen title; weights 400, 500, 600 |
| Spacing | 4-point scale: 4, 8, 12, 16, 24. Panels pad 12, page gutters 16, toolbar height 44, compact control height 28 |
| Shape | Radii 4 (chips), 6 (controls), 10 (cards, dialogs); 1px borders rather than fills; one soft shadow for floating things only |
| Buttons | `primary` (accent, one per screen), default (raised grey), `ghost` (toolbars), `danger` (red text, confirm on use); icon-only buttons have tooltips with shortcuts |
| Toolbars | Left: create and edit. Middle: view tools. Right: file and export. About seven visible items, the rest in an overflow menu |
| Tabs | Top-level navigation becomes the left rail; sub-tabs use a small 13px underline style |
| Icons | One outline set, 18px, 1.6 stroke, as `StreamGeometry` resources (about 30 icons, no runtime package) |
| Empty states | One template: icon, one-line title, one-line help, one button |
| Motion | 120ms fades for hover and selection only |

## The shell (option B)

```text
+--------------------------------------------------------------+
| top bar: app name, connection chip (name, endpoint), Disconnect |
+------+-------------------------------------------------------+
| rail | page toolbar                                          |
| icons+----------+---------------------------+----------------+
|      | left     | main (canvas, table,      | inspector      |
|      | panel    | editor)                   | (selected)     |
+------+----------+---------------------------+----------------+
| status bar: counts, selection, connection                    |
+--------------------------------------------------------------+
```

- The left rail holds Canvas, Search, Reports, EQL and Types. Overview becomes the connection chip's popover.
- Every page uses the same pattern: page toolbar, optional left panel, main area, optional inspector.
- RobinSPARQL gets the same top bar (connection chip, Edit connection, History) and status bar, with Run as its one primary action and no rail.
- Per-view status text moves to the one status bar (the window-level line moved in stage 3; each page's own line moves when that page is converted in stage 4).
- Morse keeps its document tabs, since several canvases or searches can be open: the rail shows the first tab of a kind or opens one, and the compact tab strip lists what is open.

Options considered: **A**, restyle in place (small, but leaves the tab nesting and the two unrelated apps); **C**, canvas-first with floating tools and a command palette (distinctive, but a large rewrite with custom layering in Avalonia and a poor fit for the form-heavy tabs). B was chosen; A's token layer is stages 0 and 1 of B, and C's command palette can be added on top of B later.

## Staged plan

Other work is changing views at the same time, so the plan starts with changes that cannot conflict and only then edits views, one file per issue. Each stage ships on its own and leaves the app working.

| Stage | What | Files touched | Issue |
| --- | --- | --- | --- |
| 0 Foundation | New `AbRdfSuite.Ui` project: tokens (Light and Dark), bundled Inter, icons; included from both `App.axaml` | new project, one line per `App.axaml` | [#77](https://github.com/aurora7795/ab-rdf-suite-public/issues/77) |
| 1 Restyle controls | Implicit styles for Button, TextBox, ComboBox, ListBox, TabControl, DataGrid, splitters, ScrollBar, ToolTip; contrast check | `AbRdfSuite.Ui` only | [#78](https://github.com/aurora7795/ab-rdf-suite-public/issues/78) |
| 2 One entity palette | Curated, theme-aware palette used by canvas, swatches, search, export | `CanvasConverters.cs`, `CanvasExport.cs`, node drawing | [#79](https://github.com/aurora7795/ab-rdf-suite-public/issues/79) |
| 3 Shell | Top bar with connection chip, left rail, status bar | Morse `MainWindow.axaml` | [#80](https://github.com/aurora7795/ab-rdf-suite-public/issues/80) |
| 4 Page pattern | `PageToolbar` and `Panel`, then Canvas, Search, Reports, EQL, Types one per PR | one `*View.axaml` per PR | [#81](https://github.com/aurora7795/ab-rdf-suite-public/issues/81) |
| 5 Connection screen | Labelled fields, one primary action, connection cards | connection manager panel | [#82](https://github.com/aurora7795/ab-rdf-suite-public/issues/82) |
| 6 Inspector and empty states | Shared inspector and empty-state template, real Overview | new controls, view files | [#83](https://github.com/aurora7795/ab-rdf-suite-public/issues/83) |
| 7 RobinSPARQL | Shared bars, Run as primary, theme-aware highlighting | RobinSPARQL `MainWindow.axaml`, highlighting | [#84](https://github.com/aurora7795/ab-rdf-suite-public/issues/84) |
| 8 Guardrails | Golden screenshot checks, `docs/ui-style.md` | tests, docs | [#86](https://github.com/aurora7795/ab-rdf-suite-public/issues/86) |

Rules that apply from stage 1 on: new UI code uses style classes (`Classes="primary"`) and theme resources (`{DynamicResource Bg1}`) and adds no inline colours, fonts or margins; and `MainWindow.axaml` of Morse is left alone while stage 3 is in progress.

## Using the design system

`src/AbRdfSuite.Ui` is included from each `App.axaml` with `<StyleInclude Source="avares://AbRdfSuite.Ui/SuiteTheme.axaml" />`. It provides:

- `Tokens.axaml`: brushes in Light and Dark theme dictionaries (`UiBg0`, `UiText`, `UiAccent`, `UiType1` to `UiType8`, ...), sizes (`UiSpace1` to `UiSpace5`, `UiControlHeight`, ...), radii and font sizes. Use them as `{DynamicResource UiBg1}`.
- `Icons.axaml` and the `Icon` control: `<ui:Icon Data="{DynamicResource IconSearch}" />` draws an outline icon in the current text colour.
- Inter, as the `UiFont` resource.

## Decisions on the open questions

The review asked five questions. They were not answered, so the review's recommendation is used for each. Any of them can be changed by a later ADR.

| Question | Choice | Why |
| --- | --- | --- |
| Option B or something bolder? | **B**, workspace shell (approved) | Fits a half canvas, half forms and tables application, and can be adopted tab by tab |
| Font | **Bundle Inter** (about 300 KB) | The same look on every platform; SIL OFL licence, listed in `THIRD_PARTY_NOTICES.md` |
| Accent colour | **Indigo blue** (`#6C8CFF` dark, `#3F5BD9` light) | No brand colour was given; it is one token, so it is cheap to change |
| Density | **Compact** (28px controls) by default; comfortable (32px) as a later setting | A tool for dense data |
| One window or two apps | **Two executables with one look**; the shell is built so RobinSPARQL could later become a page | Keeps the options open without committing to a merge |

## Verification

Each stage attaches before and after screenshots produced by the headless `ScreenshotTests` (set `ABRDF_SHOTS`). The headless renderer uses a different font from a real desktop, so judge layout, spacing and colour from them, not exact glyphs. Stage 8 turns them into golden-image checks. UI changes also get pending entries in [manual_testing.md](manual_testing.md).
