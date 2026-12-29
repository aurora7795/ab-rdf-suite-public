#!/usr/bin/env python3
"""Draws the application icons (a small RDF triple: subject, predicate edge, object) and writes
assets/icons/<app>.png (1024), <app>.ico and <app>.icns. Needs Pillow. Run it only to change the artwork;
the generated files are committed so builds do not depend on it."""
import io
import struct
import sys
from pathlib import Path

from PIL import Image, ImageDraw

SIZE = 1024
APPS = {
    "morse": {"top": (79, 70, 229), "bottom": (30, 27, 75), "node": (255, 255, 255), "accent": (251, 191, 36)},
    "robinsparql": {"top": (13, 148, 136), "bottom": (19, 78, 74), "node": (255, 255, 255), "accent": (251, 146, 60)},
}


def draw(colours):
    scale = 2
    s = SIZE * scale
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    grad = Image.new("RGBA", (s, s))
    px = grad.load()
    for y in range(s):
        t = y / (s - 1)
        row = tuple(int(colours["top"][i] * (1 - t) + colours["bottom"][i] * t) for i in range(3)) + (255,)
        for x in range(s):
            px[x, y] = row
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle((s * 0.05, s * 0.05, s * 0.95, s * 0.95), radius=s * 0.2, fill=255)
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img)
    a, b, c = (s * 0.27, s * 0.68), (s * 0.5, s * 0.30), (s * 0.74, s * 0.68)
    w = int(s * 0.03)
    d.line([a, b], fill=colours["node"] + (200,), width=w)
    d.line([b, c], fill=colours["node"] + (200,), width=w)
    d.line([a, c], fill=colours["accent"] + (255,), width=w)
    for p, col, r in ((a, colours["node"], 0.095), (b, colours["node"], 0.095), (c, colours["accent"], 0.095)):
        rr = s * r
        d.ellipse((p[0] - rr, p[1] - rr, p[0] + rr, p[1] + rr), fill=col + (255,))
    return img.resize((SIZE, SIZE), Image.LANCZOS)


def png_bytes(img, size):
    buf = io.BytesIO()
    img.resize((size, size), Image.LANCZOS).save(buf, "PNG")
    return buf.getvalue()


def write_icns(img, path):
    # 'ic07' 128, 'ic08' 256, 'ic09' 512, 'ic10' 1024 (PNG payloads), 'icp5'/'icp6' 32/64 style entries are optional.
    chunks = b""
    for tag, size in ((b"icp5", 32), (b"icp6", 64), (b"ic07", 128), (b"ic08", 256), (b"ic09", 512), (b"ic10", 1024)):
        data = png_bytes(img, size)
        chunks += tag + struct.pack(">I", len(data) + 8) + data
    path.write_bytes(b"icns" + struct.pack(">I", len(chunks) + 8) + chunks)


def write_ico(img, path):
    sizes = [16, 24, 32, 48, 64, 128, 256]
    images = [png_bytes(img, n) for n in sizes]
    header = struct.pack("<HHH", 0, 1, len(sizes))
    offset = 6 + 16 * len(sizes)
    entries = b""
    for n, data in zip(sizes, images):
        entries += struct.pack("<BBBBHHII", n % 256, n % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    path.write_bytes(header + entries + b"".join(images))


def main():
    out = Path(__file__).resolve().parent.parent / "assets" / "icons"
    out.mkdir(parents=True, exist_ok=True)
    for name, colours in APPS.items():
        img = draw(colours)
        (out / f"{name}.png").write_bytes(png_bytes(img, 1024))
        write_icns(img, out / f"{name}.icns")
        write_ico(img, out / f"{name}.ico")
        print("wrote", name)


if __name__ == "__main__":
    sys.exit(main())
