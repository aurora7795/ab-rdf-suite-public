# UI style guide

How to write a view so Morse and RobinSPARQL keep one look. The reasons are in [ui-design.md](ui-design.md) and [ADR 0011](adr/0011-ui-shell-and-design-system.md); this page is the checklist.

## Rules

1. **Use theme resources, not literals.** Colours, sizes and spacing come from `src/AbRdfSuite.Ui/Tokens.axaml`:
   `{DynamicResource UiText2}`, `{DynamicResource UiBorder}`, `{DynamicResource UiSpace3}` and so on. Never write a hex colour in a view; CI fails on it (`scripts/check-ui-colours.sh`).
2. **Use style classes, not per-control setters.** A button is plain, `primary` (one per page, the thing most people will press), `ghost` (toolbars) or `danger`. Other classes: `chip` (the connection chip), `rail`, `group` (a row of related toolbar items), `sep` (a thin divider), `panel-header` and `field-label`.
3. **Build pages from the shared panels.** A page is a `PageToolbar` (actions on the left, status or filters on the right) above a `PagePanel` body. Do not draw your own toolbar or card.
4. **Icons come from `Icons.axaml`.** Use `<ui:Icon Data="{DynamicResource IconPlay}" />`, and put a label next to it unless the meaning is obvious and there is a tooltip.
5. **Every field has a label above or beside it**, in `field-label`. A placeholder is a hint, not a label.
6. **Say what is empty.** A list or panel with nothing in it shows an `EmptyState` (icon, one line, one line of help), not blank space.
7. **Keep control names.** Tests find controls by `x:Name`; renaming one is a test change.
8. **Light and dark both.** Check every change in both themes (`ABRDF_SHOTS=<folder> dotnet test` writes pictures). Text must meet WCAG AA (`scripts/check-contrast.py`).

## Adding things

- **An icon.** Add a `StreamGeometry` to `Icons.axaml` drawn on a 24 by 24 grid with a 1.6 pixel stroke, named `IconSomething`. Draw it yourself or take it from a source whose licence allows it and note the source in `THIRD_PARTY_NOTICES.md`.
- **A colour.** Add it to both theme dictionaries in `Tokens.axaml` with the same key, then add its pairs to `scripts/check-contrast.py` if text will sit on it.
- **A type colour.** Entity types get their hue from `EntityPalette` in `AbRdfSuite.AppCore` (eight curated hues, light and dark values). Do not pick colours per type in a view; call `EntityPalette.ColourFor(typeName, dark)`.
- **A style.** Put it in `Controls.axaml` or `Panels.axaml` with a class name, not in a view.
- **Forms.** Give the container of a form the `form-column` class: fields stop at 600 px and sit at the left.

## Checking the look

- `dotnet test` takes pictures of every Morse tab and the RobinSPARQL window in both themes when `ABRDF_SHOTS` names a folder.
- The pictures in `docs/images` (used by the README and the demo walkthrough) come from those test pictures: copy `<theme>-2-Canvas`, `-3-Search`, `-4-Reports`, `-5-EQL` and `-6-Types` to `<theme>-morse-<tab>.png`, and the RobinSPARQL `<theme>-robin` pictures to `<theme>-robinsparql.png`. Refresh them after a deliberate change to the look.
- CI compares the Morse Canvas and Search screens and the RobinSPARQL window, each in both themes, with the pictures in `tests/ui-golden`. A difference of more than 2 percent of the pixels fails the Linux job and leaves the new pictures in the `ui-golden-actual` artifact of the run.
- After a deliberate change, run `scripts/update-golden.sh`, look at the pictures, and commit them. The pictures that count are the ones made on Linux: if CI still reports a difference after you update on another system, copy the files from the `ui-golden-actual` artifact into `tests/ui-golden`.
