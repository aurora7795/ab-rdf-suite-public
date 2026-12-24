#!/usr/bin/env bash
# Wraps the .app inside a client .zip (see package-client.sh) into a drag-to-Applications .dmg. macOS only (hdiutil).
# Usage: scripts/make-dmg.sh <AbRdfSuite-<app>-<version>-osx-<arch>.zip> <output-dir>
# Produces <output-dir>/AbRdfSuite-<app>-<version>-osx-<arch>.dmg. Unsigned; signing is tracked in #172.
set -euo pipefail

zip="${1:?usage: make-dmg.sh <client zip> <output-dir>}"
out="${2:?missing output dir}"
[ "$(uname)" = Darwin ] || { echo "make-dmg.sh needs macOS (hdiutil)" >&2; exit 1; }

stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
base="$(basename "$zip" .zip)"
mkdir -p "$out" "$stage/root"
ditto -x -k "$zip" "$stage/root"
app="$(find "$stage/root" -maxdepth 1 -name '*.app' | head -n 1)"
[ -n "$app" ] || { echo "No .app in $zip" >&2; exit 1; }
volname="$(basename "$app" .app)"
ln -s /Applications "$stage/root/Applications"
rm -f "$out/$base.dmg"
# hdiutil fails now and then on a busy runner ("Resource busy"), so a failed attempt is repeated.
for attempt in 1 2 3; do
  if hdiutil create -volname "$volname" -srcfolder "$stage/root" -fs HFS+ -format UDZO -ov "$out/$base.dmg" && hdiutil verify "$out/$base.dmg"; then
    break
  fi
  [ "$attempt" -lt 3 ] || { echo "hdiutil failed three times" >&2; exit 1; }
  echo "hdiutil failed (attempt $attempt), trying again" >&2
  sleep 5
done
echo "Wrote $out/$base.dmg"
