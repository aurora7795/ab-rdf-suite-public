#!/usr/bin/env python3
"""Checks the text and icon colour pairs of the UI tokens against WCAG 2.1 AA (ADR 0011, docs/ui-design.md).

Reads src/AbRdfSuite.Ui/Tokens.axaml and checks each theme (Dark and Light). Exit status 1 when a pair is below its ratio.
Usage: scripts/check-contrast.py [--table]
"""
import re
import sys
from pathlib import Path

TOKENS = Path(__file__).resolve().parent.parent / "src" / "AbRdfSuite.Ui" / "Tokens.axaml"
SURFACES = ["UiBg0", "UiBg1", "UiBg2"]
TYPES = [f"UiType{i}" for i in range(1, 9)]

# (foreground, backgrounds, minimum ratio, why)
RULES = (
    [("UiText", SURFACES, 4.5, "body text"),
     ("UiText2", SURFACES, 4.5, "secondary text"),
     ("UiText3", SURFACES, 4.5, "hints and captions"),
     ("UiAccent", SURFACES, 4.5, "accent as text (active tab, links)"),
     ("UiDanger", SURFACES, 4.5, "danger text"),
     ("UiSuccess", SURFACES, 4.5, "success text"),
     ("UiAccentFg", ["UiAccent"], 4.5, "primary button label"),
     ("UiBorder", ["UiBg0", "UiBg1"], 1.2, "hairlines are decorative; they must still be visible")]
    + [(t, ["UiBg0", "UiBg1"], 3.0, "entity stroke, swatch and icon") for t in TYPES]
    + [(t, ["UiBg1"], 4.5, "entity label text") for t in TYPES]
)


def parse(theme: str) -> dict:
    text = TOKENS.read_text()
    block = re.search(rf'<ResourceDictionary x:Key="{theme}">(.*?)</ResourceDictionary>', text, re.S).group(1)
    return {k: v for k, v in re.findall(r'<SolidColorBrush x:Key="(\w+)" Color="#([0-9A-Fa-f]{6,8})"', block)}


def rgb(hex_: str) -> tuple:
    hex_ = hex_[-6:]
    return tuple(int(hex_[i:i + 2], 16) / 255 for i in (0, 2, 4))


def luminance(hex_: str) -> float:
    def lin(c):
        return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4
    r, g, b = (lin(c) for c in rgb(hex_))
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def ratio(a: str, b: str) -> float:
    la, lb = sorted((luminance(a), luminance(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)


def check_highlighting() -> int:
    """The editor colours in the .xshd files are written for the light theme (the dark theme lifts them), so each must read on the light surfaces."""
    light = parse("Light")
    failures = 0
    for xshd in sorted(Path(__file__).resolve().parent.parent.glob("src/*/Highlighting/*.xshd")):
        for name, colour in re.findall(r'<Color name="(\w+)"[^>]*foreground="#([0-9A-Fa-f]{6})"', xshd.read_text()):
            for bg in ("UiBg1", "UiBg2"):
                r = ratio(colour, light[bg])
                if r < 4.5:
                    print(f"FAIL Light {xshd.name} {name} #{colour} on {bg}: {r:.2f} (needs 4.5) editor syntax colour")
                    failures += 1
    return failures


def main() -> int:
    failures = check_highlighting()
    for theme in ("Dark", "Light"):
        colours = parse(theme)
        for fg, backgrounds, minimum, why in RULES:
            for bg in backgrounds:
                r = ratio(colours[fg], colours[bg])
                ok = r >= minimum
                if not ok or "--table" in sys.argv:
                    print(f"{'ok  ' if ok else 'FAIL'} {theme:5} {fg} on {bg}: {r:.2f} (needs {minimum}) {why}")
                failures += not ok
    print("All pairs meet their minimum." if not failures else f"{failures} pair(s) below the minimum.")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
