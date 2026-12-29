#!/usr/bin/env bash
# Builds a README screencast from frames that Morse renders itself (no screen recording, no desktop in the picture).
# Needs ffmpeg and the .NET SDK. Usage: scripts/make-screencast.sh [morse|robinsparql] [output-folder]   (defaults: morse, docs/images)
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
app="${1:-morse}"
out="${2:-docs/images}"
case "$app" in
  morse) tests=tests/AbRdfSuite.Morse.Tests; name=morse-demo ;;
  robinsparql) tests=tests/AbRdfSuite.RobinSparql.Tests; name=robinsparql-demo ;;
  *) echo "Unknown app '$app': use morse or robinsparql." >&2; exit 2 ;;
esac
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
font="${CAST_FONT:-/System/Library/Fonts/Supplemental/Arial.ttf}"
[ -f "$font" ] || font="/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"

ABRDF_SCREENCAST="$work" dotnet test "$tests" --filter "FullyQualifiedName~The_demo_screencast_frames_are_rendered_on_request" >/dev/null

# Burn each frame's caption (the "# " line after it in frames.txt) into a copy of the frame, then rebuild the list.
python3 - "$work" "$font" <<'PY'
import subprocess, sys, re, os
work, font = sys.argv[1], sys.argv[2]
lines = open(os.path.join(work, "frames.txt")).read().splitlines()
out, i = [], 0
while i < len(lines):
    if lines[i].startswith("file ") and i + 2 < len(lines) and lines[i + 2].startswith("# "):
        name = lines[i][6:-1]; dur = lines[i + 1]; cap = lines[i + 2][2:]
        cf = os.path.join(work, "cap.txt"); open(cf, "w").write(cap)
        subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", os.path.join(work, name), "-vf",
            f"drawbox=x=0:y=ih-64:w=iw:h=64:color=black@0.78:t=fill,"
            f"drawtext=fontfile={font}:textfile={cf}:fontcolor=white:fontsize=26:x=(w-text_w)/2:y=h-44",
            os.path.join(work, "c-" + name)], check=True)
        out += [f"file 'c-{name}'", dur]; i += 3
    else:
        if lines[i].startswith("file "): out.append(lines[i].replace("'", "'c-", 1))
        i += 1
open(os.path.join(work, "captioned.txt"), "w").write("\n".join(out) + "\n")
PY

mkdir -p "$out"
ffmpeg -loglevel error -y -f concat -i "$work/captioned.txt" -vf "fps=15,format=yuv420p" -c:v libx264 -crf 24 -movflags +faststart "$out/$name.mp4"
ffmpeg -loglevel error -y -f concat -i "$work/captioned.txt" \
  -vf "fps=8,scale=960:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=96:stats_mode=diff[p];[b][p]paletteuse=dither=none" "$out/$name.gif"
ls -l "$out"/"$name".*
