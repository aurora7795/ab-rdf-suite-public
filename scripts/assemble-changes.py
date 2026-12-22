#!/usr/bin/env python3
"""Fold change fragments (changes/*.md, changes/manual/*.md) into CHANGELOG.md and docs/manual_testing.md.

Usage: scripts/assemble-changes.py [--check]
  --check  parse every fragment and report problems; change nothing.
See changes/README.md.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
TYPES = ["Added", "Changed", "Fixed", "Removed"]
PENDING_HEADING = "## Pending manual checks"


def parse_fragment(path):
    text = path.read_text(encoding="utf-8")
    m = re.match(r"---\r?\n(.*?)\r?\n---\r?\n(.*)\Z", text, re.S)
    if not m:
        raise ValueError(f"{path.name}: missing front matter (--- type/issue ---)")
    meta = dict(
        (k.strip().lower(), v.strip())
        for k, v in (line.split(":", 1) for line in m.group(1).splitlines() if ":" in line)
    )
    kind = meta.get("type", "")
    if kind not in TYPES:
        raise ValueError(f"{path.name}: type must be one of {', '.join(TYPES)}, got '{kind}'")
    if not re.fullmatch(r"\d+", meta.get("issue", "")):
        raise ValueError(f"{path.name}: issue must be a number")
    body = " ".join(m.group(2).split())
    if not body:
        raise ValueError(f"{path.name}: empty text")
    return kind, int(meta["issue"]), body, path


def load():
    changes, manual, errors = [], [], []
    for p in sorted((ROOT / "changes").glob("*.md")):
        if p.name.lower() == "readme.md":
            continue
        try:
            changes.append(parse_fragment(p))
        except ValueError as e:
            errors.append(str(e))
    for p in sorted((ROOT / "changes" / "manual").glob("*.md")):
        text = p.read_text(encoding="utf-8").strip()
        if not text.startswith("#"):
            errors.append(f"manual/{p.name}: must start with a markdown heading")
        else:
            manual.append((p, text))
    return changes, manual, errors


def insert_changes(changelog, changes):
    lines = changelog.split("\n")
    start = next((i for i, l in enumerate(lines) if l.startswith("## [Unreleased]")), None)
    if start is None:
        raise SystemExit("CHANGELOG.md has no [Unreleased] section")
    for kind in TYPES:
        entries = [f"- {body}" for k, _, body, _ in sorted(changes, key=lambda c: c[1]) if k == kind]
        if not entries:
            continue
        end = next((i for i in range(start + 1, len(lines)) if lines[i].startswith("## ")), len(lines))
        head = next((i for i in range(start + 1, end) if lines[i].strip() == f"### {kind}"), None)
        if head is None:
            # keep Keep a Changelog order: put the new heading before the first later-ordered one, else at the end
            later = [t for t in TYPES[TYPES.index(kind) + 1:]]
            pos = end
            for i in range(start + 1, end):
                if lines[i].strip() in [f"### {t}" for t in later]:
                    pos = i
                    break
            block = [f"### {kind}", ""] + entries + [""]
            lines[pos:pos] = block
        else:
            nxt = next((i for i in range(head + 1, end) if lines[i].startswith("### ")), end)
            at = nxt
            while at > head + 1 and lines[at - 1].strip() == "":
                at -= 1
            lines[at:at] = entries
    return "\n".join(lines)


def main():
    check = "--check" in sys.argv[1:]
    changes, manual, errors = load()
    if errors:
        print("\n".join(errors), file=sys.stderr)
        return 1
    if check:
        print(f"{len(changes)} changelog fragment(s) and {len(manual)} manual test fragment(s) are valid.")
        return 0
    if not changes and not manual:
        print("No fragments to assemble.")
        return 0
    if changes:
        cl = ROOT / "CHANGELOG.md"
        cl.write_text(insert_changes(cl.read_text(encoding="utf-8"), changes), encoding="utf-8")
    if manual:
        mt = ROOT / "docs" / "manual_testing.md"
        doc = mt.read_text(encoding="utf-8").rstrip("\n") + "\n"
        if PENDING_HEADING not in doc:
            doc += f"\n{PENDING_HEADING}\n\nChecks added by change fragments since the last release; fold them into the sections above when you run them.\n"
        for _, text in manual:
            doc += "\n" + text + "\n"
        mt.write_text(doc, encoding="utf-8")
    for _, _, _, p in changes:
        p.unlink()
    for p, _ in manual:
        p.unlink()
    print(f"Assembled {len(changes)} changelog and {len(manual)} manual test fragment(s).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
