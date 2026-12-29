# Change fragments

Every pull request adds one small file here instead of editing `CHANGELOG.md` and `docs/manual_testing.md`, which
conflict whenever two pull requests are open at once. `scripts/assemble-changes.py` folds the fragments into those two
files at release time and deletes them.

## Changelog fragment: `changes/<issue>-<slug>.md`

```markdown
---
type: Fixed
issue: 123
---
Morse: the canvas keeps its zoom when you switch tabs (#123).
```

- `type` is `Added`, `Changed`, `Fixed` or `Removed`.
- `issue` is the issue number. The text should mention it as `(#123)`.
- The text is one entry, written like the entries already in `CHANGELOG.md`. It can span several lines.

## Manual test fragment: `changes/manual/<issue>-<slug>.md`

Only when the change touches the UI, the filesystem or an external API. Plain markdown that will be appended under
"Pending manual checks" in `docs/manual_testing.md`:

```markdown
### Morse: zoom is kept per tab (#123)

| Step | Expected |
| --- | --- |
| Zoom the canvas, open a Search tab, go back | The canvas is still zoomed |
```

## Opting out

A pull request that changes only tooling or docs, or that is not user-visible, says `No changelog: <reason>` in its
description. CI then skips the fragment check.

## Release time

```bash
scripts/assemble-changes.py            # writes CHANGELOG.md and docs/manual_testing.md, deletes the fragments
scripts/assemble-changes.py --check    # parses every fragment and changes nothing (CI runs this)
```
